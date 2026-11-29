// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlReaderRow.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.InteropServices;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// A single node in the flat row store produced by <see cref="TomlDocumentBuilder" />: a table, an array, or a decoded
/// scalar. Children are held as an index-linked list (<see cref="FirstChild" /> … <see cref="NextSibling" />) rather
/// than a contiguous span, so the builder can append out-of-line <c>[table]</c> content to an already-recorded table
/// without shifting rows. The same store backs random-access navigation in <c>TomlDocument</c> and the depth-first
/// cursor in <see cref="TomlDocumentReader" />, so no separate tree or token list is materialized.
/// </summary>
/// <remarks>
/// <para>
/// No row holds a reference. The key under which a row sits in its parent table is held as the span of its UTF-8 bytes:
/// in the source for a key without escapes, which a bare or literal key always is, and otherwise in a store beside the
/// rows of the UTF-8 bytes of the key's decoded text. Two keys are therefore equal exactly when their bytes are, since
/// the lexer has validated the source as UTF-8 and the text an escaped key decodes to is well formed. A numeric,
/// Boolean, or date/time scalar packs its value into <see cref="ScalarBits" /> (with <see cref="ScalarOffsetMinutes" />
/// for an offset date-time), and a string scalar packs its content's source span into <see cref="ScalarBits" />
/// instead - decoded on demand from the retained source rather than at parse. The <c>As…</c> value accessors and the
/// <c>StringContent…</c> span accessors are the single counterpart to the packing the builder performs, so the two
/// cannot drift.
/// </para>
/// <para>
/// A row is 32 bytes. A scalar and a container never use each other's fields, so the fields only a scalar reads share
/// their bytes with the fields only a container reads: <see cref="ScalarBits" /> with <see cref="FirstChild" /> and
/// <see cref="LastChild" />, and <see cref="ScalarOffsetMinutes" /> with <see cref="ChildCount" />. A field of the
/// other kind of row therefore holds no meaningful value, and the builder never initializes one, which would overwrite
/// the row's own; every reader of a container field checks <see cref="Kind" />, directly or through the element it
/// walks, before it reads one.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Explicit)]
internal struct TomlReaderRow
{
    /// <summary>The bit within the low 32 bits of <see cref="ScalarBits" /> that flags a string scalar's content as escaped.</summary>
    private const uint EscapeFlag = 0x8000_0000U;

    /// <summary>The mask selecting a string scalar's content length from the low 32 bits of <see cref="ScalarBits" />.</summary>
    private const uint LengthMask = 0x7FFF_FFFFU;

    /// <summary>The bit of <see cref="KeyLength" /> that places a key's bytes in the store of escaped keys rather than in the source.</summary>
    private const int EscapedKeyFlag = int.MinValue;

    /// <summary>The offset at which the UTF-8 bytes of the key under which this row sits in its parent table begin: in the source, or in the store of escaped keys when <see cref="KeyIsEscaped" /> is set. Unused for an array element or the document root, which no key names.</summary>
    [FieldOffset(0)]
    public int KeyStart;

    /// <summary>The number of UTF-8 bytes of the key, with <see cref="EscapedKeyFlag" /> set when they lie in the store of escaped keys; read through <see cref="KeyByteCount" /> and <see cref="KeyIsEscaped" />.</summary>
    [FieldOffset(4)]
    public int KeyLength;

    /// <summary>For a scalar, the packed payload, interpreted by <see cref="TokenType" />. A value-type scalar stores its value: the integer itself; the float reinterpreted with <see cref="BitConverter.DoubleToInt64Bits(double)" />; zero or one for a Boolean; the day number for a local date; or the tick count for a local time, a local date-time, or the local clock time of an offset date-time. A string scalar stores its content's source span, packed by <see cref="PackStringSpan(int, int, bool)" />. It shares its bytes with <see cref="FirstChild" /> and <see cref="LastChild" />, so it is meaningless for a table or array.</summary>
    [FieldOffset(8)]
    public long ScalarBits;

    /// <summary>For a table or array, the row index of its first child, or <c>-1</c> when it has none. It shares its bytes with <see cref="ScalarBits" />, so it is meaningless for a scalar.</summary>
    [FieldOffset(8)]
    public int FirstChild;

