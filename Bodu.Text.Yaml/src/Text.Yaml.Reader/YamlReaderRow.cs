// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlReaderRow.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// A single node in the flat, index-linked document store produced by the parser. Rows are appended in document order
/// and linked into a tree through child and sibling indices, so the store materializes the node graph without per-node
/// heap objects.
/// </summary>
/// <remarks>
/// <para>
/// A row holds no object reference: text is held as a span of the store's source or decoded-text buffer, and the anchor
/// and tag of a node as an index into the store's node properties. The row is therefore copied, grown and returned to a
/// pool as plain memory, and the garbage collector never scans a row buffer.
/// </para>
/// <para>
/// The payload word serves each kind of node: a scalar's value or text, a sequence's or mapping's child count and last
/// child, and an alias's target and name. Every reader of a part of it tests the node's kind first. The word comes
/// first, so that it is aligned without padding, and the row takes 40 bytes.
/// </para>
/// </remarks>
internal struct YamlReaderRow
{
    /// <summary>The mask of the high half of <see cref="ScalarBits" />.</summary>
    private const long HighHalf = unchecked((long)0xFFFFFFFF00000000UL);

    /// <summary>The payload word. A scalar holds an integer or Boolean directly, a floating-point value as its raw bits, and the text of a string as a packed span (see <see cref="PackTextSpan" />) of the buffer <see cref="YamlReaderRowFlags.TextDecoded" /> selects; a sequence or mapping its <see cref="ChildCount" /> and <see cref="LastChild" />; an alias its <see cref="AliasTarget" /> and <see cref="AliasName" />.</summary>
    public long ScalarBits;

    /// <summary>The structural kind of the node.</summary>
    public YamlReaderNodeKind Kind;

    /// <summary>Structural markers describing how the row was produced and where its text is held.</summary>
    public YamlReaderRowFlags Flags;

    /// <summary>The resolved scalar value kind, held as a byte; see <see cref="ValueKind" />.</summary>
    private byte _valueKind;

    /// <summary>The presentation style of a scalar node, held as a byte; see <see cref="ScalarStyle" />.</summary>
    private byte _scalarStyle;

    /// <summary>The zero-based byte offset in the source at which the node begins.</summary>
    public int Offset;

    /// <summary>The byte length of a plain scalar's source text, which begins at <see cref="Offset" />, when the scalar resolved to a value other than a string; otherwise zero.</summary>
    public int SourceLength;

    /// <summary>The row index of the first child, or <c>-1</c> when the node has no children, as a scalar or an alias never has.</summary>
    public int FirstChild;

    /// <summary>The row index of the next sibling, or <c>-1</c> when this is the last child of its parent.</summary>
    public int NextSibling;

    /// <summary>The start of the decoded key text when this row is a mapping value, in the buffer <see cref="YamlReaderRowFlags.KeyDecoded" /> selects.</summary>
    public int KeyStart;

    /// <summary>The byte length of the decoded key text when this row is a mapping value, or <c>-1</c> for a sequence element and the root, which have no key.</summary>
    public int KeyLength;

    /// <summary>The one-based index in the store's node properties of the node's anchor and tag, or zero when it has neither.</summary>
    public int Properties;

    /// <summary>
    /// Gets or sets the resolved scalar value kind, meaningful only when <see cref="Kind" /> is a scalar.
    /// </summary>
    /// <value>The value kind.</value>
    public YamlValueKind ValueKind
    {
        readonly get => (YamlValueKind)_valueKind;
        set => _valueKind = (byte)value;
    }

    /// <summary>
    /// Gets or sets the presentation style of a scalar node.
    /// </summary>
    /// <value>The scalar style; <see cref="YamlScalarStyle.Any" /> for a sequence or mapping.</value>
    public YamlScalarStyle ScalarStyle
    {
        readonly get => (YamlScalarStyle)_scalarStyle;
        set => _scalarStyle = (byte)value;
    }

    /// <summary>
    /// Gets or sets the number of children of a sequence or mapping: its key/value pairs or its elements.
    /// </summary>
    /// <value>
    /// The child count, held in the low half of <see cref="ScalarBits" />; meaningful only for a sequence or mapping.
    /// </value>
    public int ChildCount
    {
        readonly get => (int)ScalarBits;
        set => ScalarBits = (ScalarBits & HighHalf) | (uint)value;
    }

