// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv.Writer;

/// <summary>
/// Provides a high-performance, forward-only writer that emits DotEnv text as UTF-8 bytes to an
/// <see cref="IBufferWriter{T}" /> or a <see cref="Stream" />. The writer is a <see langword="ref struct" />, so it
/// lives on the stack and cannot be boxed or captured.
/// </summary>
/// <remarks>
/// <para>
/// DotEnv is line-oriented, so the writer emits progressively: <see cref="WritePropertyName(string)" /> followed by
/// <see cref="WriteString(string)" /> produces one <c>KEY=VALUE</c> line, and <see cref="WriteComment(string)" />
/// produces one <c>#</c> comment line. <see cref="WriteStartObject" /> and <see cref="WriteEndObject" /> frame the
/// document to mirror the reader's token stream but emit no bytes of their own.
/// </para>
/// <para>
/// A value is emitted unquoted when it is safe to do so; a value that is empty is left after the <c>=</c>, and a value
/// containing whitespace at its edges, an inline-comment sequence, a quote, a backslash, or a line break is
/// double-quoted with the necessary escape sequences so a subsequent read round-trips it exactly.
/// </para>
/// </remarks>
public ref struct Utf8DotEnvWriter
{
    /// <summary>The characters a double-quoted value escapes: a quote, a backslash, a line feed, a carriage return and a tab.</summary>
    private static readonly SearchValues<char> s_escapedCharacters = SearchValues.Create("\"\\\n\r\t");

    /// <summary>The characters that can make a value need quoting wherever they fall: a line feed, a carriage return, a quote, a backslash and a <c>#</c>.</summary>
    private static readonly SearchValues<char> s_quotingCharacters = SearchValues.Create("\n\r\"\\#");

    /// <summary>The characters a plain ASCII value holds: printable ASCII, from a space to <c>~</c>, other than a quote, a backslash and <c>#</c>.</summary>
    private static readonly SearchValues<char> s_plainCharacters =
        SearchValues.Create(" !$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]^_`abcdefghijklmnopqrstuvwxyz{|}~");

    /// <summary>The writer options.</summary>
    private readonly DotEnvWriterOptions _options;

    /// <summary>The destination, which the writer writes its bytes and text through.</summary>
    private Utf8OutputSink _sink;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DotEnvWriter" /> struct that writes to the supplied buffer.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8DotEnvWriter(IBufferWriter<byte> output)
        : this(output, DotEnvWriterOptions.Default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DotEnvWriter" /> struct that writes to the supplied buffer
    /// using the supplied options.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8DotEnvWriter(IBufferWriter<byte> output, DotEnvWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(output);

        _sink = new Utf8OutputSink(output);
        _options = options;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DotEnvWriter" /> struct that writes to the supplied stream.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    public Utf8DotEnvWriter(Stream stream)
        : this(stream, DotEnvWriterOptions.Default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8DotEnvWriter" /> struct that writes to the supplied stream
    /// using the supplied options.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    public Utf8DotEnvWriter(Stream stream, DotEnvWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(stream);

        _sink = new Utf8OutputSink(stream);
        _options = options;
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
    /// Gets the prefix a key is written with when <see cref="DotEnvWriterOptions.WriteExportPrefix" /> is set.
    /// </summary>
    private static ReadOnlySpan<byte> ExportPrefix => "export "u8;

    /// <summary>
    /// Gets the number of bytes of the prefix each key is written with: those of the <c>export</c> prefix when
    /// <see cref="DotEnvWriterOptions.WriteExportPrefix" /> is set; otherwise none.
    /// </summary>
    private readonly int PrefixLength => _options.WriteExportPrefix ? ExportPrefix.Length : 0;

    /// <summary>
    /// Writes the document object start. DotEnv has no object delimiter, so this method emits no bytes; it exists to
    /// mirror the reader's token stream.
    /// </summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance method by design: it is part of the writer's token-stream surface and mirrors the reader.")]
    public readonly void WriteStartObject()
    {
    }

    /// <summary>
    /// Writes the document object end. DotEnv has no object delimiter, so this method emits no bytes; it exists to
    /// mirror the reader's token stream.
    /// </summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance method by design: it is part of the writer's token-stream surface and mirrors the reader.")]
    public readonly void WriteEndObject()
    {
    }

    /// <summary>
    /// Writes a key name, followed by the <c>=</c> assignment. Call <see cref="WriteString(string)" /> next to write
    /// the value.
    /// </summary>
    /// <param name="name">The key name.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> is not a key the reader reads back: one that begins with an ASCII letter or
    /// <c>_</c> and holds only ASCII letters, digits and <c>_</c>.
    /// </exception>
    /// <remarks>
    /// The <c>export</c> prefix is emitted when <see cref="DotEnvWriterOptions.WriteExportPrefix" /> is set.
    /// </remarks>
    public void WritePropertyName(string name) =>
        WritePropertyName(name, _options.WriteExportPrefix);

    /// <summary>
    /// Writes a key name with an explicit <c>export</c> decision, followed by the <c>=</c> assignment. Call
    /// <see cref="WriteString(string)" /> next to write the value.
    /// </summary>
    /// <param name="name">The key name.</param>
    /// <param name="export"><see langword="true" /> to prefix the key with the <c>export</c> keyword.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> is not a key the reader reads back: one that begins with an ASCII letter or
    /// <c>_</c> and holds only ASCII letters, digits and <c>_</c>.
    /// </exception>
    /// <remarks>
    /// The writer accepts exactly the keys <see cref="Bodu.Text.DotEnv.Reader.Utf8DotEnvReader" /> reads, which match
    /// <c>[A-Za-z_][A-Za-z0-9_]*</c>, so an empty name, or one holding <c>=</c>, <c>#</c>, white space, a line break or
    /// any other character, is refused rather than written as text that does not read back.
    /// </remarks>
    public void WritePropertyName(string name, bool export)
    {
        ThrowHelper.ThrowIfNull(name);
        if (!IsKey(name)) throw new ArgumentException(DotEnvResourceStrings.Arg_Invalid_DotEnvKeyName, nameof(name));

        if (export)
            _sink.WriteRaw("export "u8);

        _sink.WriteText(name);
        _sink.WriteRaw("="u8);
    }

    /// <summary>
    /// Writes a string value, quoting and escaping it when required, followed by a line feed.
    /// </summary>
    /// <param name="value">The value to write.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    public void WriteString(string value)
    {
        ThrowHelper.ThrowIfNull(value);

        if (NeedsQuoting(value))
            WriteQuoted(value);
        else
            _sink.WriteText(value);

        _sink.WriteRaw("\n"u8);
    }

    /// <summary>
    /// Writes a comment as one comment line per line of its text, each prefixed with <c>#</c> and followed by a line
    /// feed.
    /// </summary>
    /// <param name="text">The comment text, without the leading prefix.</param>
    /// <remarks>
    /// A carriage return, a line feed, or a carriage return followed by a line feed ends a line of the text, as it ends
    /// a line for <see cref="Bodu.Text.DotEnv.Reader.Utf8DotEnvReader" />, so each line reads back as a comment of its
    /// own rather than as an entry; an empty line becomes an empty comment line.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="text" /> is <see langword="null" />.
    /// </exception>
    public void WriteComment(string text)
    {
        ThrowHelper.ThrowIfNull(text);

        ReadOnlySpan<char> remaining = text;
        int lineBreak;
        while ((lineBreak = remaining.IndexOfAny('\r', '\n')) >= 0)
        {
            WriteCommentLine(remaining[..lineBreak]);

            int next = lineBreak + 1;
            if (remaining[lineBreak] == '\r' && next < remaining.Length && remaining[next] == '\n')
                next++;

            remaining = remaining[next..];
        }

        WriteCommentLine(remaining);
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
    /// Determines whether a name is a key <see cref="Bodu.Text.DotEnv.Reader.Utf8DotEnvReader" /> reads back, one that
    /// matches <c>[A-Za-z_][A-Za-z0-9_]*</c>, which <see cref="WritePropertyName(string)" /> writes rather than
    /// refuses.
    /// </summary>
    /// <param name="name">The name to test.</param>
    /// <returns><see langword="true" /> when the name is a readable key; otherwise <see langword="false" />.</returns>
    internal static bool IsKey(string name)
    {
        if (name.Length == 0 || !(char.IsAsciiLetter(name[0]) || name[0] == '_'))
            return false;

        foreach (char c in name.AsSpan(1))
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Determines whether a value is plain ASCII: printable ASCII characters other than a quote, a backslash and
    /// <c>#</c>, the first of which is neither a space nor an apostrophe and the last not a space.
    /// </summary>
    /// <param name="value">The value to test, which is not <see langword="null" />.</param>
    /// <returns>
    /// <see langword="true" /> when the value is plain ASCII, the empty value included, which
    /// <see cref="WriteString(string)" /> writes unquoted and whose UTF-8 is its characters, one byte each; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The only white space among printable ASCII characters is the space, so neither end of a plain ASCII value is
    /// white space; it begins with no quote and holds no line break, quote, backslash or <c>#</c>, so nothing in it
    /// calls for quoting.
    /// </remarks>
    internal static bool IsPlainAscii(string value) =>
        !value.AsSpan().ContainsAnyExcept(s_plainCharacters) && (value.Length == 0 || (value[0] is not (' ' or '\'') && value[^1] != ' '));

    /// <summary>
    /// Writes a key that <see cref="IsKey(string)" /> accepts, from its UTF-8 bytes, followed by the <c>=</c>
    /// assignment, as <see cref="WritePropertyName(string)" /> writes it, the <c>export</c> prefix included when the
    /// options ask for it.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    internal void WriteKeyUtf8(scoped ReadOnlySpan<byte> utf8Name)
    {
        int length = PrefixLength + utf8Name.Length + 1;
        Span<byte> destination = _sink.GetSpan(length);

        int position = WriteKeyStart(destination, utf8Name);
        destination[position] = (byte)'=';
        _sink.Advance(length);
    }

    /// <summary>
    /// Writes a value that needs no quoting, from its UTF-8 bytes, followed by a line feed, as
    /// <see cref="WriteString(string)" /> writes it.
    /// </summary>
    /// <param name="utf8Value">
    /// The UTF-8 bytes of a value <see cref="WriteString(string)" /> writes unquoted: ASCII text that holds no white
    /// space, quote, backslash or line break.
    /// </param>
    internal void WritePlainValue(scoped ReadOnlySpan<byte> utf8Value)
    {
        Span<byte> destination = _sink.GetSpan(utf8Value.Length + 1);

        utf8Value.CopyTo(destination);
        destination[utf8Value.Length] = (byte)'\n';
        _sink.Advance(utf8Value.Length + 1);
    }

    /// <summary>
    /// Writes one <c>KEY=VALUE</c> line of a key that <see cref="IsKey(string)" /> accepts and a value that needs no
    /// quoting, from their UTF-8 bytes, as <see cref="WritePropertyName(string)" /> and
    /// <see cref="WriteString(string)" /> write them, in one write to the destination.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <param name="utf8Value">The UTF-8 bytes of a value <see cref="WriteString(string)" /> writes unquoted.</param>
    internal void WritePlainEntry(scoped ReadOnlySpan<byte> utf8Name, scoped ReadOnlySpan<byte> utf8Value)
    {
        int length = PrefixLength + utf8Name.Length + utf8Value.Length + 2;
        Span<byte> destination = _sink.GetSpan(length);

        int position = WriteKeyStart(destination, utf8Name);
        destination[position++] = (byte)'=';
        utf8Value.CopyTo(destination[position..]);
        destination[length - 1] = (byte)'\n';
        _sink.Advance(length);
    }

    /// <summary>
    /// Writes one <c>KEY=VALUE</c> line of a key that <see cref="IsKey(string)" /> accepts, from its UTF-8 bytes, and a
    /// string value, as <see cref="WritePropertyName(string)" /> and <see cref="WriteString(string)" /> write them, in
    /// one write to the destination when the value needs no quoting.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <param name="value">The value, which is not <see langword="null" />.</param>
    internal void WriteStringEntry(scoped ReadOnlySpan<byte> utf8Name, string value)
    {
        if (NeedsQuoting(value))
        {
            WriteKeyUtf8(utf8Name);
            WriteQuoted(value);
            _sink.WriteRaw("\n"u8);
            return;
        }

        int length = PrefixLength + utf8Name.Length + Encoding.UTF8.GetByteCount(value) + 2;
        Span<byte> destination = _sink.GetSpan(length);

        int position = WriteKeyStart(destination, utf8Name);
        destination[position++] = (byte)'=';
        position += Encoding.UTF8.GetBytes(value, destination[position..]);
        destination[position] = (byte)'\n';
        _sink.Advance(length);
    }

    /// <summary>
    /// Writes one <c>KEY=VALUE</c> line of a key that <see cref="IsKey(string)" /> accepts, from its UTF-8 bytes, and a
    /// value that <see cref="IsPlainAscii(string)" /> accepts, narrowing each character of the value to its byte, as
    /// <see cref="WriteStringEntry(ReadOnlySpan{byte}, string)" /> writes it.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <param name="value">A value <see cref="IsPlainAscii(string)" /> accepts.</param>
    /// <remarks>
    /// The line is as long as the one <see cref="WriteStringEntry(ReadOnlySpan{byte}, string)" /> writes, since each
    /// character of the value is one byte of UTF-8, so the destination is asked for, and advanced by, the same number
    /// of bytes, once each.
    /// </remarks>
    internal void WriteAsciiEntry(scoped ReadOnlySpan<byte> utf8Name, string value)
    {
        int length = PrefixLength + utf8Name.Length + value.Length + 2;
        Span<byte> destination = _sink.GetSpan(length);

        int position = WriteKeyStart(destination, utf8Name);
        destination[position++] = (byte)'=';
        _ = Ascii.FromUtf16(value, destination.Slice(position, value.Length), out _);
        destination[length - 1] = (byte)'\n';
        _sink.Advance(length);
    }

    /// <summary>
    /// Writes the <c>export</c> prefix, when the options ask for it, and a key's UTF-8 bytes at the start of a buffer,
    /// copying nothing for an absent prefix.
    /// </summary>
    /// <param name="destination">
    /// The buffer, which holds at least <see cref="PrefixLength" /> bytes more than the key.
    /// </param>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <returns>The number of bytes written: <see cref="PrefixLength" /> and the key's.</returns>
    private readonly int WriteKeyStart(Span<byte> destination, scoped ReadOnlySpan<byte> utf8Name)
    {
        int position = 0;
        if (_options.WriteExportPrefix)
        {
            ExportPrefix.CopyTo(destination);
            position = ExportPrefix.Length;
        }

        utf8Name.CopyTo(destination[position..]);
        return position + utf8Name.Length;
    }

    /// <summary>
    /// Writes one comment line: the <c>#</c> prefix, the text and a line feed.
    /// </summary>
    /// <param name="line">The text of the line, which holds no line break.</param>
    private void WriteCommentLine(ReadOnlySpan<char> line)
    {
        _sink.WriteRaw("#"u8);
        _sink.WriteText(line);
        _sink.WriteRaw("\n"u8);
    }

    /// <summary>
    /// Writes a double-quoted, escaped rendering of the supplied value.
    /// </summary>
    /// <param name="value">The value to quote.</param>
    /// <remarks>
    /// The text between the characters that are escaped is written as it is, run by run. Each escaped character is
    /// ASCII, so no run ends inside a surrogate pair, and the runs encode to the bytes the whole rendering would.
    /// </remarks>
    private void WriteQuoted(string value)
    {
        _sink.WriteRaw("\""u8);

        ReadOnlySpan<char> remaining = value;
        int escape;
        while ((escape = remaining.IndexOfAny(s_escapedCharacters)) >= 0)
        {
            _sink.WriteText(remaining[..escape]);
            _sink.WriteRaw(remaining[escape] switch
            {
                '"' => "\\\""u8,
                '\\' => "\\\\"u8,
                '\n' => "\\n"u8,
                '\r' => "\\r"u8,
                _ => "\\t"u8,
            });
            remaining = remaining[(escape + 1)..];
        }

        _sink.WriteText(remaining);
        _sink.WriteRaw("\""u8);
    }

    /// <summary>
    /// Determines whether a value must be double-quoted to round-trip safely.
    /// </summary>
    /// <param name="value">The value to test.</param>
    /// <returns><see langword="true" /> when the value requires quoting.</returns>
    /// <remarks>
    /// The reader trims every Unicode whitespace character from the ends of an unquoted value, and a <c>#</c> after any
    /// of them starts an inline comment, so the same whitespace set decides quoting here.
    /// </remarks>
    private static bool NeedsQuoting(string value)
    {
        if (value.Length == 0)
            return false;

        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
            return true;

        if (value[0] is '"' or '\'')
            return true;

        // A line break, a quote or a backslash always needs quoting, and a '#' only after white space, so the search
        // stops at each of them and goes on past a '#' that follows anything else.
        int from = 0;
        int index;
        while ((index = value.AsSpan(from).IndexOfAny(s_quotingCharacters)) >= 0)
        {
            index += from;
            if (value[index] != '#' || (index > 0 && char.IsWhiteSpace(value[index - 1])))
                return true;

            from = index + 1;
        }

        return false;
    }
}
