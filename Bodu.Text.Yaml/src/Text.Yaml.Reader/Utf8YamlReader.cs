// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Unicode;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Provides a forward-only, read-only token cursor over a parsed YAML document, surfacing its nodes as structural and
/// scalar tokens in document order. The token surface mirrors <see cref="System.Text.Json.Utf8JsonReader" />, but the
/// underlying reader is buffered rather than a single-pass streaming scanner.
/// </summary>
/// <remarks>
/// <para>
/// Unlike <see cref="System.Text.Json.Utf8JsonReader" />, this type is not a low-allocation single-pass streaming
/// reader. YAML cannot be tokenized in a single forward pass because indentation context, back-referencing aliases,
/// merge keys, and document boundaries all require look-ahead and composition. The constructor therefore copies the
/// source and fully parses it into an in-memory node store; <see cref="Read" /> then walks that store in document
/// order. In that respect the reader is the analog of the sibling <c>TomlDocumentReader</c> cursor rather than the
/// streaming <c>Utf8TomlReader</c> scanner.
/// </para>
/// <para>
/// The reader honors the library's YAML 1.2 core, JSON-compatible tree profile: mapping keys must resolve to scalar
/// strings, mapping keys must be unique, anchors must be unique and acyclic, and tabs are not permitted as indentation.
/// Inputs that violate the profile are rejected with <see cref="YamlFormatException" />.
/// </para>
/// <para>
/// The reader is a <see langword="ref struct" /> and cannot be boxed, stored on the heap, or captured by a lambda.
/// </para>
/// <para>
/// A copy of the reader, as an assignment makes, reads independently of the reader it was copied from, as a copy of
/// <see cref="System.Text.Json.Utf8JsonReader" /> does: the copy goes on from the token the reader stood at, and
/// reading either leaves the other where it was. A converter can therefore look ahead on a copy and go on reading the
/// original. The copies share the parsed document, which none of them changes.
/// </para>
/// </remarks>
public ref partial struct Utf8YamlReader
{
    /// <summary>The number of enclosing containers whose current child the reader holds inline.</summary>
    private const int InlineEnclosingDepth = YamlLimits.AbsoluteMaxDepth;

    /// <summary>The parse store: the rows, the source their offsets and texts refer to, and the decoded text.</summary>
    private readonly YamlReaderStore _store;

    /// <summary>The number of open mappings and sequences.</summary>
    private int _depth;

    /// <summary>Indicates whether <see cref="Read" /> has been called at least once.</summary>
    private bool _started;

    /// <summary>The type of the token at the current cursor position.</summary>
    private YamlTokenType _tokenType;

    /// <summary>The row index of the node the cursor is positioned on, or <c>-1</c> when none.</summary>
    private int _currentRow;

    /// <summary>The row of the innermost open container.</summary>
    private int _container;

    /// <summary>The row of the innermost open container's current child, or <c>-1</c> before its first child.</summary>
    private int _current;

    /// <summary>Whether the innermost open container is a mapping.</summary>
    private bool _isMapping;

    /// <summary>For a mapping, whether the value of the current entry is still to be read.</summary>
    private bool _awaitingValue;

    /// <summary>The current child of each open container beneath the innermost one, for the first <see cref="InlineEnclosingDepth" /> depths.</summary>
    private EnclosingChildren _enclosing;

    /// <summary>The current children of the open containers beneath the innermost one deeper than <see cref="_enclosing" /> holds, the deepest first; <see langword="null" /> when there are none.</summary>
    private EnclosingChildNode? _deepEnclosing;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlReader" /> struct over UTF-8 source.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML source.</param>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public Utf8YamlReader(ReadOnlySpan<byte> utf8Yaml)
        : this(utf8Yaml, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlReader" /> struct over UTF-8 source with options.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML source.</param>
    /// <param name="options">The reader options.</param>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <remarks>
    /// The reader parses a copy of the source into a store it owns, which the garbage collector reclaims with it, so
    /// the reader needs no disposal. A large document's row buffer may pass to the next reader made on the same thread;
    /// should this reader be read after that, it reads its copy of the source again (see
    /// <see cref="YamlReaderStore.ReaderRows" />).
    /// </remarks>
    public Utf8YamlReader(ReadOnlySpan<byte> utf8Yaml, YamlReaderOptions options)
    {
        YamlReaderStore store = YamlReaderStore.CreateForReader(utf8Yaml);
        YamlParser.ParseDocument(store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);
        store.TrimToSize();
        YamlReaderStore.KeepReaderRows(store, options);
        _store = store;
        _depth = 0;
        _started = false;
        _tokenType = YamlTokenType.None;
        _currentRow = -1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlReader" /> struct over the source a store already holds,
    /// parsing it into that store.
    /// </summary>
    /// <param name="store">
    /// The store holding the source, into which the rows are parsed; the caller owns it and releases it once the
    /// reader, and every copy of it, is no longer used.
    /// </param>
    /// <param name="options">The reader options.</param>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    internal Utf8YamlReader(YamlReaderStore store, YamlReaderOptions options)
    {
        YamlParser.ParseDocument(store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);
        _store = store;
        _depth = 0;
        _started = false;
        _tokenType = YamlTokenType.None;
        _currentRow = -1;
    }

    /// <summary>
    /// Gets the type of the current token.
    /// </summary>
    /// <value>The current token type, or <see cref="YamlTokenType.None" /> before the first read.</value>
    public readonly YamlTokenType TokenType => _tokenType;

    /// <summary>
    /// Gets the nesting depth of the current token, with the root at zero.
    /// </summary>
    /// <value>The current container depth.</value>
    public readonly int CurrentDepth => _depth;

    /// <summary>
    /// Gets the parse store backing this reader, shared with any subtree document view created over it.
    /// </summary>
    /// <value>The store holding the rows, with the document root at index zero, and the text they refer to.</value>
    internal readonly YamlReaderStore Store => _store;

    /// <summary>
    /// Gets the row buffer backing this reader, of which the first <see cref="YamlReaderStore.RowCount" /> rows are the
    /// document's.
    /// </summary>
    /// <value>
    /// The flat node store, with the document root at index zero; the buffer may be longer than the rows.
    /// </value>
    internal readonly YamlReaderRow[] Rows => _store.ReaderRows;

    /// <summary>
    /// Gets the number of entries of the mapping or elements of the sequence whose start token the cursor is on, so
    /// that a node built from it can be given room for them.
    /// </summary>
    /// <value>The container's child count; zero for a scalar.</value>
    internal readonly int CurrentChildCount => _store.ReaderRows[_currentRow].ChildCount;

    /// <summary>
    /// Gets the row index of the node the cursor is positioned on.
    /// </summary>
    /// <value>The current row index, or <c>-1</c> when the reader has not produced a token.</value>
    internal readonly int CurrentRow => _currentRow;

    /// <summary>
    /// Gets a value indicating whether the cursor is positioned on a plain scalar that carries no tag, the form whose
    /// type the schema resolves from its text alone.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when the current node is a plain, untagged scalar; otherwise, <see langword="false" />,
    /// including for a quoted, block or tagged scalar.
    /// </value>
    internal readonly bool IsPlainUntaggedScalar =>
        _currentRow >= 0
        && _store.ReaderRows[_currentRow] is { Kind: YamlReaderNodeKind.Scalar, ScalarStyle: YamlScalarStyle.Plain }
        && _store.TagOf(ref _store.ReaderRows[_currentRow]) == 0;

    /// <summary>
    /// Records the source position of the current token on a binding failure that carries none.
    /// </summary>
    /// <param name="exception">The binding failure.</param>
    /// <remarks>
    /// The guard on an existing offset ensures the innermost converter, the one closest to the offending value,
    /// supplies the position as the failure unwinds through the enclosing container converters. The column counts UTF-8
    /// bytes, matching <see cref="YamlFormatException" />.
    /// </remarks>
    internal readonly void StampPosition(YamlSerializationException exception)
    {
        if (exception.Offset is not null || _store is null || _currentRow < 0)
            return;

        int offset = _store.ReaderRows[_currentRow].Offset;
        (int line, int column) = YamlParser.GetLineAndColumn(_store.Source, _store.SourceLength, offset);
        exception.Offset = offset;
        exception.LineNumber = line;
        exception.ColumnNumber = column;
    }

    /// <summary>
    /// Adds what a container knows of a binding failure inside it, the path segment and, unless an inner container
    /// already gave one, the position, as the exception passes.
    /// </summary>
    /// <param name="exception">The exception to annotate.</param>
    /// <param name="segment">The key or index of the value that could not be read.</param>
    /// <returns>
    /// Always <see langword="false" />, so that an exception filter that calls this method handles nothing.
    /// </returns>
    /// <remarks>
    /// <see cref="YamlSerializationException.PrependPath" /> says why this is called from an exception filter.
    /// </remarks>
    internal readonly bool LocateFailure(YamlSerializationException exception, string segment)
    {
        StampPosition(exception);
        return exception.PrependPath(segment);
    }

    /// <summary>
    /// Advances the reader to the next token.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a token was read; <see langword="false" /> at the end of the document.
    /// </returns>
    public bool Read()
    {
        if (!_started)
        {
            _started = true;
            return BeginNode(_store.ReaderRows, 0);
        }

        if (_depth == 0)
        {
            // The document is read to its end, so its store may give its rows to the next reader on the thread.
            _store.MarkReadToEnd();
            _tokenType = YamlTokenType.None;
            return false;
        }

        // The rows are fetched once for the read, which touches no row after another reader could take them.
        YamlReaderRow[] rows = _store.ReaderRows;
        if (_isMapping)
        {
            if (_awaitingValue)
            {
                _awaitingValue = false;
                return BeginNode(rows, _current);
            }

            int next = _current < 0 ? rows[_container].FirstChild : rows[_current].NextSibling;
            if (next < 0)
            {
                _tokenType = YamlTokenType.EndMapping;
                _currentRow = _container;
                ExitContainer(rows);
                return true;
            }

            _current = next;
            _awaitingValue = true;
            _tokenType = YamlTokenType.PropertyName;
            _currentRow = next;
            return true;
        }
        else
        {
            int next = _current < 0 ? rows[_container].FirstChild : rows[_current].NextSibling;
            if (next < 0)
            {
                _tokenType = YamlTokenType.EndSequence;
                _currentRow = _container;
                ExitContainer(rows);
                return true;
            }

            _current = next;
            return BeginNode(rows, next);
        }
    }

    /// <summary>
    /// Advances the reader past the value at its current position without materializing it, so an unbound member's
    /// value is consumed and the enclosing loop resumes on the next token.
    /// </summary>
    /// <remarks>
    /// On a scalar token this is a no-op - the scalar is already fully consumed and the caller's next
    /// <see cref="Read" /> moves past it. On a container start token the reader advances to the matching end token,
    /// balancing nested containers along the way.
    /// </remarks>
    public void Skip()
    {
        if (_tokenType is not (YamlTokenType.StartMapping or YamlTokenType.StartSequence))
            return;

        int depth = 1;
        while (depth > 0 && Read())
        {
            if (_tokenType is YamlTokenType.StartMapping or YamlTokenType.StartSequence)
                depth++;
            else if (_tokenType is YamlTokenType.EndMapping or YamlTokenType.EndSequence)
                depth--;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the token after the current one is a property name or the end of a mapping: the
    /// innermost open container is a mapping whose last property, if it has one, has been read to its value's end.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when <see cref="ReadPropertyValue" /> may be called; otherwise <see langword="false" />.
    /// </value>
    internal readonly bool IsBetweenMappingEntries =>
        _depth > 0 && _isMapping && !_awaitingValue;

    /// <summary>
    /// Advances the reader past the next property name of the innermost open mapping to that property's value, as two
    /// calls of <see cref="Read" /> would, and gives the name; or, when the mapping has no more properties, to its end
    /// token, as one call would.
    /// </summary>
    /// <param name="utf8Name">
    /// When the method returns <see langword="true" />, the property name's UTF-8 bytes, those
    /// <see cref="TryGetPropertyNameUtf8" /> gives on the name's token; otherwise empty.
    /// </param>
    /// <param name="nameRow">
    /// When the method returns <see langword="true" />, the row of the property name, whose name
    /// <see cref="GetPropertyName" /> decodes; otherwise <c>-1</c>.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the reader is on the property's value; <see langword="false" /> when it is on the
    /// mapping's end token.
    /// </returns>
    /// <remarks>
    /// The caller checks <see cref="IsBetweenMappingEntries" /> first. The reader ends in the state the two calls leave
    /// it in, and the name token between them, which the calls would make current, is passed over: nothing is read from
    /// the reader at it but its name, which the name row gives afterwards.
    /// </remarks>
    internal bool ReadPropertyValue(out ReadOnlySpan<byte> utf8Name, out int nameRow)
    {
        YamlReaderRow[] rows = _store.ReaderRows;
        int next = _current < 0 ? rows[_container].FirstChild : rows[_current].NextSibling;
        if (next < 0)
        {
            _tokenType = YamlTokenType.EndMapping;
            _currentRow = _container;
            ExitContainer(rows);
            utf8Name = default;
            nameRow = -1;
            return false;
        }

        _current = next;
        utf8Name = _store.GetSpan(rows[next].GetKey());
        nameRow = next;
        return BeginNode(rows, next);
    }

    /// <summary>
    /// Returns the name of the property whose name row <see cref="ReadPropertyValue" /> gave, as
    /// <see cref="GetString" /> returns it on the name's token.
    /// </summary>
    /// <param name="nameRow">The row of the property name.</param>
    /// <returns>The decoded name, through the reader's key cache.</returns>
    internal readonly string GetPropertyName(int nameRow) =>
        _store.GetKeyString(_store.ReaderRows[nameRow].GetKey());

    /// <summary>
    /// Returns the string value of the current property name or string scalar token.
    /// </summary>
    /// <returns>The decoded string.</returns>
    /// <exception cref="InvalidOperationException">
    /// The current token is not a property name or string scalar.
    /// </exception>
    /// <remarks>
    /// A scalar's text is decoded when it is asked for, so each call returns a new string. A property name is decoded
    /// through the reader's key cache, so a key the document repeats is read as one string.
    /// </remarks>
    public readonly string GetString()
    {
        if (_tokenType == YamlTokenType.PropertyName)
            return _store.GetKeyString(_store.ReaderRows[_currentRow].GetKey());

        if (_tokenType == YamlTokenType.String)
            return _store.GetString(_store.ReaderRows[_currentRow].GetText());

        throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlReaderValueType);
    }

    /// <summary>
    /// Returns the integer value of the current integer scalar token.
    /// </summary>
    /// <returns>The 64-bit integer value.</returns>
    /// <exception cref="InvalidOperationException">The current token is not an integer scalar.</exception>
    public readonly long GetInt64()
    {
        if (_tokenType != YamlTokenType.Integer)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlReaderValueType);

        return _store.ReaderRows[_currentRow].AsInt64();
    }

    /// <summary>
    /// Returns the floating-point value of the current numeric scalar token.
    /// </summary>
    /// <returns>The double-precision value.</returns>
    /// <exception cref="InvalidOperationException">The current token is not a numeric scalar.</exception>
    public readonly double GetDouble()
    {
        // Before the first token there is no current row: the read fails as the row list it replaced failed.
        YamlReaderRow[] rows = _store.ReaderRows;
        if ((uint)_currentRow >= (uint)_store.RowCount)
            YamlParser.ThrowRowIndexOutOfRange(_currentRow);

        ref readonly YamlReaderRow r = ref rows[_currentRow];
        return _tokenType switch
        {
            YamlTokenType.Float => r.AsDouble(),
            YamlTokenType.Integer => r.AsInt64(),
            _ => throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlReaderValueType),
        };
    }

    /// <summary>
    /// Returns the boolean value of the current boolean scalar token.
    /// </summary>
    /// <returns>The boolean value.</returns>
    /// <exception cref="InvalidOperationException">The current token is not a boolean scalar.</exception>
    public readonly bool GetBoolean()
    {
        if (_tokenType != YamlTokenType.Boolean)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlReaderValueType);

        return _store.ReaderRows[_currentRow].AsBoolean();
    }

    /// <summary>
    /// Determines whether the current property name equals the given UTF-8 text.
    /// </summary>
    /// <param name="utf8Text">The UTF-8 text to compare against.</param>
    /// <returns><see langword="true" /> when the current property name matches.</returns>
    public readonly bool ValueTextEquals(ReadOnlySpan<byte> utf8Text)
    {
        if (_tokenType != YamlTokenType.PropertyName || !_store.ReaderRows[_currentRow].HasKey)
            return false;

        // The key's bytes are valid UTF-8, so text that is valid UTF-8 decodes to the key exactly when its bytes are the
        // key's. Only text that is not valid UTF-8, whose invalid sequences decode to replacement characters, is compared
        // as decoded characters.
        YamlText key = _store.ReaderRows[_currentRow].GetKey();
        if (_store.GetSpan(key).SequenceEqual(utf8Text))
            return true;

        if (Utf8.IsValid(utf8Text))
            return false;

        // The decoded UTF-16 length never exceeds the UTF-8 byte length, so a property name of typical size is compared
        // without allocating; only an unusually long key falls back to the heap.
        Span<char> chars = utf8Text.Length <= 256 ? stackalloc char[256] : new char[utf8Text.Length];
        int written = Encoding.UTF8.GetChars(utf8Text, chars);
        return _store.GetKeyString(key).AsSpan().SequenceEqual(chars[..written]);
    }

    /// <summary>
    /// Gets the UTF-8 text of the current property name without decoding it to a string, so that the serializer can
    /// match a member's name against it.
    /// </summary>
    /// <param name="utf8">
    /// When the method returns <see langword="true" />, the property name's UTF-8 bytes, which <see cref="GetString" />
    /// decodes to the name: the source as written, or, for a key whose escapes or folds had to be decoded, its decoded
    /// text. The bytes are valid until the reader's store is released.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the current token is a property name; otherwise <see langword="false" />, and
    /// <paramref name="utf8" /> is empty.
    /// </returns>
    /// <remarks>
    /// The bytes are valid UTF-8, so two names are equal as strings exactly when their bytes are equal. A caller that
    /// matches members ordinally compares the bytes with each member's UTF-8 name; a case-insensitive match, a
    /// dictionary key or a failure's path still needs <see cref="GetString" />.
    /// </remarks>
    internal readonly bool TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8)
    {
        if (_tokenType != YamlTokenType.PropertyName)
        {
            utf8 = default;
            return false;
        }

        utf8 = _store.GetSpan(_store.ReaderRows[_currentRow].GetKey());
        return true;
    }

    /// <summary>
    /// Determines whether the current property name is exactly the supplied UTF-8 text, without decoding it to a
    /// string.
    /// </summary>
    /// <param name="utf8">The UTF-8 text of a member's name.</param>
    /// <returns>
    /// <see langword="true" /> when the current token is a property name whose UTF-8 bytes equal
    /// <paramref name="utf8" />; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Unlike <see cref="ValueTextEquals" />, the comparison is of bytes alone: text that is not valid UTF-8 never
    /// matches, since no property name is invalid UTF-8.
    /// </remarks>
    internal readonly bool PropertyNameEquals(ReadOnlySpan<byte> utf8) =>
        TryGetPropertyNameUtf8(out ReadOnlySpan<byte> name) && name.SequenceEqual(utf8);

    /// <summary>
    /// Gets the UTF-8 text of the current string scalar without decoding it to a string.
    /// </summary>
    /// <param name="utf8">
    /// When the method returns <see langword="true" />, the scalar's UTF-8 bytes, which <see cref="GetString" />
    /// decodes to its value; valid until the reader's store is released.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the current token is a string scalar; otherwise <see langword="false" />, and
    /// <paramref name="utf8" /> is empty.
    /// </returns>
    internal readonly bool TryGetStringUtf8(out ReadOnlySpan<byte> utf8)
    {
        if (_tokenType != YamlTokenType.String)
        {
            utf8 = default;
            return false;
        }

        utf8 = _store.GetSpan(_store.ReaderRows[_currentRow].GetText());
        return true;
    }

    /// <summary>
    /// Begins emitting a node, producing a scalar token directly or a container-start token with a pushed frame.
    /// </summary>
    /// <param name="rows">The store's rows.</param>
    /// <param name="row">The row index of the node to begin.</param>
    /// <returns>Always <see langword="true" />.</returns>
    private bool BeginNode(YamlReaderRow[] rows, int row)
    {
        // An alias that has been resolved is read as its target, which is never itself followed further; the row is
        // looked up once when it is not such an alias. ResolveAlias resolves a row as this does.
        ref readonly YamlReaderRow r = ref rows[row];
        if (r.Kind == YamlReaderNodeKind.Alias && r.AliasTarget >= 0)
        {
            row = r.AliasTarget;
            r = ref rows[row];
        }

        _currentRow = row;
        if (r.Kind == YamlReaderNodeKind.Mapping)
        {
            _tokenType = YamlTokenType.StartMapping;
            EnterContainer(row, isMapping: true);
            return true;
        }

        if (r.Kind == YamlReaderNodeKind.Sequence)
        {
            _tokenType = YamlTokenType.StartSequence;
            EnterContainer(row, isMapping: false);
            return true;
        }

        // The token of any other node is its value kind's, looked up rather than branched on, since the kinds of the
        // scalars a document holds follow no pattern a branch could learn.
        uint valueKind = (uint)r.ValueKind;
        ReadOnlySpan<byte> scalarTokenTypes = ScalarTokenTypes;
        _tokenType = valueKind < (uint)scalarTokenTypes.Length ? (YamlTokenType)scalarTokenTypes[(int)valueKind] : YamlTokenType.Null;
        return true;
    }

    /// <summary>
    /// Gets the token type of a node that is neither a mapping nor a sequence, by its value kind: a string, integer,
    /// float or Boolean scalar's own token, and a null token for every other kind.
    /// </summary>
    /// <value>The token types, indexed by <see cref="YamlValueKind" />.</value>
    private static ReadOnlySpan<byte> ScalarTokenTypes =>
    [
        (byte)YamlTokenType.Null, // YamlValueKind.None
        (byte)YamlTokenType.Null, // YamlValueKind.Null
        (byte)YamlTokenType.Boolean, // YamlValueKind.Boolean
        (byte)YamlTokenType.Integer, // YamlValueKind.Integer
        (byte)YamlTokenType.Float, // YamlValueKind.Float
        (byte)YamlTokenType.String, // YamlValueKind.String
        (byte)YamlTokenType.Null, // YamlValueKind.Sequence
        (byte)YamlTokenType.Null, // YamlValueKind.Mapping
    ];

    /// <summary>
    /// Returns the row a node is read from: an alias that has been resolved is read as its target, as
    /// <see cref="BeginNode" /> reads it.
    /// </summary>
    /// <param name="rows">The store's rows.</param>
    /// <param name="row">The node's row.</param>
    /// <returns>The alias's target for a resolved alias; otherwise <paramref name="row" />.</returns>
    private static int ResolveAlias(YamlReaderRow[] rows, int row)
    {
        ref readonly YamlReaderRow r = ref rows[row];
        return r.Kind == YamlReaderNodeKind.Alias && r.AliasTarget >= 0 ? r.AliasTarget : row;
    }

    /// <summary>
    /// Opens a container, keeping the current child of the container that holds it beneath it.
    /// </summary>
    /// <param name="container">The container row index.</param>
    /// <param name="isMapping">Whether the container is a mapping.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnterContainer(int container, bool isMapping)
    {
        int depth = _depth;
        if (depth > 0)
        {
            int level = depth - 1;
            if ((uint)level < InlineEnclosingDepth)
                _enclosing[level] = _current;
            else
                KeepDeepEnclosingChild();
        }

        _container = container;
        _current = -1;
        _isMapping = isMapping;
        _awaitingValue = false;
        _depth = depth + 1;
    }

    /// <summary>
    /// Keeps the innermost container's current child in the list of the children deeper than the reader holds inline,
    /// which only aliases that nest the walk past the parser's maximum depth reach.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void KeepDeepEnclosingChild() =>
        _deepEnclosing = new EnclosingChildNode(_current, _deepEnclosing);

    /// <summary>
    /// Closes the innermost container, making the container that holds it the innermost again, positioned on the child
    /// the closed container was read from.
    /// </summary>
    /// <param name="rows">The store's rows.</param>
    /// <remarks>
    /// Only the current child of a container beneath the innermost one is kept: the container itself is the node its
    /// own holder's current child is read as, the document's root for the outermost, and the value of a mapping's
    /// current entry has always been begun once a container opened inside the mapping.
    /// </remarks>
    private void ExitContainer(YamlReaderRow[] rows)
    {
        int depth = _depth - 1;
        _depth = depth;
        if (depth == 0)
            return;

        int level = depth - 1;
        int current;
        int holder;
        if (level < InlineEnclosingDepth)
        {
            current = _enclosing[level];
            holder = level == 0 ? 0 : _enclosing[level - 1];
        }
        else
        {
            EnclosingChildNode node = _deepEnclosing!;
            _deepEnclosing = node.Outer;
            current = node.Current;
            holder = level - 1 < InlineEnclosingDepth ? _enclosing[level - 1] : _deepEnclosing!.Current;
        }

        int container = ResolveAlias(rows, holder);
        _container = container;
        _current = current;
        _isMapping = rows[container].Kind == YamlReaderNodeKind.Mapping;
        _awaitingValue = false;
    }
}
