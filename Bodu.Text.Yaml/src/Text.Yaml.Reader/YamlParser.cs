// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Parses a single YAML document from UTF-8 source into the flat, index-linked row store consumed by the document
/// object models. The parser is a recursive-descent reader over the byte stream that tracks indentation to recover
/// block structure, and handles flow collections, all scalar presentation styles, comments, anchors, tags, and aliases.
/// </summary>
/// <remarks>
/// <para>
/// The parser materializes one document. Stream-level concerns (multiple documents separated by <c>---</c>, alias
/// resolution across the whole document, and merge-key expansion) are layered on top of the rows it produces.
/// </para>
/// <para>
/// The parser writes into a <see cref="YamlReaderStore" />, and decodes no text it does not have to: a scalar or key
/// whose text is its source as written is recorded as a span of the source, and only one whose escapes, folds or line
/// joins change it is decoded, into the store's decoded-text buffer. A parser holds nothing between parses but its
/// emptied scratch structures, so each thread reuses one.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>The number of entries up to which a mapping's keys are compared with a new key one by one; a mapping with more is indexed.</summary>
    internal const int LinearKeyScanLimit = 12;

    /// <summary>The parser this thread reuses, or <see langword="null" /> while a parse on this thread holds it.</summary>
    [ThreadStatic]
    private static YamlParser? s_cached;

    /// <summary>The store being populated, with the document root at row zero.</summary>
    private YamlReaderStore _store = null!;

    /// <summary>The UTF-8 source buffer being parsed.</summary>
    private byte[] _source = [];

    /// <summary>The number of valid bytes in <see cref="_source" />.</summary>
    private int _length;

    /// <summary>The specification version requested through the options.</summary>
    private YamlSpecVersion _optionVersion;

    /// <summary>The maximum container nesting depth permitted.</summary>
    private int _maxDepth;

    /// <summary>The policy applied to duplicate mapping keys.</summary>
    private YamlDuplicateKeyBehavior _duplicateKeyBehavior;

    /// <summary>The policy applied to the merge key (<c>&lt;&lt;</c>).</summary>
    private YamlMergeKeyBehavior _mergeKeyBehavior;

    /// <summary>The specification version in effect, after any <c>%YAML</c> directive.</summary>
    private YamlSpecVersion _version;

    /// <summary>The byte offset of the cursor within <see cref="_source" />.</summary>
    private int _pos;

    /// <summary>The 0-based line number of the cursor.</summary>
    private int _line;

    /// <summary>The byte offset at which the current line starts, used to compute indentation.</summary>
    private int _lineStart;

    /// <summary>The current container nesting depth.</summary>
    private int _depth;

    /// <summary>The tag-handle map declared by <c>%TAG</c> directives, or <see langword="null" /> when none.</summary>
    private Dictionary<string, string>? _tagHandles;

    /// <summary>The minimum indentation for continuation lines inside the current flow collection, or <c>-1</c> when not in flow context.</summary>
    private int _flowIndent = -1;

    /// <summary>The line on which the most recent anchor or tag property was read, or <c>-1</c> when none has been.</summary>
    private int _lastPropertyLine = -1;

    /// <summary>The anchor names the current document has defined, or <see langword="null" /> until a document defines one.</summary>
    private HashSet<string>? _anchorNames;

    /// <summary>The index of the keys of mappings too large to scan, and of the keys a merge has seen; <see langword="null" /> until a parse first needs it.</summary>
    private KeyIndex? _keyIndex;

    /// <summary>Indicates whether a leading <c>---</c> document-start marker has already been consumed.</summary>
    private bool _documentStartConsumed;

    /// <summary>Indicates whether the current document has an alias, which the composition passes resolve.</summary>
    private bool _documentHasAliases;

    /// <summary>Indicates whether a node of the current document has a tag, which the composition passes apply.</summary>
    private bool _documentHasTags;

    /// <summary>Indicates whether a mapping of the current document has a merge key, which the composition passes expand.</summary>
    private bool _documentHasMergeKeys;

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlParser" /> class, which holds nothing until a parse begins.
    /// </summary>
    private YamlParser()
    {
    }

    /// <summary>
    /// Parses the first document of a store's source into the store's rows, with the root at row zero.
    /// </summary>
    /// <param name="store">
    /// The store whose source is parsed and into which the rows and decoded text are written.
    /// </param>
    /// <param name="version">The specification version whose resolution rules apply.</param>
    /// <param name="maxDepth">The maximum container nesting depth permitted.</param>
    /// <param name="duplicateKeyBehavior">The policy applied to duplicate mapping keys.</param>
    /// <param name="mergeKeyBehavior">The policy applied to the merge key.</param>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <remarks>
    /// A document in the simple block form is read in one pass over its lines (see <see cref="TryParseSimpleBlock" />);
    /// any other document, including every document that is not valid YAML, is read by the general parse.
    /// </remarks>
    internal static void ParseDocument(
        YamlReaderStore store,
        YamlSpecVersion version,
        int maxDepth,
        YamlDuplicateKeyBehavior duplicateKeyBehavior,
        YamlMergeKeyBehavior mergeKeyBehavior)
    {
        YamlParser parser = Rent();
        try
        {
            parser.Begin(store, version, maxDepth, duplicateKeyBehavior, mergeKeyBehavior);
            if (!parser.TryParseSimpleBlock())
                parser.Parse();
        }
        finally
        {
            parser.End();
            s_cached = parser;
        }
    }

    /// <summary>
    /// Parses the first document of a store's source by the general parse alone, as <see cref="ParseDocument" /> parses
    /// a document that is not in the simple block form, so that the reading of that form can be held to it.
    /// </summary>
    /// <param name="store">
    /// The store whose source is parsed and into which the rows and decoded text are written.
    /// </param>
    /// <param name="version">The specification version whose resolution rules apply.</param>
    /// <param name="maxDepth">The maximum container nesting depth permitted.</param>
    /// <param name="duplicateKeyBehavior">The policy applied to duplicate mapping keys.</param>
    /// <param name="mergeKeyBehavior">The policy applied to the merge key.</param>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    internal static void ParseGeneralDocument(
        YamlReaderStore store,
        YamlSpecVersion version,
        int maxDepth,
        YamlDuplicateKeyBehavior duplicateKeyBehavior,
        YamlMergeKeyBehavior mergeKeyBehavior)
    {
        YamlParser parser = Rent();
        try
        {
            parser.Begin(store, version, maxDepth, duplicateKeyBehavior, mergeKeyBehavior);
            parser.Parse();
        }
        finally
        {
            parser.End();
            s_cached = parser;
        }
    }

    /// <summary>
    /// Reads the first document of a store's source in one pass when it is in the simple block form, as
    /// <see cref="ParseDocument" /> reads it, and leaves it unread otherwise, so that the reading of that form can be
    /// held to the general parse.
    /// </summary>
    /// <param name="store">The store whose source is read and into which the rows are written.</param>
    /// <param name="version">The specification version whose resolution rules apply.</param>
    /// <param name="maxDepth">The maximum container nesting depth permitted.</param>
    /// <param name="duplicateKeyBehavior">The policy applied to duplicate mapping keys.</param>
    /// <param name="mergeKeyBehavior">The policy applied to the merge key.</param>
    /// <returns>
    /// <see langword="true" /> when the document was read; <see langword="false" /> when it is not in the simple block
    /// form, with the store's rows emptied.
    /// </returns>
    /// <exception cref="YamlFormatException">
    /// The composition of a document read in the simple block form fails, as it fails for the general parse.
    /// </exception>
    internal static bool TryParseSimpleBlockDocument(
        YamlReaderStore store,
        YamlSpecVersion version,
        int maxDepth,
        YamlDuplicateKeyBehavior duplicateKeyBehavior,
        YamlMergeKeyBehavior mergeKeyBehavior)
    {
        YamlParser parser = Rent();
        try
        {
            parser.Begin(store, version, maxDepth, duplicateKeyBehavior, mergeKeyBehavior);
            return parser.TryParseSimpleBlock();
        }
        finally
        {
            parser.End();
            s_cached = parser;
        }
    }

    /// <summary>
    /// Parses every document in a multi-document stream, returning each document's store over its own rows and the
    /// parse store's source, decoded text and names.
    /// </summary>
    /// <param name="store">
    /// An unpooled store whose source is parsed; its row buffer serves each document in turn.
    /// </param>
    /// <param name="version">The specification version whose resolution rules apply.</param>
    /// <param name="maxDepth">The maximum container nesting depth permitted.</param>
    /// <param name="duplicateKeyBehavior">The policy applied to duplicate mapping keys.</param>
    /// <param name="mergeKeyBehavior">The policy applied to the merge key.</param>
    /// <returns>The parsed documents' stores, in stream order. An empty stream yields a single null document.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    internal static List<YamlReaderStore> ParseStream(
        YamlReaderStore store,
        YamlSpecVersion version,
        int maxDepth,
        YamlDuplicateKeyBehavior duplicateKeyBehavior,
        YamlMergeKeyBehavior mergeKeyBehavior)
    {
        YamlParser parser = Rent();
        List<YamlReaderRow[]> documents;
        try
        {
            parser.Begin(store, version, maxDepth, duplicateKeyBehavior, mergeKeyBehavior);
            documents = parser.ParseStreamCore();
        }
        finally
        {
            parser.End();
            s_cached = parser;
        }

        // Each document's store is made once the whole stream is parsed, so that it reads the decoded text and the names
        // as the last document left them, never a buffer that a later document outgrew.
        var stores = new List<YamlReaderStore>(documents.Count);
        foreach (YamlReaderRow[] rows in documents)
            stores.Add(store.CreateDocumentStore(rows));

        return stores;
    }

    /// <summary>
    /// Throws the exception a list's indexer throws for an index outside the list, which is what an access outside a
    /// document's row store threw while the rows were held in a list.
    /// </summary>
    /// <param name="index">The index outside the store.</param>
    /// <exception cref="ArgumentOutOfRangeException">Always.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowRowIndexOutOfRange(int index) =>
        _ = new List<YamlReaderRow>(0)[index];

    /// <summary>
    /// Takes the parser this thread reuses, or a new one when a parse on this thread already holds it.
    /// </summary>
    /// <returns>A parser that holds nothing.</returns>
    private static YamlParser Rent()
    {
        YamlParser? parser = s_cached;
        if (parser is null)
            return new YamlParser();

        s_cached = null;
        return parser;
    }

    /// <summary>
    /// Prepares the parser to parse a store's source under the supplied options.
    /// </summary>
    /// <param name="store">The store to populate.</param>
    /// <param name="version">The specification version whose resolution rules apply.</param>
    /// <param name="maxDepth">The maximum container nesting depth permitted.</param>
    /// <param name="duplicateKeyBehavior">The policy applied to duplicate mapping keys.</param>
    /// <param name="mergeKeyBehavior">The policy applied to the merge key.</param>
    private void Begin(
        YamlReaderStore store,
        YamlSpecVersion version,
        int maxDepth,
        YamlDuplicateKeyBehavior duplicateKeyBehavior,
        YamlMergeKeyBehavior mergeKeyBehavior)
    {
        _store = store;
        _source = store.Source;
        _length = store.SourceLength;
        _optionVersion = version;
        _version = version;
        _maxDepth = maxDepth;
        _duplicateKeyBehavior = duplicateKeyBehavior;
        _mergeKeyBehavior = mergeKeyBehavior;
        _pos = 0;
        _line = 0;
        _lineStart = 0;
        _depth = 0;
        _tagHandles = null;
        _flowIndent = -1;
        _lastPropertyLine = -1;
        _documentStartConsumed = false;
        _plainCommentTerminated = false;
    }

    /// <summary>
    /// Ends a parse, whether it completed or failed: empties the scratch structures, returning the key index's table to
    /// its pool, and lets go of the store and its source.
    /// </summary>
    private void End()
    {
        _store = null!;
        _source = [];
        _length = 0;
        _tagHandles = null;
        _anchorNames?.Clear();
        _keyIndex?.Release();
        ReleaseComposeScratch();
    }

    /// <summary>
    /// Parses the first document in the source into the store, with the root at row zero.
    /// </summary>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    private void Parse()
    {
        ValidateSource();
        SkipDocumentPrefix();
        SkipDirectivesAndDocumentStart();

        SkipDocumentPrefix();

        ParseDocumentBody();
        ParseDocumentEnd();

        Compose();
    }

    /// <summary>
    /// Parses every document in the stream into the store's row buffer, copying each document's rows out as it
    /// completes.
    /// </summary>
    /// <returns>Each document's rows, in stream order.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    private List<YamlReaderRow[]> ParseStreamCore()
    {
        var documents = new List<YamlReaderRow[]>();
        ValidateSource();

        while (true)
        {
            // Each document may begin with a byte-order mark, before its directives, its '---', or its content.
            SkipDocumentPrefix();
            SkipDirectivesAndDocumentStart();
            SkipDocumentPrefix();

            // An empty region with no explicit '---' start and no content is not a document.
            if (!_documentStartConsumed && (AtStreamEnd() || (CurrentColumn() == 0 && Peek() == (byte)'.' && AtDocumentBoundary())))
            {
                if (!AtEnd && Peek() == (byte)'.')
                    SkipDocumentEndMarker();

                SkipBlankCommentLines();
                if (AtStreamEnd())
                    break;

                continue;
            }

            _store.ClearRows();

            // Each document obeys the rules Parse applies to the first: it ends at a document boundary or the end
            // of the stream, so content after its root node cannot begin another document without a marker.
            ParseDocumentBody();
            ParseDocumentEnd();
            Compose();
            documents.Add(_store.CopyRows());

            SkipBlankCommentLines();
            if (AtStreamEnd())
                break;
        }

        return documents;
    }

    /// <summary>
    /// Parses the body of a single document into the current row store, defaulting an empty body to null.
    /// </summary>
    private void ParseDocumentBody()
    {
        _depth = 0;

        // An anchor is scoped to its document, so a later document may define a name an earlier one did; and each
        // document numbers its rows from zero, so the key index of an earlier one would name rows of this one.
        _anchorNames?.Clear();
        _keyIndex?.Clear();
        _documentHasAliases = false;
        _documentHasTags = false;
        _documentHasMergeKeys = false;

        if (AtStreamEnd() || AtDocumentBoundary())
        {
            // An empty document resolves to a single null root node at index zero.
            NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, null, null);
        }
        else
        {
            // The first node created becomes the root and therefore occupies index zero.
            ParseBlockNode(0);
        }
    }

    /// <summary>
    /// Verifies that the document just parsed ends at a document boundary or the end of the stream, and consumes the
    /// <c>...</c> document-end marker line that ends it, if any.
    /// </summary>
    /// <remarks>
    /// A document ends only at a <c>---</c> or <c>...</c> marker or at the end of the stream. Content after the root
    /// node, including a directive, therefore cannot follow without a marker: a directive must come after a <c>...</c>
    /// or at the start of the stream.
    /// </remarks>
    /// <exception cref="YamlFormatException">
    /// Content follows the root node without a document marker, or text other than a comment follows the <c>...</c>
    /// marker on its line.
    /// </exception>
    private void ParseDocumentEnd()
    {
        SkipBlankCommentLines();
        if (!AtStreamEnd() && !AtDocumentBoundary())
            throw Error(YamlResourceStrings.Format_Invalid_YamlContentAfterDocumentEnd);

        if (!AtStreamEnd() && Peek() == (byte)'.')
            SkipDocumentEndMarker();
    }

    /// <summary>
    /// Consumes a <c>...</c> document-end marker line at the cursor, which may carry only a trailing comment.
    /// </summary>
    /// <exception cref="YamlFormatException">Text other than a comment follows the marker on its line.</exception>
    private void SkipDocumentEndMarker()
    {
        Advance();
        Advance();
        Advance();
        SkipLineTrailing();
    }

    /// <summary>
    /// Parses a block-context node: a block mapping, a block sequence, or a scalar, after consuming any node properties
    /// (anchor and tag).
    /// </summary>
    /// <param name="minIndent">The minimum column at which the node's content must appear.</param>
    /// <returns>The row index of the parsed node.</returns>
    private int ParseBlockNode(int minIndent) =>
        ParseBlockNode(minIndent, minIndent - 1);

    /// <summary>
    /// Parses a block-context node: a block mapping, a block sequence, or a scalar, after consuming any node properties
    /// (anchor and tag), with an explicit parent indentation for a block scalar.
    /// </summary>
    /// <param name="minIndent">The minimum column at which the node's content must appear.</param>
    /// <param name="blockScalarParentIndent">
    /// The indentation of the node's parent, from which a block scalar's content indentation is counted.
    /// </param>
    /// <returns>The row index of the parsed node.</returns>
    private int ParseBlockNode(int minIndent, int blockScalarParentIndent)
    {
        SkipBlankCommentLines();

        // In block context the anchor and tag node properties may be spread across line breaks before the node, on lines
        // indented at least as far as the node's content.
        string? anchor = TryReadAnchorAndTag(out string? tag, crossLines: true, minIndent);

        SkipBlankCommentLines();

        if (AtStreamEnd() || AtDocumentBoundary())
            return Finish(NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, anchor, tag), anchor);

        int col = CurrentColumn();
        if (col < minIndent)
            return Finish(NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, anchor, tag), anchor);

        byte c = Peek();

        // A block sequence entry: '-' followed by a space, a line break, or end of input.
        if (c == (byte)'-' && IsBlankOrBreakOrEnd(PeekAt(1)))
        {
            // A block sequence cannot begin on the same line as the node's anchor or tag.
            if ((anchor is not null || tag is not null) && _line == _lastPropertyLine)
                throw Error(YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

            return Finish(ParseBlockSequence(col, anchor, tag), anchor);
        }

        // A flow collection introducer.
        if (c == (byte)'[' || c == (byte)'{')
        {
            int flow = ParseFlowNodeFromBlock(-1);
            ApplyProperties(flow, anchor, tag);
            SkipLineTrailing();
            return Finish(flow, anchor);
        }

        // An alias node.
        if (c == (byte)'*')
        {
            if (anchor is not null || tag is not null)
                throw Error(YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

            int alias = ParseAlias();

            // An alias followed on its line by a value indicator is the implicit key of a mapping that begins here,
            // which the profile rejects, at the alias, as it does a sequence or mapping key.
            SkipSpaces();
            if (Peek() == (byte)':' && IsBlankOrBreakOrEnd(PeekAt(1)))
                throw ErrorAt(_store[alias].Offset, YamlResourceStrings.Format_Invalid_YamlComplexKeyUnsupported);

            SkipLineTrailing();
            return Finish(alias, anchor);
        }

        // A block scalar (literal or folded). The floor is the parent node's indentation, so a less-indented following
        // line ends the scalar.
        if (c == (byte)'|' || c == (byte)'>')
            return Finish(ParseBlockScalar(blockScalarParentIndent, anchor, tag), anchor);

        // Otherwise the node is either a block mapping or a single scalar. Decide by probing for a key indicator.
        if (TryDetectBlockMapping(col))
        {
            // An explicit key cannot begin on the same line as the mapping's own anchor or tag.
            if (c == (byte)'?' && IsBlankOrBreakOrEnd(PeekAt(1)) && (anchor is not null || tag is not null)
                && _line == _lastPropertyLine)
            {
                throw Error(YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);
            }

            return Finish(ParseBlockMapping(col, anchor, tag), anchor);
        }

        int scalar = ParseBlockScalarPlainOrQuoted(minIndent);
        ApplyProperties(scalar, anchor, tag);
        return Finish(scalar, anchor);
    }

    /// <summary>
    /// Applies a captured anchor to a freshly parsed row and returns it.
    /// </summary>
    /// <param name="row">The row index to finalize.</param>
    /// <param name="anchor">The anchor name captured for the node, or <see langword="null" />.</param>
    /// <returns>The same row index, for fluent use.</returns>
    /// <exception cref="YamlFormatException">The node already carries a different anchor.</exception>
    private int Finish(int row, string? anchor)
    {
        if (anchor is not null)
        {
            ref YamlReaderRow r = ref _store[row];
            int current = _store.AnchorOf(ref r);

            // A node already carrying a different anchor would mean two anchors were written for one node.
            if (current != 0 && !string.Equals(_store.NameAt(current), anchor, StringComparison.Ordinal))
                throw Error(YamlResourceStrings.Format_Invalid_YamlMultipleAnchors);

            if (current == 0)
                _store.SetAnchor(ref r, _store.AddName(anchor));
        }

        return row;
    }

    /// <summary>
    /// Stamps an anchor and tag onto an already-created row (used for flow and scalar nodes).
    /// </summary>
    /// <param name="row">The row index to annotate.</param>
    /// <param name="anchor">The anchor name, or <see langword="null" />.</param>
    /// <param name="tag">The tag, or <see langword="null" />.</param>
    private void ApplyProperties(int row, string? anchor, string? tag)
    {
        if (anchor is not null)
            _store.SetAnchor(ref _store[row], _store.AddName(anchor));

        if (tag is not null)
        {
            _store.SetTag(ref _store[row], _store.AddName(tag));
            _documentHasTags = true;
        }
    }

    /// <summary>
    /// Parses a block mapping whose entries begin at the given indentation, counting it toward the nesting depth.
    /// </summary>
    /// <param name="indent">The column at which each key begins.</param>
    /// <param name="anchor">The anchor captured for the mapping node, or <see langword="null" />.</param>
    /// <param name="tag">The tag captured for the mapping node, or <see langword="null" />.</param>
    /// <returns>The row index of the mapping.</returns>
    /// <exception cref="YamlFormatException">The mapping would nest deeper than the maximum depth.</exception>
    private int ParseBlockMapping(int indent, string? anchor, string? tag)
    {
        EnterCollection();
        try
        {
            return ParseBlockMappingCore(indent, anchor, tag);
        }
        finally
        {
            _depth--;
        }
    }

    /// <summary>
    /// Parses a block mapping whose entries begin at the given indentation, after the depth guard has been applied.
    /// </summary>
    /// <param name="indent">The column at which each key begins.</param>
    /// <param name="anchor">The anchor captured for the mapping node, or <see langword="null" />.</param>
    /// <param name="tag">The tag captured for the mapping node, or <see langword="null" />.</param>
    /// <returns>The row index of the mapping.</returns>
    private int ParseBlockMappingCore(int indent, string? anchor, string? tag)
    {
        int mapping = NewContainer(YamlReaderNodeKind.Mapping, _pos, anchor, tag);

        while (true)
        {
            SkipBlankCommentLines();
            if (AtStreamEnd() || AtDocumentBoundary())
                break;

            if (CurrentColumn() != indent)
                break;

            // Most entries are a plain key and a plain value on one line, which are read in one pass.
            if (TryReadPlainEntry(mapping, indent))
                continue;

            // An implicit key is always followed by its ':' value indicator; the ': value' line of an explicit '? key'
            // is optional.
            int keyRow = ParseMappingKey(indent, out YamlText key, out int keyOffset, out bool mergeKey);

            int valueRow;
            if (keyRow >= 0)
            {
                valueRow = ParseExplicitMappingValue(indent);
            }
            else
            {
                ExpectValueIndicator();
                valueRow = ParseMappingValue(indent);
            }

            AddMappingChild(mapping, valueRow, key, keyOffset, mergeKey);
        }

        return mapping;
    }

    /// <summary>
    /// Parses the key portion of a block mapping entry, supporting plain and quoted simple keys and the explicit
    /// <c>?</c> key indicator.
    /// </summary>
    /// <param name="indent">The mapping indentation, used for explicit keys that span the value indicator.</param>
    /// <param name="key">When the method returns, the key's text.</param>
    /// <param name="keyOffset">
    /// When the method returns, the byte offset at which the key, or its first node property, begins.
    /// </param>
    /// <param name="mergeKey">
    /// When the method returns, whether the key is the plain, untagged scalar <c>&lt;&lt;</c>.
    /// </param>
    /// <returns>
    /// The row index of an explicit key's node, or <c>-1</c> for a simple key, which decodes to text only.
    /// </returns>
    private int ParseMappingKey(int indent, out YamlText key, out int keyOffset, out bool mergeKey)
    {
        if (Peek() == (byte)'?' && IsBlankOrBreakOrEnd(PeekAt(1)))
        {
            Advance();
            SkipSpaces();

            // The key begins at its first node property or its content, on the indicator's line or after the blank and
            // comment lines that follow it, which the key's own parse would otherwise skip.
            SkipBlankCommentLines();
            keyOffset = _pos;
            int keyNode = ParseBlockNode(indent + 1);
            key = KeyTextOf(keyNode, keyOffset);
            mergeKey = IsMergeKeyNode(keyNode);
            SkipBlankCommentLines();
            return keyNode;
        }

        keyOffset = _pos;
        key = ReadSimpleKey(out mergeKey);
        return -1;
    }

    /// <summary>
    /// Parses the optional value of an explicit-key mapping entry: a <c>:</c> value indicator at the mapping's
    /// indentation, then the value, which may begin on the indicator's line as a compact sequence or mapping.
    /// </summary>
    /// <param name="indent">The mapping indentation, at which the value indicator must appear.</param>
    /// <returns>The row index of the value node, or of a null scalar when the entry has no value line.</returns>
    /// <exception cref="YamlFormatException">
    /// A tab separates the value indicator from a compact sequence or mapping.
    /// </exception>
    private int ParseExplicitMappingValue(int indent)
    {
        // Without a value indicator at the mapping's indentation the key's value is null. A ':' at another column is
        // not this entry's indicator, so the content it begins is left to end the mapping.
        if (AtStreamEnd() || AtDocumentBoundary() || CurrentColumn() != indent
            || Peek() != (byte)':' || !IsBlankOrBreakOrEnd(PeekAt(1)))
        {
            return NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, null, null);
        }

        Advance(); // ':'
        int separation = _pos;
        SkipSpaces();

        if (IsBreakOrEnd(Peek()) || Peek() == (byte)'#')
            return ParseMappingValue(indent);

        // A compact sequence or mapping on the indicator's line is indented by the spaces before it, which a tab cannot
        // provide.
        if (_source.AsSpan(separation, _pos - separation).Contains((byte)'\t') && AtCompactCollectionStart())
            throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlTabIndentation);

        // Otherwise the value is a block node in its own right, so it may be a compact collection at its own column.
        return ParseBlockNode(indent + 1);
    }

    /// <summary>
    /// Determines whether the content at the cursor begins a compact block collection on the current line: a block
    /// sequence entry, or a mapping entry whose simple key is followed by a value indicator.
    /// </summary>
    /// <returns><see langword="true" /> when a compact sequence or mapping begins at the cursor.</returns>
    private bool AtCompactCollectionStart()
    {
        byte c = Peek();
        if (c == (byte)'-' && IsBlankOrBreakOrEnd(PeekAt(1)))
            return true;

        // Node properties begin a compact mapping when an implicit key follows them on the line.
        if (c is (byte)'&' or (byte)'!')
            return PropertiesPrecedeImplicitKey();

        // Flow collections, aliases, and block scalars begin other nodes, even when a ':' follows later on the line.
        return c is not ((byte)'[' or (byte)'{' or (byte)'*' or (byte)'|' or (byte)'>')
            && TryDetectBlockMapping(CurrentColumn());
    }

    /// <summary>
    /// Parses the value portion of a block mapping entry, which may appear on the same line or on more-indented
    /// following lines.
    /// </summary>
    /// <param name="keyIndent">The indentation of the entry's key.</param>
    /// <returns>The row index of the value node.</returns>
    private int ParseMappingValue(int keyIndent)
    {
        SkipSpaces();

        // Value on the same line.
        if (!IsBreakOrEnd(Peek()) && Peek() != (byte)'#')
            return ParseInlineOrBlockValue(keyIndent);

        SkipLineTrailing();
        SkipBlankCommentLines();

        if (AtStreamEnd() || AtDocumentBoundary())
            return NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, null, null);

        int col = CurrentColumn();

        // A block sequence value may be indented at the same column as its key (the compact style of spec
        // Example 8.22, e.g. "a:\n- 1\n- 2"). A more-indented sequence is handled by the block-node parse below.
        if (col == keyIndent && Peek() == (byte)'-' && IsBlankOrBreakOrEnd(PeekAt(1)))
            return ParseBlockSequence(col, null, null);

        if (col <= keyIndent)
            return NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, null, null);

        return ParseBlockNode(keyIndent + 1);
    }

    /// <summary>
    /// Parses a value that begins on the current line, dispatching to flow, alias, block-scalar, or scalar parsing, and
    /// recognizing a nested block sequence that begins at the key's own column on following lines.
    /// </summary>
    /// <param name="keyIndent">The indentation of the entry's key.</param>
    /// <returns>The row index of the value node.</returns>
    private int ParseInlineOrBlockValue(int keyIndent)
    {
        string? anchor = TryReadAnchorAndTag(out string? tag);
        SkipSpaces();

        byte c = Peek();
        if (IsBreakOrEnd(c) || c == (byte)'#')
        {
            SkipLineTrailing();
            SkipBlankCommentLines();

            // A block sequence may be indented at the same column as its key.
            if (!AtStreamEnd() && !AtDocumentBoundary() && CurrentColumn() >= keyIndent
                && Peek() == (byte)'-' && IsBlankOrBreakOrEnd(PeekAt(1)))
            {
                return Finish(ParseBlockSequence(CurrentColumn(), anchor, tag), anchor);
            }

            if (AtStreamEnd() || AtDocumentBoundary() || CurrentColumn() <= keyIndent)
                return Finish(NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, anchor, tag), anchor);

            return Finish(ParseBlockNode(keyIndent + 1), anchor);
        }

        // A block sequence cannot begin on the same line as the mapping value indicator.
        if (c == (byte)'-' && IsBlankOrBreakOrEnd(PeekAt(1)))
            throw Error(YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

        if (c == (byte)'[' || c == (byte)'{')
        {
            int flow = ParseFlowNodeFromBlock(keyIndent);
            ApplyProperties(flow, anchor, tag);
            SkipLineTrailing();
            return Finish(flow, anchor);
        }

        if (c == (byte)'*')
        {
            if (anchor is not null || tag is not null)
                throw Error(YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

            int alias = ParseAlias();
            SkipLineTrailing();
            return Finish(alias, anchor);
        }

        if (c == (byte)'|' || c == (byte)'>')
            return Finish(ParseBlockScalar(keyIndent, anchor, tag), anchor);

        int scalar = ParseBlockScalarPlainOrQuoted(keyIndent + 1);
        ApplyProperties(scalar, anchor, tag);
        return Finish(scalar, anchor);
    }

    /// <summary>
    /// Parses a block sequence whose entries begin at the given indentation, counting it toward the nesting depth.
    /// </summary>
    /// <param name="indent">The column at which each <c>-</c> entry marker appears.</param>
    /// <param name="anchor">The anchor captured for the sequence node, or <see langword="null" />.</param>
    /// <param name="tag">The tag captured for the sequence node, or <see langword="null" />.</param>
    /// <returns>The row index of the sequence.</returns>
    /// <exception cref="YamlFormatException">The sequence would nest deeper than the maximum depth.</exception>
    private int ParseBlockSequence(int indent, string? anchor, string? tag)
    {
        EnterCollection();
        try
        {
            return ParseBlockSequenceCore(indent, anchor, tag);
        }
        finally
        {
            _depth--;
        }
    }

    /// <summary>
    /// Parses a block sequence whose entries begin at the given indentation, after the depth guard has been applied.
    /// </summary>
    /// <param name="indent">The column at which each <c>-</c> entry marker appears.</param>
    /// <param name="anchor">The anchor captured for the sequence node, or <see langword="null" />.</param>
    /// <param name="tag">The tag captured for the sequence node, or <see langword="null" />.</param>
    /// <returns>The row index of the sequence.</returns>
    private int ParseBlockSequenceCore(int indent, string? anchor, string? tag)
    {
        int sequence = NewContainer(YamlReaderNodeKind.Sequence, _pos, anchor, tag);

        while (true)
        {
            SkipBlankCommentLines();
            if (AtStreamEnd() || AtDocumentBoundary())
                break;

            if (CurrentColumn() != indent || Peek() != (byte)'-' || !IsBlankOrBreakOrEnd(PeekAt(1)))
                break;

            Advance(); // consume '-'

            // Most entries are a plain scalar on the dash's line, which is read in one pass.
            if (TryReadPlainItem(sequence, indent))
                continue;

            bool separationHasTab = false;
            while (Peek() is (byte)' ' or (byte)'\t')
            {
                if (Peek() == (byte)'\t')
                    separationHasTab = true;

                _pos++;
            }

            // A tab cannot indent a compact sequence or mapping that begins on the dash's line.
            if (separationHasTab && AtCompactCollectionStart())
                throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlTabIndentation);

            // The entry's node is indented from the dash (YAML 1.2.2 section 8.2.1), whether it begins on the dash's
            // line or a later one: its content, and any line it continues onto, reaches at least the column after the
            // dash, and a block scalar counts its indentation from the dash's column. A compact collection on the dash's
            // line keeps its entries at its own column.
            int element;
            if (IsBreakOrEnd(Peek()) || Peek() == (byte)'#')
            {
                SkipLineTrailing();
                SkipBlankCommentLines();
                if (!AtStreamEnd() && !AtDocumentBoundary() && CurrentColumn() > indent)
                    element = ParseBlockNode(indent + 1, indent);
                else
                    element = NewScalar(YamlValueKind.Null, 0, YamlScalarStyle.Plain, _pos, null, null);
            }
            else
            {
                element = ParseBlockNode(indent + 1, indent);
            }

            AppendChild(sequence, element);
        }

        return sequence;
    }

    /// <summary>
    /// Reads the text that names a mapping key, for a key node parsed as a node (a flow, flow-pair, or explicit key).
    /// </summary>
    /// <param name="row">The row index of the key node.</param>
    /// <param name="keyOffset">The byte offset at which the key, or its first node property, begins.</param>
    /// <returns>
    /// The scalar's text as written, after quoting and escapes are processed, as an implicit block key is named: the
    /// decoded text of a string scalar, and the source text of a scalar that resolved to another value.
    /// </returns>
    /// <exception cref="YamlFormatException">
    /// The key is a sequence, a mapping, or an alias; the error is reported where the key begins.
    /// </exception>
    private YamlText KeyTextOf(int row, int keyOffset)
    {
        ref YamlReaderRow r = ref _store[row];

        // A key is named by its text, never by the value the schema resolves the text to, so that 0x10 and 16, or y and
        // yes under YAML 1.1, stay distinct keys in every key form.
        if (r.Kind == YamlReaderNodeKind.Scalar)
            return r.ValueKind == YamlValueKind.String ? r.GetText() : new YamlText(r.Offset, r.SourceLength, decoded: false);

        // A sequence, mapping, or alias used as a key cannot be represented in the JSON-compatible tree profile. The
        // cursor has moved past the key by now, so the error is placed where the key begins.
        throw ErrorAt(keyOffset, YamlResourceStrings.Format_Invalid_YamlComplexKeyUnsupported);
    }

    /// <summary>
    /// Adds a key/value entry to a mapping, applying the configured duplicate-key policy.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    /// <param name="valueRow">The row index of the entry's value node.</param>
    /// <param name="key">The key's text.</param>
    /// <param name="keyOffset">The byte offset at which the key begins, where a duplicate key is reported.</param>
    /// <param name="mergeKey">Whether the key is the plain, untagged scalar <c>&lt;&lt;</c>.</param>
    /// <exception cref="YamlFormatException">
    /// The key duplicates an existing key and the policy is <see cref="YamlDuplicateKeyBehavior.Throw" />, or, while
    /// merge keys are expanded, the key is a second merge key in the mapping, whatever the policy.
    /// </exception>
    /// <remarks>
    /// A key duplicates another exactly when their texts' bytes are equal, since every text is valid UTF-8. The keys of
    /// a mapping of up to <see cref="LinearKeyScanLimit" /> entries are compared with the new key one by one; a larger
    /// mapping's keys are also held in the parse's key index, which finds the same key.
    /// </remarks>
    private void AddMappingChild(int mapping, int valueRow, YamlText key, int keyOffset, bool mergeKey)
    {
        _store[valueRow].SetKey(key);

        // While merge keys are expanded, the merge key is not the string "<<": it never collides with a quoted "<<",
        // and a mapping holds at most one, whatever the duplicate-key policy, since several merges are written as one
        // merge key whose value is a sequence.
        if (mergeKey && _mergeKeyBehavior == YamlMergeKeyBehavior.Expand)
        {
            ref YamlReaderRow m = ref _store[mapping];
            if ((m.Flags & YamlReaderRowFlags.HasMergeKey) != 0)
                throw ErrorAt(keyOffset, YamlResourceStrings.Format_Invalid_YamlDuplicateMergeKey);

            m.Flags |= YamlReaderRowFlags.HasMergeKey;
            _store[valueRow].Flags |= YamlReaderRowFlags.MergeKey;
            _documentHasMergeKeys = true;
            AppendChild(mapping, valueRow);
            return;
        }

        bool indexed = (_store[mapping].Flags & YamlReaderRowFlags.KeyIndexed) != 0;
        int existing = indexed ? KeyIndexFor().Find(mapping, key) : FindKeyByScan(mapping, key);
        if (existing >= 0)
        {
            switch (_duplicateKeyBehavior)
            {
                case YamlDuplicateKeyBehavior.UseFirst:
                    return;

                case YamlDuplicateKeyBehavior.UseLast:
                    RemoveChild(mapping, existing);
                    AppendChild(mapping, valueRow);
                    if (indexed)
                        _keyIndex!.Replace(mapping, key, valueRow);

                    return;

                default:
                    throw ErrorAt(keyOffset, YamlResourceStrings.Format_Invalid_YamlDuplicateKey);
            }
        }

        AppendChild(mapping, valueRow);
        if (indexed)
            _keyIndex!.Add(mapping, key, valueRow);
        else if (_store[mapping].ChildCount > LinearKeyScanLimit)
            IndexMappingKeys(mapping);
    }

    /// <summary>
    /// Finds the entry of a mapping whose key equals the supplied key by comparing the key with each entry's.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    /// <param name="key">The key to find.</param>
    /// <returns>The row index of the entry's value, or <c>-1</c> when no entry has the key.</returns>
    /// <remarks>
    /// The value of an expanded merge key is not named by its key, so it is passed over.
    /// </remarks>
    private int FindKeyByScan(int mapping, YamlText key)
    {
        ReadOnlySpan<byte> text = _store.GetSpan(key);
        for (int child = _store[mapping].FirstChild; child >= 0; child = _store[child].NextSibling)
        {
            ref YamlReaderRow r = ref _store[child];
            if (r.KeyLength == text.Length && (r.Flags & YamlReaderRowFlags.MergeKey) == 0
                && _store.GetSpan(r.GetKey()).SequenceEqual(text))
            {
                return child;
            }
        }

        return -1;
    }

    /// <summary>
    /// Enters every key of a mapping that has outgrown the scan in the parse's key index, and marks the mapping as
    /// indexed.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    private void IndexMappingKeys(int mapping)
    {
        KeyIndex index = KeyIndexFor();
        for (int child = _store[mapping].FirstChild; child >= 0; child = _store[child].NextSibling)
        {
            ref YamlReaderRow r = ref _store[child];
            if ((r.Flags & YamlReaderRowFlags.MergeKey) == 0)
                index.Add(mapping, r.GetKey(), child);
        }

        _store[mapping].Flags |= YamlReaderRowFlags.KeyIndexed;
    }

    /// <summary>
    /// Gets the parse's key index, creating it on first use, over the store being populated.
    /// </summary>
    /// <returns>The key index.</returns>
    private KeyIndex KeyIndexFor()
    {
        KeyIndex index = _keyIndex ??= new KeyIndex();
        index.Attach(_store);
        return index;
    }

    /// <summary>
    /// Determines whether a key node is the merge key: the plain, untagged scalar <c>&lt;&lt;</c>.
    /// </summary>
    /// <param name="row">The row index of the key node.</param>
    /// <returns>
    /// <see langword="true" /> when the key is the plain, untagged scalar <c>&lt;&lt;</c>; otherwise
    /// <see langword="false" />, including for a quoted or tagged <c>&lt;&lt;</c>, which is an ordinary key.
    /// </returns>
    private bool IsMergeKeyNode(int row)
    {
        ref YamlReaderRow r = ref _store[row];
        return r.Kind == YamlReaderNodeKind.Scalar && r.ScalarStyle == YamlScalarStyle.Plain && _store.TagOf(ref r) == 0
            && r.ValueKind == YamlValueKind.String && _store.GetSpan(r.GetText()).SequenceEqual("<<"u8);
    }

    /// <summary>
    /// Removes a child from a container by locating its predecessor and unlinking it.
    /// </summary>
    /// <param name="parent">The container row index.</param>
    /// <param name="child">The child row index to remove.</param>
    private void RemoveChild(int parent, int child)
    {
        int first = _store[parent].FirstChild;
        if (first == child)
        {
            UnlinkChild(parent, child, -1);
            return;
        }

        int previous = first;
        while (previous >= 0 && _store[previous].NextSibling != child)
            previous = _store[previous].NextSibling;

        if (previous >= 0)
            UnlinkChild(parent, child, previous);
    }

    /// <summary>
    /// Enters a sequence or mapping, counting it toward the nesting depth. Only collections count, so a maximum depth
    /// of N admits N nested collections whatever scalar sits at the deepest level.
    /// </summary>
    /// <exception cref="YamlFormatException">The collection would nest deeper than the maximum depth.</exception>
    private void EnterCollection()
    {
        if (++_depth > _maxDepth)
            throw Error(string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlNestingTooDeep, _maxDepth));
    }

    /// <summary>
    /// Creates the format exception for a parse error at the current position.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <returns>The exception to throw.</returns>
    private YamlFormatException Error(string message) =>
        new(message, _line + 1, CurrentColumn() + 1, _pos);
}