    /// <summary>
    /// Gets or sets the row index of the last child of a sequence or mapping, kept for O(1) append during the build.
    /// </summary>
    /// <value>
    /// The last child's row index, or <c>-1</c> when the container is empty, held in the high half of
    /// <see cref="ScalarBits" />; meaningful only for a sequence or mapping.
    /// </value>
    public int LastChild
    {
        readonly get => (int)(ScalarBits >> 32);
        set => ScalarBits = ((long)value << 32) | (uint)ScalarBits;
    }

    /// <summary>
    /// Gets or sets the row index an alias resolves to.
    /// </summary>
    /// <value>
    /// The resolved target row index, or <c>-1</c> until the alias is resolved, held in the low half of
    /// <see cref="ScalarBits" />; meaningful only for an alias.
    /// </value>
    public int AliasTarget
    {
        readonly get => (int)ScalarBits;
        set => ScalarBits = (ScalarBits & HighHalf) | (uint)value;
    }

    /// <summary>
    /// Gets or sets the name an alias refers to.
    /// </summary>
    /// <value>
    /// The one-based index of the name in the store's name table, or zero for an alias a merge injected, held in the
    /// high half of <see cref="ScalarBits" />; meaningful only for an alias.
    /// </value>
    public int AliasName
    {
        readonly get => (int)(ScalarBits >> 32);
        set => ScalarBits = ((long)value << 32) | (uint)ScalarBits;
    }

    /// <summary>
    /// Gets the high 32 bits of <see cref="ScalarBits" /> as the start offset of a string scalar's text span.
    /// </summary>
    /// <value>The zero-based byte offset of the scalar's text in its buffer.</value>
    public readonly int TextStart => (int)(ScalarBits >> 32);

    /// <summary>
    /// Gets the low 32 bits of <see cref="ScalarBits" /> as the length of a string scalar's text span.
    /// </summary>
    /// <value>The byte length of the scalar's text.</value>
    public readonly int TextLength => (int)(ScalarBits & 0xFFFFFFFF);

    /// <summary>
    /// Gets a value indicating whether the row is a mapping value, which carries the key that names it.
    /// </summary>
    /// <value><see langword="true" /> when the row has a key; otherwise <see langword="false" />.</value>
    public readonly bool HasKey => KeyLength >= 0;

    /// <summary>
    /// Creates a row of the given kind with no children, no siblings, no key, no properties and, for an alias, no
    /// target.
    /// </summary>
    /// <param name="kind">The structural kind of the node.</param>
    /// <param name="offset">The byte offset in the source at which the node begins.</param>
    /// <returns>The row.</returns>
    public static YamlReaderRow Create(YamlReaderNodeKind kind, int offset) =>
        new()
        {
            Kind = kind,
            Offset = offset,
            FirstChild = -1,
            NextSibling = -1,
            KeyLength = -1,
            ScalarBits = kind switch
            {
                YamlReaderNodeKind.Sequence or YamlReaderNodeKind.Mapping => HighHalf,
                YamlReaderNodeKind.Alias => 0xFFFFFFFFL,
                _ => 0,
            },
        };

    /// <summary>
    /// Makes the row a plain scalar as the parser makes one for a scalar on one line, writing every field: its value,
    /// the length of its source text when it resolved to a value other than a string, and the key that names it.
    /// </summary>
    /// <param name="offset">The byte offset in the source at which the scalar begins.</param>
    /// <param name="kind">The value kind the scalar resolved to.</param>
    /// <param name="bits">
    /// The packed payload: the text span of a string (see <see cref="PackTextSpan" />), or the value of any other kind.
    /// </param>
    /// <param name="sourceLength">
    /// The byte length of the scalar's source text when it resolved to a value other than a string; otherwise zero.
    /// </param>
    /// <param name="keyStart">The byte offset in the source of the key that names the scalar, or zero for none.</param>
    /// <param name="keyLength">The byte length of the key, or <c>-1</c> when no key names the scalar.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetPlainScalar(int offset, YamlValueKind kind, long bits, int sourceLength, int keyStart, int keyLength)
    {
        ScalarBits = bits;
        Kind = YamlReaderNodeKind.Scalar;
        Flags = YamlReaderRowFlags.None;
        _valueKind = (byte)kind;
        _scalarStyle = (byte)YamlScalarStyle.Plain;
        Offset = offset;
        SourceLength = sourceLength;
        FirstChild = -1;
        NextSibling = -1;
        KeyStart = keyStart;
        KeyLength = keyLength;
        Properties = 0;
    }

