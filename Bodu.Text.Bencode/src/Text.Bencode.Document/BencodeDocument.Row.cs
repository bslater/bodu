// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeDocument.Row.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Document;

public sealed partial class BencodeDocument
{
    /// <summary>
    /// Represents a single entry in the flat metadata index that <see cref="BencodeDocument" /> builds when parsing.
    /// Each row describes one Bencode value - or one dictionary key - and carries enough information to navigate the
    /// document without re-reading the source.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rows are stored in document order. A value's subtree occupies a contiguous run of rows beginning with the
    /// value's own row: an <see cref="BencodeValueKind.Array" /> is laid out as
    /// <c>[array row][element 0 subtree][element 1 subtree]…</c>, and an <see cref="BencodeValueKind.Object" /> as
    /// <c>[object row][key 0 row][value 0 subtree][key 1 row][value 1 subtree]…</c>, where each key is itself stored as
    /// a single <see cref="BencodeValueKind.ByteString" /> row.
    /// </para>
    /// <para>
    /// <see cref="NumberOfRows" /> records the length of that contiguous run, which is what allows a sibling to be
    /// located by skipping the whole of the preceding subtree in constant time per hop.
    /// </para>
    /// <para>
    /// A row holds only what its kind needs, in two 32-bit fields beside the value's encoded extent: a byte string's
    /// content length (its content ends where its encoded form ends), an integer's 64-bit value, or a container's row
    /// and child counts. Keeping a row to 20 bytes keeps the index, which has a row for every token, small beside the
    /// source it describes.
    /// </para>
    /// </remarks>
    private readonly struct Row
    {
        /// <summary>The absolute byte offset of the value's complete encoded form.</summary>
        private readonly int _rawLocation;

        /// <summary>The byte length of the value's complete encoded form.</summary>
        private readonly int _rawLength;

        /// <summary>A byte string's content length, the low 32 bits of an integer, or a container's subtree row count.</summary>
        private readonly int _first;

        /// <summary>The high 32 bits of an integer, or a container's child count; otherwise zero.</summary>
        private readonly int _second;

        /// <summary>The <see cref="BencodeValueKind" /> of the row, narrowed to a byte.</summary>
        private readonly byte _kind;

        /// <summary>Whether an integer row holds the unchecked bit pattern of an unsigned value above <see cref="long.MaxValue" />.</summary>
        private readonly bool _integerExceedsInt64;

        /// <summary>
        /// Initializes a new instance of the <see cref="Row" /> struct.
        /// </summary>
        /// <param name="kind">The kind of value the row represents.</param>
        /// <param name="first">
        /// A byte string's content length, the low 32 bits of an integer, or a container's subtree row count.
        /// </param>
        /// <param name="second">The high 32 bits of an integer, or a container's child count; otherwise zero.</param>
        /// <param name="rawLocation">The absolute byte offset of the value's complete encoded form.</param>
        /// <param name="rawLength">The byte length of the value's complete encoded form.</param>
        /// <param name="integerExceedsInt64">
        /// Whether an integer row holds the unchecked bit pattern of an unsigned value above
        /// <see cref="long.MaxValue" />.
        /// </param>
        private Row(BencodeValueKind kind, int first, int second, int rawLocation, int rawLength, bool integerExceedsInt64)
        {
            _kind = (byte)kind;
            _first = first;
            _second = second;
            _rawLocation = rawLocation;
            _rawLength = rawLength;
            _integerExceedsInt64 = integerExceedsInt64;
        }

        /// <summary>
        /// Gets the kind of value this row represents.
        /// </summary>
        /// <value>The value kind.</value>
        public BencodeValueKind Kind =>
            (BencodeValueKind)_kind;

        /// <summary>
        /// Gets the absolute byte offset of a byte string's content within the owning document's buffer.
        /// </summary>
        /// <value>
        /// The content offset of a <see cref="BencodeValueKind.ByteString" /> row, which is where its length prefix and
        /// separator end; meaningful only for that kind.
        /// </value>
        public int Location =>
            _rawLocation + _rawLength - _first;

        /// <summary>
        /// Gets the byte length of a byte string's content.
        /// </summary>
        /// <value>
        /// The content length of a <see cref="BencodeValueKind.ByteString" /> row; meaningful only for that kind.
        /// </value>
        public int Length =>
            _first;

        /// <summary>
        /// Gets the decoded value of an integer. When <see cref="IntegerExceedsInt64" /> is set, the property holds the
        /// unchecked bit pattern of an unsigned value above <see cref="long.MaxValue" />.
        /// </summary>
        /// <value>The value of a <see cref="BencodeValueKind.Integer" /> row; meaningful only for that kind.</value>
        public long Integer =>
            ((long)_second << 32) | (uint)_first;

        /// <summary>
        /// Gets a value indicating whether the integer exceeds <see cref="long.MaxValue" /> and is therefore
        /// representable only as <see cref="ulong" />.
        /// </summary>
        /// <value><see langword="true" /> when <see cref="Integer" /> holds an unsigned bit pattern.</value>
        public bool IntegerExceedsInt64 =>
            _integerExceedsInt64;

        /// <summary>
        /// Gets the number of rows occupied by this value's subtree, including this row.
        /// </summary>
        /// <value>The subtree row count, which is always at least one.</value>
        public int NumberOfRows =>
            IsContainer ? _first : 1;

        /// <summary>
        /// Gets the number of direct children this value contains.
        /// </summary>
        /// <value>
        /// The element count for a <see cref="BencodeValueKind.Array" /> row, the key/value pair count for a
        /// <see cref="BencodeValueKind.Object" /> row; otherwise zero.
        /// </value>
        public int ChildCount =>
            IsContainer ? _second : 0;

        /// <summary>
        /// Gets the absolute byte offset of the value's complete encoded form within the owning document's buffer,
        /// including the framing tokens (the <c>i…e</c>, length prefix, or container delimiters).
        /// </summary>
        /// <value>The raw start offset.</value>
        public int RawLocation =>
            _rawLocation;

        /// <summary>
        /// Gets the byte length of the value's complete encoded form.
        /// </summary>
        /// <value>The raw byte length.</value>
        public int RawLength =>
            _rawLength;

        /// <summary>
        /// Gets a value indicating whether the row describes an array or an object.
        /// </summary>
        /// <value><see langword="true" /> for a container row; otherwise <see langword="false" />.</value>
        private bool IsContainer =>
            _kind is (byte)BencodeValueKind.Array or (byte)BencodeValueKind.Object;

        /// <summary>
        /// Creates a row describing an integer value.
        /// </summary>
        /// <param name="value">The decoded integer value.</param>
        /// <param name="rawLocation">The absolute byte offset of the encoded <c>i…e</c> token.</param>
        /// <param name="rawLength">The byte length of the encoded token.</param>
        /// <returns>A scalar row whose subtree is a single row.</returns>
        public static Row Int(long value, int rawLocation, int rawLength) =>
            new(BencodeValueKind.Integer, first: (int)value, second: (int)(value >> 32), rawLocation, rawLength, integerExceedsInt64: false);

        /// <summary>
        /// Creates a row describing an unsigned integer value above <see cref="long.MaxValue" />.
        /// </summary>
        /// <param name="value">The decoded unsigned integer value.</param>
        /// <param name="rawLocation">The absolute byte offset of the encoded <c>i…e</c> token.</param>
        /// <param name="rawLength">The byte length of the encoded token.</param>
        /// <returns>A scalar row whose subtree is a single row.</returns>
        public static Row UInt(ulong value, int rawLocation, int rawLength) =>
            new(BencodeValueKind.Integer, first: (int)value, second: (int)(value >> 32), rawLocation, rawLength, integerExceedsInt64: true);

        /// <summary>
        /// Creates a row describing a byte string, used both for byte-string values and for dictionary keys.
        /// </summary>
        /// <param name="length">The byte length of the content, which ends where the encoded form ends.</param>
        /// <param name="rawLocation">The absolute byte offset of the encoded form, including the length prefix.</param>
        /// <param name="rawLength">The byte length of the encoded form.</param>
        /// <returns>A scalar row whose subtree is a single row.</returns>
        public static Row Bytes(int length, int rawLocation, int rawLength) =>
            new(BencodeValueKind.ByteString, first: length, second: 0, rawLocation, rawLength, integerExceedsInt64: false);

        /// <summary>
        /// Creates a row describing a container, either an array or an object.
        /// </summary>
        /// <param name="kind">
        /// The container kind, either <see cref="BencodeValueKind.Array" /> or <see cref="BencodeValueKind.Object" />.
        /// </param>
        /// <param name="childCount">The element count for an array, or the pair count for an object.</param>
        /// <param name="numberOfRows">
        /// The number of rows occupied by the container's subtree, including the container row.
        /// </param>
        /// <param name="rawLocation">The absolute byte offset of the container's opening delimiter.</param>
        /// <param name="rawLength">The byte length of the encoded container, including both delimiters.</param>
        /// <returns>A container row spanning the supplied number of subtree rows.</returns>
        public static Row Container(BencodeValueKind kind, int childCount, int numberOfRows, int rawLocation, int rawLength) =>
            new(kind, first: numberOfRows, second: childCount, rawLocation, rawLength, integerExceedsInt64: false);
    }
}
