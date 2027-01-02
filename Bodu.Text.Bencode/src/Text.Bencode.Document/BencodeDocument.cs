// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeDocument.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using Bodu.Text.Bencode.Reader;

namespace Bodu.Text.Bencode.Document;

/// <summary>
/// Provides a read-only, high-performance document object model over Bencode (BEP 3) bytes. The source is parsed once
/// into a flat metadata index and exposed through lightweight <see cref="BencodeElement" /> struct views; no node tree
/// is materialized.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="BencodeDocument" /> owns a buffer rented from <see cref="ArrayPool{T}.Shared" /> that holds a copy of
/// the parsed bytes, together with a flat array of row records, rented as well, that describes the document structure.
/// Because elements read those buffers directly, every <see cref="BencodeElement" />, enumerator, and
/// <see cref="BencodeProperty" /> obtained from a document is valid only until the document is disposed.
/// </para>
/// <para>
/// Call <see cref="Dispose" /> when finished to return the rented buffers to the pool. After disposal, any operation on
/// an element belonging to the document throws <see cref="ObjectDisposedException" />.
/// </para>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // Dispose returns the pooled buffers; elements are valid only until then.
/// using BencodeDocument doc = BencodeDocument.Parse("d3:cowi42ee"u8);
///
/// BencodeElement root = doc.RootElement;
/// long age = root.GetProperty("cow").GetInt64();   // 42
///]]>
/// </code>
/// </example>
/// </remarks>
public sealed partial class BencodeDocument
    : IDisposable
{
    /// <summary>Whether <see cref="_data" /> and <see cref="_rows" /> were rented from <see cref="ArrayPool{T}.Shared" /> and must be returned on disposal. Documents produced by <see cref="BencodeElement.Clone" /> own plain arrays instead, so disposal is a no-op and their elements remain valid indefinitely.</summary>
    private readonly bool _pooled;

    /// <summary>The flat metadata index describing the parsed document in document order, which a rented array holds from its start, or <see langword="null" /> once the document has been disposed.</summary>
    private Row[]? _rows;

    /// <summary>The buffer holding a copy of the parsed bytes, or <see langword="null" /> once the document has been disposed.</summary>
    private byte[]? _data;

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeDocument" /> class from a parsed buffer and row index.
    /// </summary>
    /// <param name="data">The buffer holding the copied source bytes.</param>
    /// <param name="rows">The flat metadata index describing the document.</param>
    /// <param name="pooled">
    /// Whether <paramref name="data" /> and <paramref name="rows" /> were rented from
    /// <see cref="ArrayPool{T}.Shared" />.
    /// </param>
    private BencodeDocument(byte[] data, Row[] rows, bool pooled)
    {
        _data = data;
        _rows = rows;
        _pooled = pooled;
    }

    /// <summary>
    /// Gets the root element of the document.
    /// </summary>
    /// <value>A <see cref="BencodeElement" /> positioned on the document's single root value.</value>
    public BencodeElement RootElement =>
        new(this, 0);

    /// <summary>
    /// Parses the supplied Bencode bytes into a <see cref="BencodeDocument" />.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <returns>A document over a private copy of <paramref name="data" />.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not a single, canonical Bencode value.
    /// </exception>
    public static BencodeDocument Parse(ReadOnlySpan<byte> data) =>
        Parse(data, default(BencodeReaderOptions));

    /// <summary>
    /// Parses the supplied Bencode bytes into a <see cref="BencodeDocument" />.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <returns>A document over a private copy of <paramref name="data" />.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="data" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not a single, canonical Bencode value.
    /// </exception>
    public static BencodeDocument Parse(byte[] data)
    {
        ThrowHelper.ThrowIfNull(data);

        return Parse(data.AsSpan(), default(BencodeReaderOptions));
    }

    /// <summary>
    /// Parses the supplied Bencode bytes into a <see cref="BencodeDocument" /> using the supplied options.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="options">The document options controlling the maximum nesting depth.</param>
    /// <returns>A document over a private copy of <paramref name="data" />.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not a single, canonical Bencode value, or nest deeper than the configured maximum.
    /// </exception>
    /// <remarks>
    /// A <see cref="BencodeDocumentOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64; a document nested deeper than the effective limit throws
    /// <see cref="BencodeFormatException" />.
    /// </remarks>
    public static BencodeDocument Parse(ReadOnlySpan<byte> data, BencodeDocumentOptions options) =>
        Parse(data, ToReaderOptions(options));

    /// <summary>
    /// Parses the supplied Bencode bytes into a <see cref="BencodeDocument" /> using the supplied options.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="options">The document options controlling the maximum nesting depth.</param>
    /// <returns>A document over a private copy of <paramref name="data" />.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="data" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not a single, canonical Bencode value, or nest deeper than the configured maximum.
    /// </exception>
    /// <remarks>
    /// A <see cref="BencodeDocumentOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64; a document nested deeper than the effective limit throws
    /// <see cref="BencodeFormatException" />.
    /// </remarks>
    public static BencodeDocument Parse(byte[] data, BencodeDocumentOptions options)
    {
        ThrowHelper.ThrowIfNull(data);

        return Parse(data.AsSpan(), ToReaderOptions(options));
    }

    /// <summary>
    /// Returns the rented buffers to <see cref="ArrayPool{T}.Shared" /> and invalidates the document.
    /// </summary>
    /// <remarks>
    /// Disposal is idempotent: calling it more than once has no further effect. After disposal, every element,
    /// enumerator, and property obtained from the document throws <see cref="ObjectDisposedException" />. For the
    /// non-pooled documents that back <see cref="BencodeElement.Clone" /> results, disposal is a no-op and the document
    /// remains usable.
    /// </remarks>
    public void Dispose()
    {
        if (!_pooled)
            return;

        // Each buffer is exchanged for null before it is returned, so that two disposals never return one twice.
        byte[]? data = Interlocked.Exchange(ref _data, null);
        Row[]? rows = Interlocked.Exchange(ref _rows, null);
        if (data is not null)
            ArrayPool<byte>.Shared.Return(data);

        if (rows is not null)
            ArrayPool<Row>.Shared.Return(rows);
    }

    /// <summary>
    /// Writes the document's root value to the supplied writer.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the writer's call sequence does not permit a value at the current position.
    /// </exception>
    /// <remarks>
    /// The encoded bytes are emitted verbatim through
    /// <see cref="Writer.Utf8BencodeWriter.WriteRawValue(ReadOnlySpan{byte}, bool)" />; because the document was
    /// validated when parsed, no re-validation occurs.
    /// </remarks>
    public void WriteTo(Writer.Utf8BencodeWriter writer) =>
        RootElement.WriteTo(writer);

    /// <summary>
    /// Parses the supplied Bencode bytes into a non-pooled <see cref="BencodeDocument" /> whose disposal is a no-op,
    /// backing the elements returned by <see cref="BencodeElement.Clone" /> and the serializer's element bridge.
    /// </summary>
    /// <param name="data">The Bencode source bytes, which must form a single complete value.</param>
    /// <param name="readerOptions">The reader options governing depth and dictionary-key leniency.</param>
    /// <returns>A document over a private, plainly allocated copy of <paramref name="data" />.</returns>
    internal static BencodeDocument ParseUnpooled(ReadOnlySpan<byte> data, BencodeReaderOptions readerOptions = default)
    {
        byte[] buffer = data.ToArray();
        return new BencodeDocument(buffer, ParseRows(buffer, readerOptions, pooled: false), pooled: false);
    }

    /// <summary>
    /// Gets the row index of the first child of the container at the supplied row index.
    /// </summary>
    /// <param name="index">The container's row index.</param>
    /// <returns>The row index immediately following the container row.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal int FirstChildRow(int index)
    {
        _ = Rows;
        return index + 1;
    }

    /// <summary>
    /// Resolves the row index of the element at the supplied position within the array at the supplied row index.
    /// </summary>
    /// <param name="index">The array's row index.</param>
    /// <param name="elementIndex">The zero-based position of the element to locate.</param>
    /// <returns>The row index of the requested element.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an array.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="elementIndex" /> is negative or not less than the array length.
    /// </exception>
    internal int GetArrayElementRow(int index, int elementIndex)
    {
        Row[] rows = Rows;
        ref readonly Row row = ref rows[index];
        if (row.Kind != BencodeValueKind.Array)
            throw KindMismatch(BencodeValueKind.Array, row.Kind);

        // Report the public element indexer's parameter name, which is the caller-facing contract for this guard.
        ThrowHelper.ThrowIfGreaterThanOrEqual((uint)elementIndex, (uint)row.ChildCount, nameof(index));

        int child = index + 1;
        for (int i = 0; i < elementIndex; i++)
            child += rows[child].NumberOfRows;

        return child;
    }

    /// <summary>
    /// Gets the number of elements in the array at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The element count.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an array.</exception>
    internal int GetArrayLength(int index)
    {
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.Array)
            throw KindMismatch(BencodeValueKind.Array, row.Kind);

        return row.ChildCount;
    }

    /// <summary>
    /// Copies the byte string at the supplied row index to a new array.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>A copy of the byte-string content.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a byte string.</exception>
    internal byte[] GetBytes(int index)
    {
        byte[] data = EnsureNotDisposed();
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.ByteString)
            throw KindMismatch(BencodeValueKind.ByteString, row.Kind);

        return data.AsSpan(row.Location, row.Length).ToArray();
    }

    /// <summary>
    /// Gets the integer value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The decoded integer value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an integer.</exception>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the integer's value exceeds <see cref="long.MaxValue" /> and is therefore readable only through
    /// <see cref="GetUnsignedInteger(int)" />.
    /// </exception>
    internal long GetInteger(int index)
    {
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.Integer)
            throw KindMismatch(BencodeValueKind.Integer, row.Kind);
        if (row.IntegerExceedsInt64)
            throw new BencodeFormatException(BencodeResourceStrings.Format_Invalid_BencodeIntegerOutOfRange, row.RawLocation);

        return row.Integer;
    }

    /// <summary>
    /// Decodes the dictionary key stored at the supplied row index as UTF-8 text.
    /// </summary>
    /// <param name="keyRow">The row index of a key (a byte-string row in key position).</param>
    /// <returns>The decoded key.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal string GetKey(int keyRow)
    {
        byte[] data = EnsureNotDisposed();
        ref readonly Row row = ref Rows[keyRow];
        return Encoding.UTF8.GetString(data, row.Location, row.Length);
    }

    /// <summary>
    /// Gets the raw bytes of the dictionary key stored at the supplied row index.
    /// </summary>
    /// <param name="keyRow">The row index of a key (a byte-string row in key position).</param>
    /// <returns>The key's bytes, valid only until the document is disposed.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal ReadOnlySpan<byte> GetKeySpan(int keyRow)
    {
        byte[] data = EnsureNotDisposed();
        ref readonly Row row = ref Rows[keyRow];
        return data.AsSpan(row.Location, row.Length);
    }

    /// <summary>
    /// Gets the kind of the value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The value kind.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal BencodeValueKind GetKind(int index)
    {
        return Rows[index].Kind;
    }

    /// <summary>
    /// Gets the number of key/value pairs in the object at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The pair count.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an object.</exception>
    internal int GetObjectPairCount(int index)
    {
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.Object)
            throw KindMismatch(BencodeValueKind.Object, row.Kind);

        return row.ChildCount;
    }

    /// <summary>
    /// Creates the property for the object pair whose key is at the supplied row, decoding the key as its name.
    /// </summary>
    /// <param name="keyRow">The row index of the pair's key.</param>
    /// <returns>
    /// The property pairing the decoded key with a view of its value, which is on the row after the key.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal BencodeProperty CreateProperty(int keyRow)
    {
        byte[] data = EnsureNotDisposed();
        ref readonly Row key = ref Rows[keyRow];
        string name = Encoding.UTF8.GetString(data, key.Location, key.Length);
        return new BencodeProperty(name, this, keyRow, new BencodeElement(this, keyRow + 1));
    }

    /// <summary>
    /// Gets the row index where the object pair after the one whose key is at the supplied row begins, without decoding
    /// either key.
    /// </summary>
    /// <param name="keyRow">The row index of the current pair's key.</param>
    /// <returns>The row index of the next pair's key, past the whole of the current pair's value subtree.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal int NextPairRow(int keyRow)
    {
        int valueRow = keyRow + 1;
        return valueRow + Rows[valueRow].NumberOfRows;
    }

    /// <summary>
    /// Gets the complete encoded form of the value at the supplied row index - for a byte string this includes the
    /// length prefix, for an integer the <c>i…e</c> framing, and for a container both delimiters and every child.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The raw encoded bytes, valid only until the document is disposed.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal ReadOnlySpan<byte> GetRawSpan(int index)
    {
        byte[] data = EnsureNotDisposed();
        ref readonly Row row = ref Rows[index];
        return data.AsSpan(row.RawLocation, row.RawLength);
    }

    /// <summary>
    /// Decodes the byte string at the supplied row index as UTF-8 text.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The decoded string.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a byte string.</exception>
    internal string GetString(int index)
    {
        byte[] data = EnsureNotDisposed();
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.ByteString)
            throw KindMismatch(BencodeValueKind.ByteString, row.Kind);

        return Encoding.UTF8.GetString(data, row.Location, row.Length);
    }

    /// <summary>
    /// Gets the integer value at the supplied row index as a 64-bit unsigned integer, accepting any value in [0,
    /// <see cref="ulong.MaxValue" /> ].
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The decoded unsigned integer value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an integer.</exception>
    /// <exception cref="BencodeFormatException">Thrown when the integer's value is negative.</exception>
    internal ulong GetUnsignedInteger(int index)
    {
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.Integer)
            throw KindMismatch(BencodeValueKind.Integer, row.Kind);
        if (!row.IntegerExceedsInt64 && row.Integer < 0)
            throw new BencodeFormatException(BencodeResourceStrings.Format_Invalid_BencodeIntegerNegativeUnsigned, row.RawLocation);

        return unchecked((ulong)row.Integer);
    }

    /// <summary>
    /// Gets the row index of the sibling that follows the value at the supplied row index.
    /// </summary>
    /// <param name="index">The value's row index.</param>
    /// <returns>The row index immediately following the value's subtree.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal int NextSiblingRow(int index) =>
        index + Rows[index].NumberOfRows;

    /// <summary>
    /// Attempts to get the integer value at the supplied row index as a 64-bit signed integer.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="value">When this method returns <see langword="true" />, the integer value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when the value fits the signed 64-bit range; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an integer.</exception>
    internal bool TryGetInteger(int index, out long value)
    {
        ref readonly Row row = ref Rows[index];
        if (row.Kind != BencodeValueKind.Integer)
            throw KindMismatch(BencodeValueKind.Integer, row.Kind);

        if (row.IntegerExceedsInt64)
        {
            value = 0;
            return false;
        }

        value = row.Integer;
        return true;
    }

    /// <summary>
    /// Attempts to locate the value of the property with the supplied name within the object at the supplied row index.
    /// </summary>
    /// <param name="objIndex">The object's row index.</param>
    /// <param name="name">The property name to find.</param>
    /// <param name="valueRow">When this method returns, the row index of the matching value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when a matching property was found; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an object.</exception>
    internal bool TryGetProperty(int objIndex, string name, out int valueRow)
    {
        // Compare against the raw key bytes so byte strings that are not valid UTF-8 still match correctly.
        int byteCount = Encoding.UTF8.GetByteCount(name);
        byte[] needle = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            Encoding.UTF8.GetBytes(name, needle);
            return TryGetProperty(objIndex, needle.AsSpan(0, byteCount), out valueRow);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(needle);
        }
    }

    /// <summary>
    /// Attempts to locate the value of the property whose key is the supplied bytes within the object at the supplied
    /// row index.
    /// </summary>
    /// <param name="objIndex">The object's row index.</param>
    /// <param name="name">The raw key bytes to find.</param>
    /// <param name="valueRow">When this method returns, the row index of the matching value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when a matching property was found; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an object.</exception>
    internal bool TryGetProperty(int objIndex, ReadOnlySpan<byte> name, out int valueRow)
    {
        byte[] data = EnsureNotDisposed();
        Row[] rows = Rows;
        ref readonly Row obj = ref rows[objIndex];
        if (obj.Kind != BencodeValueKind.Object)
            throw KindMismatch(BencodeValueKind.Object, obj.Kind);

        int cur = objIndex + 1;
        for (int i = 0; i < obj.ChildCount; i++)
        {
            ref readonly Row key = ref rows[cur];
            int valueRowCandidate = cur + 1;
            if (data.AsSpan(key.Location, key.Length).SequenceEqual(name))
            {
                valueRow = valueRowCandidate;
                return true;
            }

            cur = valueRowCandidate + rows[valueRowCandidate].NumberOfRows;
        }

        valueRow = 0;
        return false;
    }

    /// <summary>
    /// Gets the row index, ensuring the document has not been disposed.
    /// </summary>
    /// <value>The array that begins with the document's rows.</value>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <remarks>
    /// Every member reads the rows through this property, because a disposed document's array is rented by others.
    /// </remarks>
    private Row[] Rows =>
        _rows ?? throw new ObjectDisposedException(nameof(BencodeDocument));

    /// <summary>
    /// Creates the exception thrown when an accessor is invoked on an element of the wrong kind.
    /// </summary>
    /// <param name="required">The kind the accessor requires.</param>
    /// <param name="actual">The actual kind of the element.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException KindMismatch(BencodeValueKind required, BencodeValueKind actual) =>
        new(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_ElementKindMismatch, required, actual));

    /// <summary>
    /// Parses the supplied Bencode bytes into a <see cref="BencodeDocument" /> using the supplied reader options.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="readerOptions">The reader options governing depth and dictionary-key leniency.</param>
    /// <returns>A document over a private copy of <paramref name="data" />.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not a single Bencode value acceptable under <paramref name="readerOptions" />.
    /// </exception>
    private static BencodeDocument Parse(ReadOnlySpan<byte> data, BencodeReaderOptions readerOptions)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(data.Length);
        try
        {
            data.CopyTo(buffer);
            return new BencodeDocument(buffer, ParseRows(buffer.AsSpan(0, data.Length), readerOptions, pooled: true), pooled: true);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    /// <summary>
    /// Parses the supplied bytes into the flat row index describing the document.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="readerOptions">The reader options governing depth and dictionary-key leniency.</param>
    /// <param name="pooled">
    /// Whether the document keeps the index in a rented array, which its disposal returns, rather than in one of its
    /// own.
    /// </param>
    /// <returns>
    /// The completed row index, from the start of a rented array or in an array of exactly its length.
    /// </returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are not a single Bencode value acceptable under <paramref name="readerOptions" />.
    /// </exception>
    private static Row[] ParseRows(ReadOnlySpan<byte> data, BencodeReaderOptions readerOptions, bool pooled)
    {
        var reader = new Utf8BencodeReader(data, readerOptions);
        if (!reader.Read())
            throw new BencodeFormatException(BencodeResourceStrings.Format_Invalid_BencodeUnexpectedEndOfData, 0);

        var rows = new RowBuilder();
        try
        {
            ReadValue(ref reader, ref rows, valueStart: 0);

            // The reader rejects trailing bytes on the next Read, completing root validation.
            reader.Read();

            return pooled ? rows.Detach() : rows.ToArray();
        }
        finally
        {
            rows.Dispose();
        }
    }

    /// <summary>
    /// Reads a complete value beginning at the reader's current token, appending its subtree to
    /// <paramref name="rows" />.
    /// </summary>
    /// <param name="reader">The reader, positioned on the value's first token.</param>
    /// <param name="rows">The builder accumulating the flat metadata index.</param>
    /// <param name="valueStart">
    /// The byte offset where the value's encoded form begins - the reader's consumed count captured before the read
    /// that produced the current token.
    /// </param>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the reader is positioned on an unexpected token.
    /// </exception>
    private static void ReadValue(ref Utf8BencodeReader reader, ref RowBuilder rows, int valueStart)
    {
        switch (reader.TokenType)
        {
            case BencodeTokenType.Integer:
                rows.Add(reader.TryGetInt64(out long integer)
                    ? Row.Int(integer, valueStart, reader.BytesConsumed - valueStart)
                    : Row.UInt(reader.GetUInt64(), valueStart, reader.BytesConsumed - valueStart));
                return;

            case BencodeTokenType.ByteString:
                rows.Add(Row.Bytes(reader.ValueSpan.Length, valueStart, reader.BytesConsumed - valueStart));
                return;

            case BencodeTokenType.StartList:
            {
                int self = rows.Count;
                rows.Add(default);
                int count = 0;

                while (true)
                {
                    int childStart = reader.BytesConsumed;
                    if (!reader.Read() || reader.TokenType == BencodeTokenType.EndList)
                        break;

                    ReadValue(ref reader, ref rows, childStart);
                    count++;
                }

                rows.Set(self, Row.Container(BencodeValueKind.Array, childCount: count, numberOfRows: rows.Count - self, rawLocation: valueStart, rawLength: reader.BytesConsumed - valueStart));
                return;
            }

            case BencodeTokenType.StartDictionary:
            {
                int self = rows.Count;
                rows.Add(default);
                int pairs = 0;

                while (true)
                {
                    int keyStart = reader.BytesConsumed;
                    if (!reader.Read() || reader.TokenType == BencodeTokenType.EndDictionary)
                        break;

                    // The key is a property-name token; store it as a byte-string row.
                    rows.Add(Row.Bytes(reader.ValueSpan.Length, keyStart, reader.BytesConsumed - keyStart));

                    int pairValueStart = reader.BytesConsumed;
                    reader.Read();
                    ReadValue(ref reader, ref rows, pairValueStart);
                    pairs++;
                }

                rows.Set(self, Row.Container(BencodeValueKind.Object, childCount: pairs, numberOfRows: rows.Count - self, rawLocation: valueStart, rawLength: reader.BytesConsumed - valueStart));
                return;
            }

            default:
                throw new BencodeFormatException(BencodeResourceStrings.Format_Invalid_BencodeUnexpectedEndOfData, reader.BytesConsumed);
        }
    }

    /// <summary>
    /// Translates document options into the equivalent reader options.
    /// </summary>
    /// <param name="options">The document options to translate.</param>
    /// <returns>The reader options carrying the same depth and key-leniency settings.</returns>
    private static BencodeReaderOptions ToReaderOptions(BencodeDocumentOptions options) =>
        new()
        {
            MaxDepth = options.MaxDepth,
            AllowUnsortedKeys = options.AllowUnsortedKeys,
            AllowDuplicateKeys = options.AllowDuplicateKeys,
        };

    /// <summary>
    /// Ensures the document has not been disposed and returns its backing buffer.
    /// </summary>
    /// <returns>The buffer holding the parsed bytes.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    private byte[] EnsureNotDisposed() =>
        _data ?? throw new ObjectDisposedException(nameof(BencodeDocument));
}
