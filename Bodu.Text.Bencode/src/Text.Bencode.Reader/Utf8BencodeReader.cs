// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Bodu.Text.Bencode.Reader;

/// <summary>
/// Provides a high-performance, forward-only, allocation-light reader for Bencode (BEP 3) bytes. The reader is a
/// <see langword="ref struct" />, so it lives on the stack and cannot be boxed or captured; pass it by
/// <see langword="ref" /> to thread it through a converter.
/// </summary>
/// <remarks>
/// <para>
/// A call to <see cref="Read" /> advances to the next token and reports it through <see cref="TokenType" />. Integer
/// and byte-string values are decoded on demand through <see cref="GetInt64" />, <see cref="GetUInt64" />,
/// <see cref="ValueSpan" />, and <see cref="GetString" />. Integer tokens span the union of the signed and unsigned
/// 64-bit ranges [<see cref="long.MinValue" />, <see cref="ulong.MaxValue" /> ]; values above
/// <see cref="long.MaxValue" /> are readable only through <see cref="GetUInt64" />. The reader enforces the canonical
/// Bencode grammar - integers without leading zeros or negative zero, byte-string lengths without leading zeros,
/// dictionary keys that are byte strings in strictly ascending bytewise order, balanced containers, and exactly one
/// root value with no trailing bytes - raising <see cref="BencodeFormatException" /> on any departure from that
/// canonical form. Empty input holds no root value, so the first <see cref="Read" /> over it throws.
/// </para>
/// <para>
/// Real-world documents produced by older encoders occasionally carry unsorted or duplicate dictionary keys. The opt-in
/// <see cref="BencodeReaderOptions.AllowUnsortedKeys" /> and <see cref="BencodeReaderOptions.AllowDuplicateKeys" />
/// options relax those two rules independently; every other grammar rule remains enforced.
/// </para>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // Read "d3:cowi42ee" -> dictionary { "cow": 42 }.
/// ReadOnlySpan<byte> bytes = "d3:cowi42ee"u8;
/// var reader = new Utf8BencodeReader(bytes);
///
/// while (reader.Read())
/// {
///     switch (reader.TokenType)
///     {
///         case BencodeTokenType.PropertyName:
///             Console.Write($"{reader.GetString()} = ");
///             break;
///         case BencodeTokenType.Integer:
///             Console.WriteLine(reader.GetInt64());
///             break;
///     }
/// }
///]]>
/// </code>
/// </example>
/// </remarks>
public ref struct Utf8BencodeReader
{
    /// <summary>The seen-key count at which a dictionary switches from a linear duplicate scan to a hashed index.</summary>
    private const int UnsortedKeyIndexThreshold = 64;

    /// <summary>The most length digits whose value always fits an <see cref="int" />, so is accumulated as they are scanned.</summary>
    private const int ShortLengthDigits = 9;

    /// <summary>The most integer digits whose value always fits both 64-bit ranges, so is accumulated as they are scanned.</summary>
    private const int ShortIntegerDigits = 18;

    /// <summary>The source bytes being read.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The maximum permitted container nesting depth.</summary>
    private readonly int _maxDepth;

    /// <summary>Whether dictionary keys may appear out of ascending bytewise order.</summary>
    private readonly bool _allowUnsortedKeys;

    /// <summary>Whether a dictionary may contain more than one entry for the same key.</summary>
    private readonly bool _allowDuplicateKeys;

    /// <summary>The stack of open containers, innermost last.</summary>
    private readonly List<Frame> _frames;

    /// <summary>The read position of the next byte to consume.</summary>
    private int _position;

    /// <summary>The kind of the current token.</summary>
    private BencodeTokenType _tokenType;

    /// <summary>The decoded value of the current integer token, when it fits the signed 64-bit range.</summary>
    private long _intValue;

    /// <summary>The decoded value of the current integer token, when it is non-negative. Valid alongside <see cref="_intValue" /> so both accessors can serve the same token.</summary>
    private ulong _uintValue;

    /// <summary>Whether the current integer token exceeds <see cref="long.MaxValue" /> and is therefore representable only through <see cref="GetUInt64" />.</summary>
    private bool _intExceedsInt64;

    /// <summary>The start offset of the current token within the source bytes.</summary>
    private int _tokenStart;

    /// <summary>The start offset of the current token's value: a byte string's content or an integer's text.</summary>
    private int _valueStart;

    /// <summary>The length of the current token's value; zero for a container token or when no token is current.</summary>
    private int _valueLength;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8BencodeReader" /> struct over the supplied bytes.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="maxDepth">The maximum permitted container nesting depth.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="maxDepth" /> is not positive.
    /// </exception>
    /// <remarks>
    /// The value is clamped to the hard ceiling of 64 so that an unbounded configured value cannot drive the reader
    /// into a <see cref="StackOverflowException" /> on a deeply nested document.
    /// </remarks>
    public Utf8BencodeReader(ReadOnlySpan<byte> data, int maxDepth = BencodeLimits.AbsoluteMaxDepth)
    {
        ThrowHelper.ThrowIfLessThanOrEqual(maxDepth, 0);

        _data = data;
        _maxDepth = Math.Min(maxDepth, BencodeLimits.AbsoluteMaxDepth);
        _frames = [];
        _position = 0;
        _tokenType = BencodeTokenType.None;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8BencodeReader" /> struct over the supplied bytes using the
    /// supplied options.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="options">The reader options controlling the maximum nesting depth and key leniency.</param>
    /// <remarks>
    /// A <see cref="BencodeReaderOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64; a document nested deeper than the effective limit throws
    /// <see cref="BencodeFormatException" />.
    /// </remarks>
    public Utf8BencodeReader(ReadOnlySpan<byte> data, BencodeReaderOptions options)
        : this(data, options.MaxDepth <= 0 ? BencodeLimits.AbsoluteMaxDepth : options.MaxDepth)
    {
        _allowUnsortedKeys = options.AllowUnsortedKeys;
        _allowDuplicateKeys = options.AllowDuplicateKeys;
    }

    /// <summary>
    /// Gets the number of bytes consumed so far.
    /// </summary>
    /// <value>The read position.</value>
    public readonly int BytesConsumed => _position;

    /// <summary>
    /// Gets the current container nesting depth.
    /// </summary>
    /// <value>The depth, where zero is the document root.</value>
    public readonly int CurrentDepth => _frames.Count;

    /// <summary>
    /// Gets the byte offset within the source where the current token begins. For a byte string or property name the
    /// offset addresses the length prefix, not the content.
    /// </summary>
    /// <value>The current token's start offset, or zero before the first token has been read.</value>
    public readonly int TokenStartIndex => _tokenStart;

    /// <summary>
    /// Gets the kind of the current token.
    /// </summary>
    /// <value>The current token kind.</value>
    public readonly BencodeTokenType TokenType => _tokenType;

    /// <summary>
    /// Gets the raw bytes of the current token's value.
    /// </summary>
    /// <value>
    /// For a byte string or property name, its content without the length prefix; for an integer, its text without the
    /// <c>i</c> and <c>e</c> delimiters, such as <c>42</c> or <c>-7</c>; for a list or dictionary start or end token,
    /// and before the first token or after the last, an empty span.
    /// </value>
    public readonly ReadOnlySpan<byte> ValueSpan => _data.Slice(_valueStart, _valueLength);

    /// <summary>
    /// Copies the current byte-string or property-name token's raw content into the supplied destination.
    /// </summary>
    /// <param name="destination">The buffer that receives the raw content bytes.</param>
    /// <returns>The number of bytes written to <paramref name="destination" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="destination" /> is shorter than the token's content.
    /// </exception>
    public readonly int CopyString(Span<byte> destination)
    {
        if (_tokenType is not (BencodeTokenType.ByteString or BencodeTokenType.PropertyName))
            throw new InvalidOperationException();
        ThrowHelper.ThrowIfSpanLengthIsInsufficient(destination, _valueLength);

        ValueSpan.CopyTo(destination);
        return _valueLength;
    }

    /// <summary>
    /// Decodes the current byte-string or property-name token's content as UTF-8 text into the supplied destination.
    /// </summary>
    /// <param name="destination">The buffer that receives the decoded characters.</param>
    /// <returns>The number of characters written to <paramref name="destination" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="destination" /> is shorter than the decoded character count.
    /// </exception>
    /// <remarks>
    /// Decoding matches <see cref="GetString" />: byte sequences that are not valid UTF-8 are replaced with U+FFFD
    /// rather than rejected. Use <see cref="CopyString(Span{byte})" /> to recover binary content losslessly.
    /// </remarks>
    public readonly int CopyString(Span<char> destination)
    {
        if (_tokenType is not (BencodeTokenType.ByteString or BencodeTokenType.PropertyName))
            throw new InvalidOperationException();

        int charCount = Encoding.UTF8.GetCharCount(ValueSpan);
        ThrowHelper.ThrowIfSpanLengthIsInsufficient(destination, charCount);

        return Encoding.UTF8.GetChars(ValueSpan, destination);
    }

    /// <summary>
    /// Copies the current byte-string or property-name token's content to a new array.
    /// </summary>
    /// <returns>The byte-string content.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    public readonly byte[] GetBytes() =>
        _tokenType is BencodeTokenType.ByteString or BencodeTokenType.PropertyName
            ? ValueSpan.ToArray()
            : throw new InvalidOperationException();

    /// <summary>
    /// Reads the current integer token as a 32-bit signed integer.
    /// </summary>
    /// <returns>The integer value.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the current token is not an integer.</exception>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the integer token's value is outside the <see cref="int" /> range.
    /// </exception>
    public readonly int GetInt32()
    {
        if (!TryGetInt32(out int value))
            throw Error(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeIntegerOutOfTypeRange, nameof(Int32)), _tokenStart);

        return value;
    }

    /// <summary>
    /// Reads the current integer token as a 64-bit signed integer.
    /// </summary>
    /// <returns>The integer value.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the current token is not an integer.</exception>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the integer token's value exceeds <see cref="long.MaxValue" />; use <see cref="GetUInt64" /> to read
    /// values in the upper unsigned 64-bit range.
    /// </exception>
    public readonly long GetInt64()
    {
        if (_tokenType != BencodeTokenType.Integer)
            throw new InvalidOperationException();
        if (_intExceedsInt64)
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeIntegerOutOfRange, _tokenStart);

        return _intValue;
    }

    /// <summary>
    /// Decodes the current byte-string or property-name token as UTF-8 text.
    /// </summary>
    /// <returns>The decoded string.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    public readonly string GetString() =>
        _tokenType is BencodeTokenType.ByteString or BencodeTokenType.PropertyName
            ? Encoding.UTF8.GetString(ValueSpan)
            : throw new InvalidOperationException();

    /// <summary>
    /// Reads the current integer token as a 64-bit unsigned integer, accepting any value in [0,
    /// <see cref="ulong.MaxValue" /> ].
    /// </summary>
    /// <returns>The unsigned integer value.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the current token is not an integer.</exception>
    /// <exception cref="BencodeFormatException">Thrown when the integer token's value is negative.</exception>
    /// <remarks>
    /// Bencode integers are arbitrary-precision per BEP 3, so a document may carry a value between
    /// <see cref="long.MaxValue" /> and <see cref="ulong.MaxValue" /> that <see cref="GetInt64" /> cannot represent;
    /// this accessor reads such values without loss.
    /// </remarks>
    public readonly ulong GetUInt64()
    {
        if (_tokenType != BencodeTokenType.Integer)
            throw new InvalidOperationException();
        if (!_intExceedsInt64 && _intValue < 0)
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeIntegerNegativeUnsigned, _tokenStart);

        return _uintValue;
    }

    /// <summary>
    /// Advances the reader to the next token.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a token was read; <see langword="false" /> at the end of the document.
    /// </returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not valid Bencode, including when the input is empty and so holds no root value.
    /// </exception>
    public bool Read()
    {
        // Once the root value has completed, the document is closed: no trailing bytes are permitted.
        if (_frames.Count == 0 && _tokenType != BencodeTokenType.None)
        {
            if (_position < _data.Length)
                throw Error(BencodeResourceStrings.Format_Invalid_BencodeTrailingData, _position);

            _tokenType = BencodeTokenType.None;
            _valueLength = 0;
            return false;
        }

        if (_position >= _data.Length)
        {
            // An open container, or input that ends before any value starts, leaves the document incomplete.
            if (_frames.Count > 0 || _data.IsEmpty)
                throw Error(BencodeResourceStrings.Format_Invalid_BencodeUnexpectedEndOfData, _position);

            _tokenType = BencodeTokenType.None;
            _valueLength = 0;
            return false;
        }

        bool hasTop = _frames.Count > 0;
        bool inDictKey = false;
        _tokenStart = _position;
        _valueStart = _position;
        _valueLength = 0;
        byte b = _data[_position];

        if (b == (byte)'e')
        {
            if (!hasTop)
                throw UnexpectedByte(b, _position);

            Frame top = _frames[^1];
            if (top.IsDict && !top.ExpectKey)
                throw Error(BencodeResourceStrings.Format_Invalid_BencodeUnterminatedDictionary, _position);

            _position++;
            _frames.RemoveAt(_frames.Count - 1);
            _tokenType = top.IsDict ? BencodeTokenType.EndDictionary : BencodeTokenType.EndList;
            AfterValue();
            return true;
        }

        if (hasTop)
        {
            ref readonly Frame top = ref CollectionsMarshal.AsSpan(_frames)[^1];
            inDictKey = top.IsDict && top.ExpectKey;
        }

        switch (b)
        {
            case (byte)'i':
                if (inDictKey)
                    throw Error(BencodeResourceStrings.Format_Invalid_BencodeNonStringDictionaryKey, _position);
                ReadInteger();
                AfterValue();
                return true;

            case (byte)'l':
                if (inDictKey)
                    throw Error(BencodeResourceStrings.Format_Invalid_BencodeNonStringDictionaryKey, _position);
                EnterContainer(isDict: false);
                _tokenType = BencodeTokenType.StartList;
                return true;

            case (byte)'d':
                if (inDictKey)
                    throw Error(BencodeResourceStrings.Format_Invalid_BencodeNonStringDictionaryKey, _position);
                EnterContainer(isDict: true);
                _tokenType = BencodeTokenType.StartDictionary;
                return true;

            case >= (byte)'0' and <= (byte)'9':
                ReadByteString();
                if (inDictKey)
                {
                    // ReadByteString never touches the frame list, so the by-ref frame stays valid across it.
                    ref Frame top = ref CollectionsMarshal.AsSpan(_frames)[^1];
                    ValidateDictionaryKey(ref top);

                    top.PreviousKeyStart = _valueStart;
                    top.PreviousKeyLength = _valueLength;
                    top.ExpectKey = false;
                    _tokenType = BencodeTokenType.PropertyName;
                }
                else
                {
                    _tokenType = BencodeTokenType.ByteString;
                    AfterValue();
                }

                return true;

            default:
                throw UnexpectedByte(b, _position);
        }
    }

    /// <summary>
    /// Skips the current value, including the entire subtree when the reader is on a container start. On a property
    /// name the reader first advances to the property's value and then skips it.
    /// </summary>
    /// <exception cref="BencodeFormatException">Thrown when the skipped bytes are not valid Bencode.</exception>
    public void Skip()
    {
        if (_tokenType == BencodeTokenType.PropertyName)
            _ = Read();

        if (_tokenType is not (BencodeTokenType.StartList or BencodeTokenType.StartDictionary))
            return;

        int depth = _frames.Count;
        while (_frames.Count >= depth && Read())
        {
            // Read until the matching container end returns control to the original depth.
        }
    }

    /// <summary>
    /// Attempts to read the current integer token as a 32-bit signed integer.
    /// </summary>
    /// <param name="value">When this method returns <see langword="true" />, the integer value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when the current integer token fits the <see cref="int" /> range; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown when the current token is not an integer.</exception>
    public readonly bool TryGetInt32(out int value)
    {
        if (_tokenType != BencodeTokenType.Integer)
            throw new InvalidOperationException();

        if (_intExceedsInt64 || _intValue < int.MinValue || _intValue > int.MaxValue)
        {
            value = 0;
            return false;
        }

        value = (int)_intValue;
        return true;
    }

    /// <summary>
    /// Attempts to read the current integer token as a 64-bit signed integer.
    /// </summary>
    /// <param name="value">When this method returns <see langword="true" />, the integer value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when the current integer token fits the signed 64-bit range; <see langword="false" />
    /// when it exceeds <see cref="long.MaxValue" /> and is therefore readable only through <see cref="GetUInt64" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown when the current token is not an integer.</exception>
    public readonly bool TryGetInt64(out long value)
    {
        if (_tokenType != BencodeTokenType.Integer)
            throw new InvalidOperationException();

        if (_intExceedsInt64)
        {
            value = 0;
            return false;
        }

        value = _intValue;
        return true;
    }

    /// <summary>
    /// Attempts to read the current integer token as a 64-bit unsigned integer.
    /// </summary>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the unsigned integer value; otherwise zero.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the current integer token is non-negative; <see langword="false" /> when it is
    /// negative and therefore not representable as <see cref="ulong" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown when the current token is not an integer.</exception>
    public readonly bool TryGetUInt64(out ulong value)
    {
        if (_tokenType != BencodeTokenType.Integer)
            throw new InvalidOperationException();

        if (!_intExceedsInt64 && _intValue < 0)
        {
            value = 0;
            return false;
        }

        value = _uintValue;
        return true;
    }

    /// <summary>
    /// Attempts to skip the current value.
    /// </summary>
    /// <returns><see langword="true" /> always, because the reader operates over a complete buffer.</returns>
    /// <exception cref="BencodeFormatException">Thrown when the skipped bytes are not valid Bencode.</exception>
    /// <remarks>
    /// This reader has no streaming mode in which a value could end partway through a buffer, so the method is
    /// equivalent to <see cref="Skip" /> and exists for source compatibility with callers written against a try-pattern
    /// surface.
    /// </remarks>
    public bool TrySkip()
    {
        Skip();
        return true;
    }

    /// <summary>
    /// Compares the current byte-string or property-name token's content to the supplied UTF-8 bytes without
    /// allocating.
    /// </summary>
    /// <param name="utf8Text">The UTF-8 bytes to compare against.</param>
    /// <returns>
    /// <see langword="true" /> when the token's raw content equals <paramref name="utf8Text" /> byte for byte;
    /// otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    public readonly bool ValueTextEquals(ReadOnlySpan<byte> utf8Text) =>
        _tokenType is BencodeTokenType.ByteString or BencodeTokenType.PropertyName
            ? ValueSpan.SequenceEqual(utf8Text)
            : throw new InvalidOperationException();

    /// <summary>
    /// Compares the current byte-string or property-name token's content to the UTF-8 encoding of the supplied
    /// characters.
    /// </summary>
    /// <param name="text">The characters to compare against.</param>
    /// <returns>
    /// <see langword="true" /> when the token's raw content equals the UTF-8 encoding of <paramref name="text" />;
    /// otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    public readonly bool ValueTextEquals(ReadOnlySpan<char> text)
    {
        if (_tokenType is not (BencodeTokenType.ByteString or BencodeTokenType.PropertyName))
            throw new InvalidOperationException();

        int byteCount = Encoding.UTF8.GetByteCount(text);
        if (byteCount != _valueLength)
            return false;

        byte[] rented = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            _ = Encoding.UTF8.GetBytes(text, rented);
            return ValueSpan.SequenceEqual(rented.AsSpan(0, byteCount));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Compares the current byte-string or property-name token's content to the UTF-8 encoding of the supplied string.
    /// </summary>
    /// <param name="text">The string to compare against, which may be <see langword="null" />.</param>
    /// <returns>
    /// <see langword="true" /> when the token's raw content equals the UTF-8 encoding of <paramref name="text" />;
    /// otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a byte string or property name.
    /// </exception>
    /// <remarks>
    /// A <see langword="null" /> argument behaves as the empty string and therefore matches an empty byte string.
    /// </remarks>
    public readonly bool ValueTextEquals(string? text) =>
        ValueTextEquals(text.AsSpan());

    /// <summary>
    /// Gets the raw input bytes between the supplied absolute offsets, used by the serializer's document bridges to
    /// capture a value subtree's complete encoded form.
    /// </summary>
    /// <param name="start">The inclusive start offset.</param>
    /// <param name="end">The exclusive end offset.</param>
    /// <returns>The raw input slice.</returns>
    internal readonly ReadOnlySpan<byte> Slice(int start, int end) =>
        _data[start..end];

    /// <summary>
    /// Creates a parse exception with a byte offset.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The exception to throw.</returns>
    private static BencodeFormatException Error(string message, int offset) =>
        new(message, offset);

    /// <summary>
    /// Creates the exception thrown when a byte cannot begin a token at its position, naming the byte and its offset.
    /// </summary>
    /// <param name="value">The unexpected byte.</param>
    /// <param name="offset">The byte offset of <paramref name="value" />.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// A printable ASCII byte is shown as its character and any other byte as <c>0xHH</c>, so that the message stays
    /// readable whatever the input holds.
    /// </remarks>
    private static BencodeFormatException UnexpectedByte(byte value, int offset)
    {
        string shown = value is >= 0x20 and <= 0x7E
            ? ((char)value).ToString()
            : "0x" + value.ToString("X2", CultureInfo.InvariantCulture);

        return Error(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeUnexpectedToken, shown, offset), offset);
    }

    /// <summary>
    /// Updates the enclosing dictionary's key/value expectation after a complete value has been read.
    /// </summary>
    private readonly void AfterValue()
    {
        if (_frames.Count == 0)
            return;

        ref Frame frame = ref CollectionsMarshal.AsSpan(_frames)[^1];
        if (frame.IsDict)
            frame.ExpectKey = true;
    }

    /// <summary>
    /// Records entry into a container and enforces the maximum nesting depth.
    /// </summary>
    /// <param name="isDict">Whether the container is a dictionary.</param>
    private void EnterContainer(bool isDict)
    {
        if (_frames.Count + 1 > _maxDepth)
            throw Error(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeNestingTooDeep, _maxDepth), _position);

        _position++;
        _frames.Add(new Frame(isDict));
    }

    /// <summary>
    /// Reads and validates a byte-string token beginning at the cursor, recording its content span.
    /// </summary>
    /// <remarks>
    /// A length of at most <see cref="ShortLengthDigits" /> digits is accumulated as its digits are scanned, since it
    /// cannot exceed <see cref="int.MaxValue" />; a longer one is parsed afterward, which rejects a value that does.
    /// The checks run in the same order either way, and the cursor stands where each one leaves it.
    /// </remarks>
    private void ReadByteString()
    {
        ReadOnlySpan<byte> data = _data;
        int start = _position;
        int position = start;
        int length = 0;
        while (position < data.Length)
        {
            uint digit = (uint)(data[position] - '0');
            if (digit > 9)
                break;

            length = unchecked((length * 10) + (int)digit);
            position++;
        }

        _position = position;
        int lengthDigits = position - start;
        if (lengthDigits == 0 || (data[start] == (byte)'0' && lengthDigits > 1))
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeStringLengthLeadingZeros, start);

        if (position >= data.Length || data[position] != (byte)':')
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeStringMissingSeparator, start);

        if (lengthDigits > ShortLengthDigits && !Utf8Parser.TryParse(data[start..position], out length, out _))
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeStringLengthTooLarge, start);

        position++;
        _position = position;
        if (length > data.Length - position)
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeStringLengthExceedsInput, start);

        _valueStart = position;
        _valueLength = length;
        _position = position + length;
    }

    /// <summary>
    /// Reads and validates an integer token beginning at the cursor.
    /// </summary>
    /// <remarks>
    /// The magnitude of an integer of at most <see cref="ShortIntegerDigits" /> digits is accumulated as its digits are
    /// scanned, since it fits both 64-bit ranges whatever its sign; a longer one is parsed afterward, which rejects a
    /// value outside the range its sign allows. The checks run in the same order either way, and the cursor stands
    /// where each one leaves it.
    /// </remarks>
    private void ReadInteger()
    {
        ReadOnlySpan<byte> data = _data;
        int start = _position;
        int position = start + 1;

        int signStart = position;
        if (position < data.Length && data[position] == (byte)'-')
            position++;

        int digitsStart = position;
        ulong magnitude = 0;
        while (position < data.Length)
        {
            uint digit = (uint)(data[position] - '0');
            if (digit > 9)
                break;

            magnitude = unchecked((magnitude * 10) + digit);
            position++;
        }

        _position = position;
        if (position >= data.Length || data[position] != (byte)'e')
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeUnterminatedInteger, start);

        int digitCount = position - digitsStart;
        bool negative = digitsStart != signStart;
        if (digitCount == 0)
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeInvalidInteger, start);
        if (data[digitsStart] == (byte)'0' && digitCount > 1)
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeLeadingZerosInteger, start);
        if (data[digitsStart] == (byte)'0' && negative)
            throw Error(BencodeResourceStrings.Format_Invalid_BencodeNegativeZeroInteger, start);

        if (digitCount <= ShortIntegerDigits)
        {
            _uintValue = negative ? 0 : magnitude;
            _intExceedsInt64 = false;
            _intValue = negative ? -(long)magnitude : (long)magnitude;
        }
        else
        {
            ParseLongInteger(data[signStart..position], negative, start);
        }

        _valueStart = signStart;
        _valueLength = position - signStart;
        _position = position + 1;
        _tokenType = BencodeTokenType.Integer;
    }

    /// <summary>
    /// Parses the text of an integer token too long for its value to be accumulated as its digits are scanned,
    /// recording its value.
    /// </summary>
    /// <param name="number">The integer's text, its sign included.</param>
    /// <param name="negative">Whether the integer is negative.</param>
    /// <param name="start">The byte offset of the token's <c>i</c>, where an out-of-range value is reported.</param>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the value lies outside the signed 64-bit range for a negative integer, or the unsigned 64-bit range
    /// for any other.
    /// </exception>
    private void ParseLongInteger(ReadOnlySpan<byte> number, bool negative, int start)
    {
        if (negative)
        {
            // A negative literal must fit the signed 64-bit range; there is no wider negative representation.
            if (!Utf8Parser.TryParse(number, out long value, out int consumed) || consumed != number.Length)
                throw Error(BencodeResourceStrings.Format_Invalid_BencodeIntegerLiteralOutOfRange, start);

            _intValue = value;
            _uintValue = 0;
            _intExceedsInt64 = false;
        }
        else
        {
            // Bencode integers are arbitrary-precision per BEP 3; the reader accepts the full unsigned 64-bit range
            // and defers the signed-range check to GetInt64 so GetUInt64 can serve the wider values.
            if (!Utf8Parser.TryParse(number, out ulong value, out int consumed) || consumed != number.Length)
                throw Error(BencodeResourceStrings.Format_Invalid_BencodeIntegerLiteralOutOfRange, start);

            _uintValue = value;
            _intExceedsInt64 = value > long.MaxValue;
            _intValue = _intExceedsInt64 ? 0 : (long)value;
        }
    }

    /// <summary>
    /// Validates the dictionary key just read against the ordering and uniqueness rules selected at construction.
    /// </summary>
    /// <param name="top">
    /// The enclosing dictionary's frame, by reference so seen-key tracking persists on the frame.
    /// </param>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the key repeats an earlier key and duplicates are not permitted, or precedes the previous key in
    /// bytewise order and unsorted keys are not permitted.
    /// </exception>
    private readonly void ValidateDictionaryKey(ref Frame top)
    {
        ReadOnlySpan<byte> key = _data.Slice(_valueStart, _valueLength);

        if (!_allowUnsortedKeys)
        {
            // Canonical order makes equal keys adjacent, so a single comparison against the previous key detects
            // both unordered and duplicate keys.
            if (top.PreviousKeyStart >= 0)
            {
                int comparison = key.SequenceCompareTo(_data.Slice(top.PreviousKeyStart, top.PreviousKeyLength));
                if (comparison == 0 && !_allowDuplicateKeys)
                    throw Error(BencodeResourceStrings.Format_Invalid_BencodeDuplicateDictionaryKeys, _valueStart);
                if (comparison < 0)
                    throw Error(BencodeResourceStrings.Format_Invalid_BencodeUnorderedDictionaryKeys, _valueStart);
            }

            return;
        }

        if (!_allowDuplicateKeys)
        {
            // Without an ordering guarantee duplicates can appear anywhere, so the frame remembers every key seen.
            // A small dictionary scans its seen-key list directly (allocation-free); once it grows past the threshold
            // the keys are grouped by a content hash so each subsequent duplicate check compares only same-hash keys,
            // keeping a large dictionary O(1) average per key instead of the O(n²) full scan.
            top.SeenKeys ??= [];

            if (top.SeenKeys.Count >= UnsortedKeyIndexThreshold)
            {
                if (top.SeenByHash is null)
                {
                    top.SeenByHash = [];
                    foreach ((int start, int length) in top.SeenKeys)
                        AddToHashBucket(top.SeenByHash, HashKey(_data.Slice(start, length)), start, length);
                }

                int hash = HashKey(key);
                if (top.SeenByHash.TryGetValue(hash, out List<(int Start, int Length)>? bucket))
                {
                    foreach ((int start, int length) in bucket)
                    {
                        if (length == _valueLength && key.SequenceEqual(_data.Slice(start, length)))
                            throw Error(BencodeResourceStrings.Format_Invalid_BencodeDuplicateDictionaryKeys, _valueStart);
                    }
                }

                AddToHashBucket(top.SeenByHash, hash, _valueStart, _valueLength);
            }
            else
            {
                foreach ((int start, int length) in top.SeenKeys)
                {
                    if (length == _valueLength && key.SequenceEqual(_data.Slice(start, length)))
                        throw Error(BencodeResourceStrings.Format_Invalid_BencodeDuplicateDictionaryKeys, _valueStart);
                }
            }

            top.SeenKeys.Add((_valueStart, _valueLength));
        }
    }

    /// <summary>
    /// Computes a stable content hash of a key's bytes (FNV-1a), used to bucket seen keys for O(1) duplicate lookup.
    /// </summary>
    /// <param name="key">The key bytes.</param>
    /// <returns>The 32-bit content hash.</returns>
    private static int HashKey(ReadOnlySpan<byte> key)
    {
        uint hash = 2166136261u;
        foreach (byte b in key)
            hash = (hash ^ b) * 16777619u;

        return (int)hash;
    }

    /// <summary>
    /// Appends a key's source coordinates to the bucket for its content hash.
    /// </summary>
    /// <param name="byHash">The hash-bucket map.</param>
    /// <param name="hash">The key's content hash.</param>
    /// <param name="start">The key's start offset.</param>
    /// <param name="length">The key's length.</param>
    private static void AddToHashBucket(Dictionary<int, List<(int Start, int Length)>> byHash, int hash, int start, int length)
    {
        if (!byHash.TryGetValue(hash, out List<(int Start, int Length)>? bucket))
        {
            bucket = [];
            byHash[hash] = bucket;
        }

        bucket.Add((start, length));
    }

    /// <summary>
    /// Tracks the state of an open container during a read. A mutable struct held in the shared frame list - one small
    /// copy per nesting level rather than a heap allocation per container entered - and mutated in place through
    /// <see cref="CollectionsMarshal.AsSpan{T}(List{T})" /> references.
    /// </summary>
    private struct Frame
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Frame" /> struct.
        /// </summary>
        /// <param name="isDict">Whether the container is a dictionary.</param>
        internal Frame(bool isDict)
        {
            IsDict = isDict;
            ExpectKey = isDict;
            PreviousKeyStart = -1;
        }

        /// <summary>
        /// Gets or sets a value indicating whether the next token in a dictionary is a key.
        /// </summary>
        /// <value><see langword="true" /> when a key is expected.</value>
        internal bool ExpectKey { get; set; }

        /// <summary>
        /// Gets a value indicating whether the container is a dictionary.
        /// </summary>
        /// <value><see langword="true" /> for a dictionary; otherwise <see langword="false" />.</value>
        internal bool IsDict { get; }

        /// <summary>
        /// Gets or sets the length of the most recently read dictionary key.
        /// </summary>
        /// <value>The previous key's length.</value>
        internal int PreviousKeyLength { get; set; }

        /// <summary>
        /// Gets or sets the start offset of the most recently read dictionary key, or <c> -1</c> when none has been
        /// read.
        /// </summary>
        /// <value>The previous key's start offset.</value>
        internal int PreviousKeyStart { get; set; }

        /// <summary>
        /// Gets or sets the source offsets and lengths of every key read in this dictionary, populated only when
        /// unsorted keys are permitted but duplicates are not, because order no longer makes duplicates adjacent.
        /// </summary>
        /// <returns>The keys seen so far, or <see langword="null" /> when tracking is not required.</returns>
        internal List<(int Start, int Length)>? SeenKeys { get; set; }

        /// <summary>
        /// Gets or sets the seen keys grouped by a content hash, built lazily once the dictionary grows past the
        /// linear-scan threshold so a large dictionary's duplicate check stays O(1) average instead of O(n) per key.
        /// </summary>
        /// <value>
        /// The hash-bucketed seen keys, or <see langword="null" /> while the linear scan is still in use.
        /// </value>
        internal Dictionary<int, List<(int Start, int Length)>>? SeenByHash { get; set; }
    }
}
