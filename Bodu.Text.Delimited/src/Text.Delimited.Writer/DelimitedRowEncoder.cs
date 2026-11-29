// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedRowEncoder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Delimited.Writer;

/// <summary>
/// Encodes the rows of one record into a buffer, field by field, quoting each field as
/// <see cref="Utf8DelimitedWriter" /> quotes it, so that the serializer writes a record whole, with
/// <see cref="Utf8DelimitedWriter.WriteEncodedRows" />, or not at all.
/// </summary>
/// <remarks>
/// <para>
/// A field is written from its text or, for a number, date, time or identifier, from its ASCII bytes, without a string.
/// The rows are exactly the bytes the writer writes for the same fields, delimiters and CRLF terminators included.
/// </para>
/// <para>
/// The encoder rents its buffer from <see cref="ArrayPool{T}.Shared" /> and returns it on <see cref="Dispose" />, which
/// its creator calls in a <see langword="finally" /> block; the buffer holds only bytes.
/// </para>
/// </remarks>
internal ref struct DelimitedRowEncoder
{
    /// <summary>The writer options, whose delimiter, quote and comment character are ASCII.</summary>
    private readonly DelimitedWriterOptions _options;

    /// <summary>The buffer the rows are encoded into.</summary>
    private byte[] _buffer;

    /// <summary>The number of bytes encoded.</summary>
    private int _length;

    /// <summary>The number of fields encoded in the current row.</summary>
    private int _fieldCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="DelimitedRowEncoder" /> struct.
    /// </summary>
    /// <param name="options">The writer options, which the writer the rows are written to has checked.</param>
    internal DelimitedRowEncoder(DelimitedWriterOptions options)
    {
        _options = options;
        _buffer = ArrayPool<byte>.Shared.Rent(1024);
        _length = 0;
        _fieldCount = 0;
    }

    /// <summary>
    /// Gets the rows encoded since the last <see cref="Clear" />.
    /// </summary>
    /// <value>The encoded bytes.</value>
    internal readonly ReadOnlySpan<byte> Written => _buffer.AsSpan(0, _length);

    /// <summary>
    /// Discards the rows encoded, so that the next record's are encoded from the start of the buffer.
    /// </summary>
    internal void Clear()
    {
        _length = 0;
        _fieldCount = 0;
    }

    /// <summary>
    /// Encodes a field of text, after a delimiter unless it is the first of its row.
    /// </summary>
    /// <param name="field">The field's text.</param>
    /// <param name="isOnly">Whether the field is the only one of its row.</param>
    /// <param name="rowWritten">Whether a row precedes the field's own in the document.</param>
    internal void WriteField(scoped ReadOnlySpan<char> field, bool isOnly, bool rowWritten)
    {
        bool isFirst = BeginField(field.Length);
        if (!Utf8DelimitedWriter.NeedsQuoting(field, isFirst, isOnly, rowWritten, _options))
        {
            Ensure(Encoding.UTF8.GetMaxByteCount(field.Length));
            _length += Encoding.UTF8.GetBytes(field, _buffer.AsSpan(_length));
            return;
        }

        // A quoted field is its text with each quote doubled, between quotes; the quote is ASCII, so the text is written
        // run by run between quotes, which never splits a surrogate pair.
        char quote = _options.EffectiveQuote;
        Ensure(Encoding.UTF8.GetMaxByteCount(field.Length) + field.Length + 2);
        _buffer[_length++] = (byte)quote;

        ReadOnlySpan<char> remaining = field;
        int next;
        while ((next = remaining.IndexOf(quote)) >= 0)
        {
            _length += Encoding.UTF8.GetBytes(remaining[..next], _buffer.AsSpan(_length));
            _buffer[_length++] = (byte)quote;
            _buffer[_length++] = (byte)quote;
            remaining = remaining[(next + 1)..];
        }

        _length += Encoding.UTF8.GetBytes(remaining, _buffer.AsSpan(_length));
        _buffer[_length++] = (byte)quote;
    }

    /// <summary>
    /// Encodes a field of ASCII text, after a delimiter unless it is the first of its row.
    /// </summary>
    /// <param name="ascii">The field's ASCII bytes.</param>
    /// <param name="isOnly">Whether the field is the only one of its row.</param>
    internal void WriteField(scoped ReadOnlySpan<byte> ascii, bool isOnly)
    {
        bool isFirst = BeginField(ascii.Length);
        if (!Utf8DelimitedWriter.NeedsQuoting(ascii, isFirst, isOnly, _options))
        {
            ascii.CopyTo(_buffer.AsSpan(_length));
            _length += ascii.Length;
            return;
        }

        byte quote = (byte)_options.EffectiveQuote;
        Ensure((ascii.Length * 2) + 2);
        _buffer[_length++] = quote;
        foreach (byte value in ascii)
        {
            if (value == quote)
                _buffer[_length++] = quote;

            _buffer[_length++] = value;
        }

        _buffer[_length++] = quote;
    }

    /// <summary>
    /// Ends the current row with a CRLF terminator.
    /// </summary>
    internal void EndRow()
    {
        Ensure(2);
        _buffer[_length++] = (byte)'\r';
        _buffer[_length++] = (byte)'\n';
        _fieldCount = 0;
    }

    /// <summary>
    /// Returns the buffer to the pool. The encoder must not be used afterwards.
    /// </summary>
    internal void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = [];
        _length = 0;
    }

    /// <summary>
    /// Writes the delimiter before every field but the first of its row, and makes room for a field as long as the
    /// given number of bytes.
    /// </summary>
    /// <param name="length">The field's length, in bytes or characters.</param>
    /// <returns><see langword="true" /> when the field is the first of its row.</returns>
    private bool BeginField(int length)
    {
        Ensure(length + 1);

        bool isFirst = _fieldCount++ == 0;
        if (!isFirst)
            _buffer[_length++] = (byte)_options.EffectiveDelimiter;

        return isFirst;
    }

    /// <summary>
    /// Makes room in the buffer for a number of bytes after those encoded.
    /// </summary>
    /// <param name="count">The number of bytes needed.</param>
    private void Ensure(int count)
    {
        if (_buffer.Length - _length >= count)
            return;

        byte[] grown = ArrayPool<byte>.Shared.Rent(Math.Max(_buffer.Length * 2, _length + count));
        _buffer.AsSpan(0, _length).CopyTo(grown);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = grown;
    }
}