    /// <summary>For a table or array, the row index of its last child, used to append in constant time during the build, or <c>-1</c>. It shares its bytes with <see cref="ScalarBits" />, so it is meaningless for a scalar.</summary>
    [FieldOffset(12)]
    public int LastChild;

    /// <summary>The zero-based source byte offset at which the node begins.</summary>
    [FieldOffset(16)]
    public int Offset;

    /// <summary>The row index of the sibling that follows this row within its parent, or <c>-1</c> when it is the last child.</summary>
    [FieldOffset(20)]
    public int NextSibling;

    /// <summary>For a table or array, the number of children: key/value pairs for a table, elements for an array. It shares its bytes with <see cref="ScalarOffsetMinutes" />, so it is meaningless for a scalar.</summary>
    [FieldOffset(24)]
    public int ChildCount;

    /// <summary>For an offset date-time scalar, the UTC offset in whole minutes; zero for every other scalar. It shares its bytes with <see cref="ChildCount" />, so it is meaningless for a table or array.</summary>
    [FieldOffset(24)]
    public short ScalarOffsetMinutes;

    /// <summary>The kind of node: <see cref="TomlReaderNodeKind.Table" />, <see cref="TomlReaderNodeKind.Array" />, or <see cref="TomlReaderNodeKind.Scalar" />.</summary>
    [FieldOffset(28)]
    public TomlReaderNodeKind Kind;

    /// <summary>The structural classifications recorded while building, used to enforce TOML's table rules.</summary>
    [FieldOffset(29)]
    public TomlReaderRowFlags Flags;

    /// <summary>The nesting depth of a table within its tree, where the document root is zero, used to bound nesting created by dotted keys and header paths; it never exceeds <see cref="TomlLimits.AbsoluteMaxDepth" />.</summary>
    [FieldOffset(30)]
    public byte Depth;

    /// <summary>The token type that classifies a scalar, held as its underlying value so that it fits one byte; <see cref="TomlTokenType.None" /> for a table or array.</summary>
    [FieldOffset(31)]
    private byte _tokenType;

    /// <summary>
    /// Gets or sets the token type that classifies a scalar.
    /// </summary>
    /// <value>
    /// The scalar's token type, or <see cref="TomlTokenType.None" /> for a table or array, which leave it unset.
    /// </value>
    public TomlTokenType TokenType
    {
        readonly get => (TomlTokenType)_tokenType;
        set => _tokenType = (byte)value;
    }

    /// <summary>
    /// Gets the source byte offset at which this string scalar's content begins, inside its delimiters.
    /// </summary>
    /// <value>
    /// The content start offset, paired with <see cref="StringContentLength" /> to slice the retained source.
    /// </value>
    public readonly int StringContentStart =>
        (int)(ScalarBits >> 32);

    /// <summary>
    /// Gets the byte length of this string scalar's content.
    /// </summary>
    /// <value>The content length, paired with <see cref="StringContentStart" /> to slice the retained source.</value>
    public readonly int StringContentLength =>
        (int)((uint)ScalarBits & LengthMask);

    /// <summary>
    /// Gets a value indicating whether this string scalar's content carries escapes that decoding must resolve.
    /// </summary>
    /// <value><see langword="true" /> when the content must be unescaped rather than transcoded directly.</value>
    public readonly bool StringHasEscapes =>
        ((uint)ScalarBits & EscapeFlag) != 0;

    /// <summary>
    /// Packs a string scalar's content source span and escape state into the 64-bit <see cref="ScalarBits" /> payload.
    /// </summary>
    /// <param name="start">The source byte offset at which the content begins.</param>
    /// <param name="length">The content length in bytes, which must be less than 2^31.</param>
    /// <param name="hasEscapes">Whether the content carries escapes that decoding must resolve.</param>
    /// <returns>The packed payload: the start in the high 32 bits, the length and escape flag in the low 32.</returns>
    public static long PackStringSpan(int start, int length, bool hasEscapes) =>
        ((long)(uint)start << 32) | (uint)length | (hasEscapes ? EscapeFlag : 0U);

    /// <summary>
    /// Decodes this integer scalar's value.
    /// </summary>
    /// <returns>The 64-bit signed integer.</returns>
    public readonly long AsInt64() =>
        ScalarBits;