    /// <summary>
    /// Makes the row a sequence or mapping as the parser makes one, before any child is added, writing every field,
    /// with the key that names it.
    /// </summary>
    /// <param name="kind">The container kind.</param>
    /// <param name="offset">The byte offset in the source at which the container begins.</param>
    /// <param name="keyStart">
    /// The byte offset in the source of the key that names the container, or zero for none.
    /// </param>
    /// <param name="keyLength">The byte length of the key, or <c>-1</c> when no key names the container.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetContainer(YamlReaderNodeKind kind, int offset, int keyStart, int keyLength)
    {
        ScalarBits = HighHalf;
        Kind = kind;
        Flags = YamlReaderRowFlags.None;
        _valueKind = 0;
        _scalarStyle = (byte)YamlScalarStyle.Any;
        Offset = offset;
        SourceLength = 0;
        FirstChild = -1;
        NextSibling = -1;
        KeyStart = keyStart;
        KeyLength = keyLength;
        Properties = 0;
    }

    /// <summary>
    /// Reads the scalar payload as a 64-bit integer.
    /// </summary>
    /// <returns>The integer value.</returns>
    public readonly long AsInt64() => ScalarBits;

    /// <summary>
    /// Reads the scalar payload as a double-precision floating-point value.
    /// </summary>
    /// <returns>The floating-point value.</returns>
    public readonly double AsDouble() => BitConverter.Int64BitsToDouble(ScalarBits);

    /// <summary>
    /// Reads the scalar payload as a boolean.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the stored bits are non-zero; otherwise <see langword="false" />.
    /// </returns>
    public readonly bool AsBoolean() => ScalarBits != 0;

    /// <summary>
    /// Makes the row a string scalar whose text is the supplied span, in the buffer the span names.
    /// </summary>
    /// <param name="text">The scalar's text.</param>
    public void SetText(YamlText text)
    {
        ValueKind = YamlValueKind.String;
        ScalarBits = PackTextSpan(text.Start, text.Length);
        Flags = text.Decoded ? Flags | YamlReaderRowFlags.TextDecoded : Flags & ~YamlReaderRowFlags.TextDecoded;
    }

    /// <summary>
    /// Records the key that names the row as a mapping value.
    /// </summary>
    /// <param name="key">The key's text.</param>
    public void SetKey(YamlText key)
    {
        KeyStart = key.Start;
        KeyLength = key.Length;
        Flags = key.Decoded ? Flags | YamlReaderRowFlags.KeyDecoded : Flags & ~YamlReaderRowFlags.KeyDecoded;
    }

    /// <summary>
    /// Gets the text of a string scalar row as a reference into its buffer.
    /// </summary>
    /// <returns>The scalar's text.</returns>
    public readonly YamlText GetText() =>
        new(TextStart, TextLength, (Flags & YamlReaderRowFlags.TextDecoded) != 0);

    /// <summary>
    /// Gets the key of a mapping value row as a reference into its buffer.
    /// </summary>
    /// <returns>The key's text; empty when the row has no key.</returns>
    public readonly YamlText GetKey() =>
        KeyLength < 0 ? default : new(KeyStart, KeyLength, (Flags & YamlReaderRowFlags.KeyDecoded) != 0);

    /// <summary>
    /// Packs the start and length of a string scalar's text span into a single payload word.
    /// </summary>
    /// <param name="start">The zero-based byte offset of the span.</param>
    /// <param name="length">The byte length of the span.</param>
    /// <returns>The packed payload word.</returns>
    public static long PackTextSpan(int start, int length) =>
        ((long)(uint)start << 32) | (uint)length;
}
