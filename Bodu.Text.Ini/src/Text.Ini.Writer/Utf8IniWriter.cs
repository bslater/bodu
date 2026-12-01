// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Serialization;

namespace Bodu.Text.Ini.Writer;

/// <summary>
/// Provides a forward-only writer that emits INI text as UTF-8 bytes to an <see cref="IBufferWriter{T}" /> or a
/// <see cref="Stream" />. The writer is a <see langword="ref struct" />.
/// </summary>
/// <remarks>
/// <para>
/// INI is line-oriented, so the writer emits progressively: <see cref="WriteSectionHeader(string)" /> produces a
/// <c>[name]</c> line, <see cref="WritePropertyName(string)" /> followed by <see cref="WriteString(string)" /> produces
/// one <c>key=value</c> line, and <see cref="WriteComment(string)" /> produces one comment line per line of its text.
/// </para>
/// <para>
/// The writer writes only text that <see cref="Bodu.Text.Ini.Reader.Utf8IniReader" /> reads back unchanged, and throws
/// <see cref="ArgumentException" /> for the following:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// a value containing a line break, which a <c>key=value</c> line cannot hold, or beginning or ending with a space or a
/// tab, which the reader trims;
/// </description>
/// </item>
/// <item>
/// <description>
/// a key that is empty, begins or ends with a space or a tab, contains <c>=</c> or a line break, or begins with
/// <c>[</c>, <c>;</c> or <c>#</c>, which the reader would read as another key, a section header or a comment;
/// </description>
/// </item>
/// <item>
/// <description>
/// a section name that is empty, begins or ends with a space or a tab, contains a line break, or holds a <c>]</c> that
/// a <c>;</c> or <c>#</c> follows after optional spaces and tabs, where the reader would end the name;
/// </description>
/// </item>
/// <item>
/// <description>
/// a key or a section name that begins with U+FEFF, which the reader skips as a byte order mark at the start of a
/// document, refused wherever the name is written so that the rule does not depend on position.
/// </description>
/// </item>
/// </list>
/// </remarks>
public ref struct Utf8IniWriter
{
    /// <summary>The writer options.</summary>
    private readonly IniWriterOptions _options;

    /// <summary>The destination, which the writer writes its bytes and text through.</summary>
    private Utf8OutputSink _sink;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8IniWriter" /> struct that writes to the supplied buffer.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8IniWriter(IBufferWriter<byte> output)
        : this(output, IniWriterOptions.Default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8IniWriter" /> struct that writes to the supplied buffer using
    /// the supplied options.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8IniWriter(IBufferWriter<byte> output, IniWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(output);

        _sink = new Utf8OutputSink(output);
        _options = options;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8IniWriter" /> struct that writes to the supplied stream.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    public Utf8IniWriter(Stream stream)
        : this(stream, IniWriterOptions.Default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8IniWriter" /> struct that writes to the supplied stream using
    /// the supplied options.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    public Utf8IniWriter(Stream stream, IniWriterOptions options)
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
    /// Writes a section header line (<c>[name]</c>).
    /// </summary>
    /// <param name="name">The section name.</param>
    /// <remarks>
    /// A name may hold any other <c>]</c>: the reader ends a section name at the first <c>]</c> that only whitespace or
    /// a comment follows, so <c>foo]bar</c> is written as <c>[foo]bar]</c> and read back unchanged. A <c>#</c> after a
    /// <c>]</c> is refused even though a reader may disallow hash comments, because the writer cannot know the options
    /// its output will be read with. A name beginning with U+FEFF is refused, as a key beginning with it is, even
    /// though the reader would read it back unchanged, so that keys and section names follow one rule wherever they are
    /// written.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> is empty, begins or ends with a space or a tab, contains a carriage return
    /// or a line feed, or holds a <c>]</c> that a <c>;</c> or <c>#</c> follows after optional spaces and tabs, since
    /// the reader would not read it back as this name, or when it begins with U+FEFF.
    /// </exception>
    public void WriteSectionHeader(string name)
    {
        ThrowHelper.ThrowIfNullOrEmpty(name);
        ThrowIfContainsLineBreak(name);
        ThrowIfSurroundedByWhitespace(name);
        ThrowIfStartsWithByteOrderMark(name);
        ThrowIfBracketPrecedesComment(name);

        _sink.WriteRaw("["u8);
        _sink.WriteText(name);
        _sink.WriteRaw("]\n"u8);
    }

    /// <summary>
    /// Writes a key name, followed by the <c>=</c> assignment. Call <see cref="WriteString(string)" /> next to write
    /// the value.
    /// </summary>
    /// <param name="name">The key name.</param>
    /// <remarks>
    /// A key beginning with <c>#</c> is refused even though a reader may disallow hash comments, because the writer
    /// cannot know the options its output will be read with. A key beginning with U+FEFF is refused wherever it is
    /// written, although the reader skips U+FEFF only at the start of a document, where it is a byte order mark, so
    /// that the rule does not depend on position.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> is empty, begins or ends with a space or a tab, contains <c>=</c>, a
    /// carriage return or a line feed, or begins with <c>[</c>, <c>;</c> or <c>#</c>, since the reader would not read
    /// it back as this key, or when it begins with U+FEFF.
    /// </exception>
    public void WritePropertyName(string name)
    {
        ThrowHelper.ThrowIfNullOrEmpty(name);
        ThrowIfContainsLineBreak(name);
        ThrowIfSurroundedByWhitespace(name);
        ThrowIfStartsWithByteOrderMark(name);
        if (name.Contains('=')) throw new ArgumentException(IniResourceStrings.Arg_Invalid_IniKeyDelimiter, nameof(name));
        if (name[0] is '[' or ';' or '#') throw new ArgumentException(IniResourceStrings.Arg_Invalid_IniKeyStart, nameof(name));

        _sink.WriteText(name);
        _sink.WriteRaw("="u8);
    }

    /// <summary>
    /// Writes a string value, followed by a line feed.
    /// </summary>
    /// <param name="value">The value to write.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value" /> contains a carriage return or a line feed, which a <c>key=value</c> line
    /// cannot hold, or begins or ends with a space or a tab, which the reader trims.
    /// </exception>
    public void WriteString(string value)
    {
        ThrowHelper.ThrowIfNull(value);
        ThrowIfContainsLineBreak(value);
        ThrowIfSurroundedByWhitespace(value);

        _sink.WriteText(value);
        _sink.WriteRaw("\n"u8);
    }

    /// <summary>
    /// Writes a comment as one comment line per line of its text, each prefixed with the configured comment character
    /// and followed by a line feed.
    /// </summary>
    /// <param name="text">The comment text, without the leading prefix.</param>
    /// <remarks>
    /// A carriage return, a line feed, or a carriage return followed by a line feed ends a line of the text, as it ends
    /// a line for <see cref="Bodu.Text.Ini.Reader.Utf8IniReader" />, so each line reads back as a comment of its own;
    /// an empty line becomes an empty comment line.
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
    /// Determines whether <see cref="WritePropertyName(string)" /> writes a name rather than refusing it.
    /// </summary>
    /// <param name="name">The name to test.</param>
    /// <returns>
    /// <see langword="true" /> when the name is not empty, holds no carriage return, line feed or <c>=</c>, neither
    /// begins nor ends with a space or a tab, and begins with neither U+FEFF nor <c>[</c>, <c>;</c> or <c>#</c>;
    /// otherwise <see langword="false" />.
    /// </returns>
    internal static bool IsKey(string name) =>
        name.Length > 0
            && !name.AsSpan().ContainsAny('\r', '\n')
            && name[0] is not (' ' or '\t' or '\uFEFF' or '[' or ';' or '#')
            && name[^1] is not (' ' or '\t')
            && !name.Contains('=');

    /// <summary>
    /// Determines whether <see cref="WriteString(string)" /> writes a value rather than refusing it.
    /// </summary>
    /// <param name="value">The value to test, which is not <see langword="null" />.</param>
    /// <returns>
    /// <see langword="true" /> when the value holds no carriage return or line feed and neither begins nor ends with a
    /// space or a tab; otherwise <see langword="false" />.
    /// </returns>
    internal static bool IsWritableValue(string value) =>
        !value.AsSpan().ContainsAny('\r', '\n')
            && (value.Length == 0 || (value[0] is not (' ' or '\t') && value[^1] is not (' ' or '\t')));

    /// <summary>
    /// Determines whether a value is plain ASCII: printable ASCII characters, from a space to <c>~</c>, the first and
    /// the last of which are not a space.
    /// </summary>
    /// <param name="value">The value to test, which is not <see langword="null" />.</param>
    /// <returns>
    /// <see langword="true" /> when the value is plain ASCII, the empty value included, which
    /// <see cref="IsWritableValue(string)" /> accepts and whose UTF-8 is its characters, one byte each; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Printable ASCII holds no line break and no tab, and its only white space is the space, so a plain ASCII value
    /// neither holds a line break nor begins or ends with white space.
    /// </remarks>
    internal static bool IsPlainAscii(string value) =>
        !value.AsSpan().ContainsAnyExceptInRange(' ', '~') && (value.Length == 0 || (value[0] != ' ' && value[^1] != ' '));

    /// <summary>
    /// Writes one <c>key=value</c> line of a key that <see cref="IsKey(string)" /> accepts, from its UTF-8 bytes, and a
    /// value that <see cref="IsPlainAscii(string)" /> accepts, narrowing each character of the value to its byte, as
    /// <see cref="WriteStringEntry(ReadOnlySpan{byte}, string)" /> writes it.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <param name="value">A value <see cref="IsPlainAscii(string)" /> accepts.</param>
    /// <remarks>
    /// The line is the same length as the one <see cref="WriteStringEntry(ReadOnlySpan{byte}, string)" /> writes, since
    /// each character of the value is one byte of UTF-8, so the destination is asked for, and advanced by, the same
    /// number of bytes.
    /// </remarks>
    internal void WriteAsciiEntry(scoped ReadOnlySpan<byte> utf8Name, string value)
    {
        int length = utf8Name.Length + value.Length + 2;
        Span<byte> destination = _sink.GetSpan(length);

        utf8Name.CopyTo(destination);
        destination[utf8Name.Length] = (byte)'=';
        _ = Ascii.FromUtf16(value, destination.Slice(utf8Name.Length + 1, value.Length), out _);
        destination[length - 1] = (byte)'\n';
        _sink.Advance(length);
    }

    /// <summary>
    /// Writes one <c>key=value</c> line of a key that <see cref="IsKey(string)" /> accepts, from its UTF-8 bytes, and a
    /// value that <see cref="IsWritableValue(string)" /> accepts, as <see cref="WritePropertyName(string)" /> and
    /// <see cref="WriteString(string)" /> write them, in one write to the destination.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <param name="value">A value <see cref="IsWritableValue(string)" /> accepts.</param>
    internal void WriteStringEntry(scoped ReadOnlySpan<byte> utf8Name, string value)
    {
        int length = utf8Name.Length + Encoding.UTF8.GetByteCount(value) + 2;
        Span<byte> destination = _sink.GetSpan(length);

        utf8Name.CopyTo(destination);
        destination[utf8Name.Length] = (byte)'=';
        int written = Encoding.UTF8.GetBytes(value, destination[(utf8Name.Length + 1)..]);
        destination[utf8Name.Length + 1 + written] = (byte)'\n';
        _sink.Advance(length);
    }

    /// <summary>
    /// Writes a key that <see cref="IsKey(string)" /> accepts, from its UTF-8 bytes, followed by the <c>=</c>
    /// assignment, as <see cref="WritePropertyName(string)" /> writes it.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    internal void WriteKeyUtf8(scoped ReadOnlySpan<byte> utf8Name)
    {
        Span<byte> destination = _sink.GetSpan(utf8Name.Length + 1);

        utf8Name.CopyTo(destination);
        destination[utf8Name.Length] = (byte)'=';
        _sink.Advance(utf8Name.Length + 1);
    }

    /// <summary>
    /// Writes one <c>key=value</c> line of a key that <see cref="IsKey(string)" /> accepts and a value that
    /// <see cref="WriteString(string)" /> accepts, from their UTF-8 bytes, in one write to the destination.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of a name <see cref="IsKey(string)" /> accepts.</param>
    /// <param name="utf8Value">
    /// The UTF-8 bytes of a value that holds no line break and neither begins nor ends with a space or a tab.
    /// </param>
    internal void WritePlainEntry(scoped ReadOnlySpan<byte> utf8Name, scoped ReadOnlySpan<byte> utf8Value)
    {
        int length = utf8Name.Length + utf8Value.Length + 2;
        Span<byte> destination = _sink.GetSpan(length);

        utf8Name.CopyTo(destination);
        destination[utf8Name.Length] = (byte)'=';
        utf8Value.CopyTo(destination[(utf8Name.Length + 1)..]);
        destination[length - 1] = (byte)'\n';
        _sink.Advance(length);
    }

    /// <summary>
    /// Flushes any buffered bytes and releases the writer.
    /// </summary>
    public void Dispose() => Flush();

    /// <summary>
    /// Throws when a section name holds a <c>]</c> that a <c>;</c> or <c>#</c> follows after optional spaces and tabs,
    /// where <see cref="Bodu.Text.Ini.Reader.Utf8IniReader" /> would end the name.
    /// </summary>
    /// <param name="name">The section name to check.</param>
    /// <param name="paramName">The parameter name reported in the exception; inferred from the call site.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> holds a <c>]</c> that a comment marker follows.
    /// </exception>
    private static void ThrowIfBracketPrecedesComment(string name, [CallerArgumentExpression(nameof(name))] string? paramName = null)
    {
        ReadOnlySpan<char> rest = name;
        int bracket;
        while ((bracket = rest.IndexOf(']')) >= 0)
        {
            rest = rest[(bracket + 1)..];

            // A '#' counts even where the reader disallows hash comments, since the writer cannot know the reader's
            // options.
            ReadOnlySpan<char> next = rest.TrimStart(" \t");
            if (!next.IsEmpty && next[0] is ';' or '#') throw new ArgumentException(IniResourceStrings.Arg_Invalid_IniSectionNameComment, paramName);
        }
    }

    /// <summary>
    /// Throws when text contains a line break, which a single INI line cannot hold.
    /// </summary>
    /// <param name="text">The text to check.</param>
    /// <param name="paramName">The parameter name reported in the exception; inferred from the call site.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="text" /> contains a carriage return or a line feed.
    /// </exception>
    private static void ThrowIfContainsLineBreak(string text, [CallerArgumentExpression(nameof(text))] string? paramName = null)
    {
        if (text.AsSpan().ContainsAny('\r', '\n')) throw new ArgumentException(IniResourceStrings.Arg_Invalid_IniLineBreak, paramName);
    }

    /// <summary>
    /// Throws when text begins or ends with a space or a tab, the whitespace
    /// <see cref="Bodu.Text.Ini.Reader.Utf8IniReader" /> trims from keys, values and section names.
    /// </summary>
    /// <param name="text">The text to check.</param>
    /// <param name="paramName">The parameter name reported in the exception; inferred from the call site.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="text" /> begins or ends with a space or a tab.
    /// </exception>
    private static void ThrowIfSurroundedByWhitespace(string text, [CallerArgumentExpression(nameof(text))] string? paramName = null)
    {
        if (text.Length > 0 && (text[0] is ' ' or '\t' || text[^1] is ' ' or '\t')) throw new ArgumentException(IniResourceStrings.Arg_Invalid_IniSurroundingWhitespace, paramName);
    }

    /// <summary>
    /// Throws when a name begins with U+FEFF, which <see cref="Bodu.Text.Ini.Reader.Utf8IniReader" /> skips as a byte
    /// order mark at the start of a document.
    /// </summary>
    /// <param name="name">The key or section name to check.</param>
    /// <param name="paramName">The parameter name reported in the exception; inferred from the call site.</param>
    /// <remarks>
    /// The reader skips the mark only at the start of a document, but a name beginning with it is refused wherever it
    /// is written, so that the rule does not depend on position.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name" /> begins with U+FEFF.</exception>
    private static void ThrowIfStartsWithByteOrderMark(string name, [CallerArgumentExpression(nameof(name))] string? paramName = null)
    {
        if (name.Length > 0 && name[0] == '\uFEFF') throw new ArgumentException(IniResourceStrings.Arg_Invalid_IniByteOrderMark, paramName);
    }

    /// <summary>
    /// Writes one comment line: the configured comment prefix, the text and a line feed.
    /// </summary>
    /// <param name="line">The text of the line, which holds no line break.</param>
    private void WriteCommentLine(ReadOnlySpan<char> line)
    {
        ReadOnlySpan<char> prefix = [_options.EffectiveCommentPrefix];
        _sink.WriteText(prefix);
        _sink.WriteText(line);
        _sink.WriteRaw("\n"u8);
    }
}
