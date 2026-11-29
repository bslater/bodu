// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DelimitedWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Serialization;

namespace Bodu.Text.Delimited.Writer;

/// <summary>
/// Provides a forward-only writer that emits delimited (RFC 4180 CSV/TSV) text as UTF-8 bytes to an
/// <see cref="IBufferWriter{T}" /> or a <see cref="Stream" />. The writer is a <see langword="ref struct" />.
/// </summary>
/// <remarks>
/// <para>
/// Records are written between <see cref="WriteStartArray" /> and <see cref="WriteEndArray" />. An object record -
/// <see cref="WriteStartObject" />, <see cref="WritePropertyName(string)" /> / <see cref="WriteString(string)" />
/// pairs, then <see cref="WriteEndObject" /> - contributes a header row (from the first record's names) followed by a
/// value row. A positional record - a nested <see cref="WriteStartArray" /> of <see cref="WriteString(string)" />
/// values - contributes a value row with no header.
/// </para>
/// <para>
/// A field is quoted, with internal quotes doubled, when the reader would otherwise read it back differently: when it
/// contains the delimiter, the quote character, or a line break; when it begins or ends with a space or a tab; when it
/// is the first field of its record and begins with <see cref="DelimitedWriterOptions.CommentChar" />; when it is the
/// first field the writer writes and begins with U+FEFF; and when it is the only field of its record and is empty.
/// Every other field is written bare.
/// </para>
/// <para>
/// The output therefore round-trips through <see cref="Bodu.Text.Delimited.Reader.Utf8DelimitedReader" /> with the same
/// delimiter and quote: a record of one empty field is written <c>""</c> rather than as an empty line, which the reader
/// skips; a first field is not read as a comment line by a reader that allows comments with the writer's comment
/// character; a U+FEFF that begins the document is not skipped as a byte order mark; and a reader with
/// <see cref="Bodu.Text.Delimited.Reader.DelimitedReaderOptions.TrimFields" /> keeps the spaces and tabs at a field's
/// ends. A record with no fields at all is written as an empty line, which the reader skips.
/// </para>
/// </remarks>
public ref struct Utf8DelimitedWriter
{
    /// <summary>The writer options.</summary>
    private readonly DelimitedWriterOptions _options;

    /// <summary>The header names captured from the first object record.</summary>
    private readonly List<string> _headers;

    /// <summary>The current record's field names (object mode).</summary>
    private readonly List<string> _names;

    /// <summary>The current record's field values.</summary>
    private readonly List<string> _values;

    /// <summary>The current container nesting depth.</summary>
    private int _depth;

    /// <summary>Whether the current record is an object (versus a positional array).</summary>
    private bool _recordIsObject;

    /// <summary>Whether the header row has been written.</summary>
    private bool _headerWritten;

    /// <summary>Whether any row has been written, so that no later field begins the document.</summary>
    private bool _rowWritten;

    /// <summary>The destination, which the writer writes its bytes and text through.</summary>
    private Utf8OutputSink _sink;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DelimitedWriter" /> struct that writes to the supplied buffer.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8DelimitedWriter(IBufferWriter<byte> output)
        : this(output, DelimitedWriterOptions.Default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DelimitedWriter" /> struct that writes to the supplied buffer
    /// using the supplied options.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the delimiter, quote or comment character of <paramref name="options" /> is not an ASCII character
    /// or is a carriage return or a line feed, when the delimiter equals the quote, or when the comment character
    /// equals the delimiter or the quote.
    /// </exception>
    public Utf8DelimitedWriter(IBufferWriter<byte> output, DelimitedWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(output);
        DelimitedThrowHelper.ThrowIfUnusableDialect(options);

        _sink = new Utf8OutputSink(output);
        _options = options;
        _headers = [];
        _names = [];
        _values = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DelimitedWriter" /> struct that writes to the supplied buffer
    /// using the supplied options, continuing a document that another writer may already have started.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options.</param>
    /// <param name="continuesDocument">
    /// Whether the rows written follow rows already written to the document, so that none of their fields begins it.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the delimiter, quote or comment character of <paramref name="options" /> is not an ASCII character
    /// or is a carriage return or a line feed, when the delimiter equals the quote, or when the comment character
    /// equals the delimiter or the quote.
    /// </exception>
    internal Utf8DelimitedWriter(IBufferWriter<byte> output, DelimitedWriterOptions options, bool continuesDocument)
        : this(output, options)
    {
        _rowWritten = continuesDocument;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DelimitedWriter" /> struct that writes to the supplied buffer
    /// using the supplied options, continuing a document that another writer may already have started, and collecting
    /// fields in lists the caller owns.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options.</param>
    /// <param name="continuesDocument">
    /// Whether the rows written follow rows already written to the document, so that none of their fields begins it.
    /// </param>
    /// <param name="headers">The list the header names are kept in, which is cleared.</param>
    /// <param name="names">The list a record's field names are collected in.</param>
    /// <param name="values">The list a record's field values are collected in.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the delimiter, quote or comment character of <paramref name="options" /> is not an ASCII character
    /// or is a carriage return or a line feed, when the delimiter equals the quote, or when the comment character
    /// equals the delimiter or the quote.
    /// </exception>
    /// <remarks>
    /// A caller that writes record after record, each with a writer of its own, passes the same lists to every writer,
    /// so that the records do not each allocate them.
    /// </remarks>
    internal Utf8DelimitedWriter(
        IBufferWriter<byte> output,
        DelimitedWriterOptions options,
        bool continuesDocument,
        List<string> headers,
        List<string> names,
        List<string> values)
    {
        ThrowHelper.ThrowIfNull(output);
        DelimitedThrowHelper.ThrowIfUnusableDialect(options);
        headers.Clear();

        _sink = new Utf8OutputSink(output);
        _options = options;
        _headers = headers;
        _names = names;
        _values = values;
        _rowWritten = continuesDocument;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DelimitedWriter" /> struct that writes to the supplied stream.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    public Utf8DelimitedWriter(Stream stream)
        : this(stream, DelimitedWriterOptions.Default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DelimitedWriter" /> struct that writes to the supplied stream
    /// using the supplied options.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the delimiter, quote or comment character of <paramref name="options" /> is not an ASCII character
    /// or is a carriage return or a line feed, when the delimiter equals the quote, or when the comment character
    /// equals the delimiter or the quote.
    /// </exception>
    public Utf8DelimitedWriter(Stream stream, DelimitedWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(stream);
        DelimitedThrowHelper.ThrowIfUnusableDialect(options);

        _sink = new Utf8OutputSink(stream);
        _options = options;
        _headers = [];
        _names = [];
        _values = [];
    }

    /// <summary>
    /// Gets the number of bytes flushed to the destination.
    /// </summary>
    /// <value>The committed byte count.</value>
    public readonly long BytesCommitted => _sink.BytesCommitted;

    /// <summary>
    /// Gets the number of bytes written but not yet flushed to the destination.
    /// </summary>
    /// <value>The pending byte count; always zero in direct buffer-writer mode.</value>
    public readonly long BytesPending => _sink.BytesPending;

    /// <summary>
    /// Writes the start of the document array, or the start of a positional record when already inside the document.
    /// </summary>
    public void WriteStartArray()
    {
        if (_depth == 0)
        {
            _depth = 1;
            return;
        }

        _recordIsObject = false;
        _names.Clear();
        _values.Clear();
        _depth = 2;
    }

    /// <summary>
    /// Writes the end of the document array, or flushes a positional record when inside the document.
    /// </summary>
    public void WriteEndArray()
    {
        if (_depth == 2)
        {
            FlushRecord();
            _depth = 1;
            return;
        }

        _depth = 0;
    }

    /// <summary>
    /// Writes the start of an object record.
    /// </summary>
    public void WriteStartObject()
    {
        _recordIsObject = true;
        _names.Clear();
        _values.Clear();
        _depth = 2;
    }

    /// <summary>
    /// Writes the end of an object record, emitting the header row on the first record.
    /// </summary>
    public void WriteEndObject()
    {
        FlushRecord();
        _depth = 1;
    }

    /// <summary>
    /// Writes the name of the next field within an object record.
    /// </summary>
    /// <param name="name">The field name.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    public readonly void WritePropertyName(string name)
    {
        ThrowHelper.ThrowIfNull(name);

        _names.Add(name);
    }

    /// <summary>
    /// Writes the value of the next field.
    /// </summary>
    /// <param name="value">The field value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    public readonly void WriteString(string value)
    {
        ThrowHelper.ThrowIfNull(value);

        _values.Add(value);
    }

    /// <summary>
    /// Flushes any buffered bytes to the destination stream. This method is a no-op in direct buffer-writer mode.
    /// </summary>
    public void Flush() =>
        _sink.Flush();

    /// <summary>
    /// Flushes any buffered bytes and releases the writer.
    /// </summary>
    public void Dispose() => Flush();

    /// <summary>
    /// Writes the accumulated record to the output, emitting the header row first when required.
    /// </summary>
    private void FlushRecord()
    {
        if (_recordIsObject && !_headerWritten && !_options.NoHeader)
        {
            for (int i = 0; i < _names.Count; i++)
                _headers.Add(_names[i]);

            WriteRow(_names);
            _headerWritten = true;
        }

        WriteRow(_values);
    }

    /// <summary>
    /// Writes a single row of fields, quoting where required, followed by a CRLF terminator.
    /// </summary>
    /// <param name="fields">The fields to write.</param>
    private void WriteRow(List<string> fields)
    {
        for (int i = 0; i < fields.Count; i++)
        {
            // The constructors have checked that the delimiter is ASCII, so it is one UTF-8 byte.
            if (i > 0)
                _sink.WriteByte((byte)_options.EffectiveDelimiter);

            WriteField(fields[i], isFirst: i == 0, isOnly: fields.Count == 1);
        }

        _sink.WriteRaw("\r\n"u8);
        _rowWritten = true;
    }

    /// <summary>
    /// Writes a single field, quoting and escaping it when the reader would otherwise read it back differently.
    /// </summary>
    /// <param name="field">The field value.</param>
    /// <param name="isFirst">Whether the field is the first of its record.</param>
    /// <param name="isOnly">Whether the field is the only one of its record.</param>
    private void WriteField(string field, bool isFirst, bool isOnly)
    {
        if (!NeedsQuoting(field, isFirst, isOnly, _rowWritten, _options))
        {
            _sink.WriteText(field);
            return;
        }

        // The quote is ASCII, so writing the text run by run between quotes, each quote doubled, never splits a
        // surrogate pair, and gives the bytes the doubled text would.
        byte quote = (byte)_options.EffectiveQuote;
        ReadOnlySpan<byte> doubled = [quote, quote];
        ReadOnlySpan<char> remaining = field;
        _sink.WriteByte(quote);

        int next;
        while ((next = remaining.IndexOf((char)quote)) >= 0)
        {
            _sink.WriteText(remaining[..next]);
            _sink.WriteRaw(doubled);
            remaining = remaining[(next + 1)..];
        }

        _sink.WriteText(remaining);
        _sink.WriteByte(quote);
    }

    /// <summary>
    /// Writes rows a <see cref="DelimitedRowEncoder" /> encoded, as the writer would have written the same fields, and
    /// records that a row, and when they include it the header row, have been written.
    /// </summary>
    /// <param name="rows">The encoded rows, each ending with a CRLF terminator.</param>
    /// <param name="includesHeader">Whether the rows begin with the header row.</param>
    /// <remarks>
    /// The encoder quotes each field with
    /// <see cref="NeedsQuoting(ReadOnlySpan{char}, bool, bool, bool, DelimitedWriterOptions)" />, given
    /// <see cref="RowWritten" /> for the first row, which is the rule <see cref="WriteEndObject" /> applies.
    /// </remarks>
    internal void WriteEncodedRows(scoped ReadOnlySpan<byte> rows, bool includesHeader)
    {
        _sink.WriteRaw(rows);
        _rowWritten = true;
        if (includesHeader)
            _headerWritten = true;
    }

    /// <summary>
    /// Gets a value indicating whether the next object record is preceded by the header row.
    /// </summary>
    /// <value>
    /// <see langword="true" /> before the first object record is written, unless the options suppress the header row.
    /// </value>
    internal readonly bool HeaderPending => !_headerWritten && !_options.NoHeader;

    /// <summary>
    /// Gets a value indicating whether any row has been written, so that no later field begins the document.
    /// </summary>
    /// <value><see langword="true" /> once a row has been written.</value>
    internal readonly bool RowWritten => _rowWritten;

    /// <summary>
    /// Determines whether a field must be quoted to read back as written.
    /// </summary>
    /// <param name="field">The field value.</param>
    /// <param name="isFirst">Whether the field is the first of its record.</param>
    /// <param name="isOnly">Whether the field is the only one of its record.</param>
    /// <param name="rowWritten">
    /// Whether a row has been written before the field's own, so that the field does not begin the document.
    /// </param>
    /// <param name="options">The writer options, whose delimiter, quote and comment character are ASCII.</param>
    /// <returns><see langword="true" /> when the field must be quoted; otherwise <see langword="false" />.</returns>
    internal static bool NeedsQuoting(ReadOnlySpan<char> field, bool isFirst, bool isOnly, bool rowWritten, DelimitedWriterOptions options)
    {
        // A record of one empty field would otherwise be an empty line, which the reader skips.
        if (field.Length == 0)
            return isOnly;

        // A U+FEFF that begins the document is encoded as the UTF-8 byte order mark, which the reader skips.
        if (isFirst && !rowWritten && field[0] == '\uFEFF')
            return true;

        // A first field beginning with the comment character would read as a comment line, and a reader with TrimFields
        // would trim a space or a tab at either end.
        if ((isFirst && field[0] == options.EffectiveCommentChar) || field[0] is ' ' or '\t' || field[^1] is ' ' or '\t')
            return true;

        ReadOnlySpan<char> stops = [options.EffectiveDelimiter, options.EffectiveQuote, '\r', '\n'];
        return field.IndexOfAny(stops) >= 0;
    }

    /// <summary>
    /// Determines whether a field of ASCII text must be quoted to read back as written, as
    /// <see cref="NeedsQuoting(ReadOnlySpan{char}, bool, bool, bool, DelimitedWriterOptions)" /> decides for its
    /// characters.
    /// </summary>
    /// <param name="ascii">The field's ASCII bytes.</param>
    /// <param name="isFirst">Whether the field is the first of its record.</param>
    /// <param name="isOnly">Whether the field is the only one of its record.</param>
    /// <param name="options">The writer options, whose delimiter, quote and comment character are ASCII.</param>
    /// <returns><see langword="true" /> when the field must be quoted; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// Each ASCII byte is the character it encodes, and none is U+FEFF, so the tests are the tests on the characters.
    /// </remarks>
    internal static bool NeedsQuoting(ReadOnlySpan<byte> ascii, bool isFirst, bool isOnly, DelimitedWriterOptions options)
    {
        if (ascii.Length == 0)
            return isOnly;

        if ((isFirst && ascii[0] == (byte)options.EffectiveCommentChar) || ascii[0] is (byte)' ' or (byte)'\t' || ascii[^1] is (byte)' ' or (byte)'\t')
            return true;

        ReadOnlySpan<byte> stops = [(byte)options.EffectiveDelimiter, (byte)options.EffectiveQuote, (byte)'\r', (byte)'\n'];
        return ascii.IndexOfAny(stops) >= 0;
    }
}