    /// <summary>
    /// Decodes this float scalar's value.
    /// </summary>
    /// <returns>The IEEE 754 binary64 value.</returns>
    public readonly double AsDouble() =>
        BitConverter.Int64BitsToDouble(ScalarBits);

    /// <summary>
    /// Decodes this Boolean scalar's value.
    /// </summary>
    /// <returns>The Boolean value.</returns>
    public readonly bool AsBoolean() =>
        ScalarBits != 0;

    /// <summary>
    /// Decodes this local-date scalar's value.
    /// </summary>
    /// <returns>The local date.</returns>
    public readonly DateOnly AsDateOnly() =>
        DateOnly.FromDayNumber((int)ScalarBits);

    /// <summary>
    /// Decodes this local-time scalar's value.
    /// </summary>
    /// <returns>The local time.</returns>
    public readonly TimeOnly AsTimeOnly() =>
        new(ScalarBits);

    /// <summary>
    /// Decodes this local-date-time scalar's value.
    /// </summary>
    /// <returns>
    /// The local date-time, whose <see cref="DateTime.Kind" /> is <see cref="DateTimeKind.Unspecified" />.
    /// </returns>
    public readonly DateTime AsDateTime() =>
        new(ScalarBits, DateTimeKind.Unspecified);

    /// <summary>
    /// Decodes this offset-date-time scalar's value.
    /// </summary>
    /// <returns>The offset date-time.</returns>
    public readonly DateTimeOffset AsDateTimeOffset() =>
        new(ScalarBits, new TimeSpan(0, ScalarOffsetMinutes, 0));

    /// <summary>
    /// Gets the number of UTF-8 bytes of the key under which this row sits in its parent table.
    /// </summary>
    /// <value>The key's byte count, which is zero for an empty key.</value>
    public readonly int KeyByteCount =>
        KeyLength & ~EscapedKeyFlag;

    /// <summary>
    /// Gets a value indicating whether the key's bytes lie in the store of escaped keys rather than in the source.
    /// </summary>
    /// <value>
    /// <see langword="true" /> for a key spelled with escapes, whose bytes are those of its decoded text.
    /// </value>
    public readonly bool KeyIsEscaped =>
        (KeyLength & EscapedKeyFlag) != 0;

    /// <summary>
    /// Packs the span of a key's UTF-8 bytes into the value <see cref="KeyLength" /> holds.
    /// </summary>
    /// <param name="byteCount">The number of bytes in the key.</param>
    /// <param name="escaped">
    /// <see langword="true" /> when the bytes lie in the store of escaped keys rather than in the source.
    /// </param>
    /// <returns>The byte count, with the escaped-key bit set when <paramref name="escaped" /> is set.</returns>
    public static int PackKeyLength(int byteCount, bool escaped) =>
        escaped ? byteCount | EscapedKeyFlag : byteCount;

    /// <summary>
    /// Returns the UTF-8 bytes of the key under which this row sits in its parent table.
    /// </summary>
    /// <param name="source">The source the row store was parsed from.</param>
    /// <param name="escapedKeys">The store of the decoded bytes of the keys spelled with escapes.</param>
    /// <returns>The key's bytes, which are the UTF-8 encoding of the key's text.</returns>
    public readonly ReadOnlySpan<byte> GetKey(ReadOnlySpan<byte> source, ReadOnlySpan<byte> escapedKeys) =>
        GetKey(KeyStart, KeyLength, source, escapedKeys);

    /// <summary>
    /// Returns the UTF-8 bytes of a key held, as a row holds its key, as a start and a packed length.
    /// </summary>
    /// <param name="keyStart">The offset at which the key's bytes begin.</param>
    /// <param name="keyLength">The key's byte count, packed by <see cref="PackKeyLength(int, bool)" />.</param>
    /// <param name="source">The source the row store was parsed from.</param>
    /// <param name="escapedKeys">The store of the decoded bytes of the keys spelled with escapes.</param>
    /// <returns>The key's bytes, in <paramref name="source" /> or in <paramref name="escapedKeys" />.</returns>
    public static ReadOnlySpan<byte> GetKey(int keyStart, int keyLength, ReadOnlySpan<byte> source, ReadOnlySpan<byte> escapedKeys) =>
        (keyLength & EscapedKeyFlag) == 0 ? source.Slice(keyStart, keyLength) : escapedKeys.Slice(keyStart, keyLength & ~EscapedKeyFlag);
}
