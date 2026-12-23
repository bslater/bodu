// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTextEncoder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Encodes the text and scalar values of a TOML document as the bytes <see cref="TomlCanonicalWriter" /> writes for
/// them, into a <see cref="TomlWriterBuffer" />: keys bare or basic-quoted, strings basic-quoted and escaped, and every
/// other scalar in its normalized spelling.
/// </summary>
/// <remarks>
/// <para>
/// The serializer's writer renders each value as it is written rather than buffering it in a tree, through these
/// members; the canonical writer renders a buffered tree. The two produce the same bytes for every value: a key is bare
/// when it matches <c>[A-Za-z0-9_-]+</c>, a string escapes <c>"</c>, <c>\</c>, the C0 controls and DEL (the abbreviated
/// escapes where TOML has them, <c>\uXXXX</c> otherwise) and encodes everything else as UTF-8, a float spells
/// <c>nan</c>, <c>inf</c> and <c>-inf</c> and otherwise its shortest round-trippable form with a <c>.0</c> when that
/// has neither a point nor an exponent, and a date or time takes its RFC 3339 form, with the fraction of a second
/// trimmed of trailing zeros.
/// </para>
/// <para>
/// A run of characters that needs neither escaping nor more than one byte is found with a vectorized search and copied
/// in one pass; only the characters after it are encoded one at a time. Text is validated by the writer before it is
/// encoded, so an unpaired surrogate never reaches these members.
/// </para>
/// </remarks>
internal static class TomlTextEncoder
{
    /// <summary>The most bytes a 64-bit integer formats to: a sign and nineteen digits.</summary>
    internal const int MaxIntegerLength = 20;

    /// <summary>The most bytes a float formats to: a round-trippable spelling of up to 24 characters, with room for an appended <c>.0</c>.</summary>
    internal const int MaxFloatLength = 32;

    /// <summary>The most bytes one UTF-16 code unit encodes to in a basic string: the six of a <c>\uXXXX</c> escape.</summary>
    private const int MaxBytesPerChar = 6;

    /// <summary>The number of characters encoded between checks for room in the buffer, so a long string does not reserve its worst case all at once.</summary>
    private const int CharsPerChunk = 1024;

    /// <summary>The number of 100-nanosecond ticks in one second, used to extract the fractional-second portion of a time.</summary>
    private const long TicksPerSecond = 10_000_000L;

    /// <summary>The characters of a bare key.</summary>
    private static readonly SearchValues<char> s_bareKeyChars =
        SearchValues.Create("-0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz");

    /// <summary>The characters a basic string holds as themselves, in one byte: printable ASCII other than <c>"</c> and <c>\</c>.</summary>
    private static readonly SearchValues<char> s_plainChars =
        SearchValues.Create(" !#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]^_`abcdefghijklmnopqrstuvwxyz{|}~");

    /// <summary>The UTF-8 bytes of <see cref="s_plainChars" />.</summary>
    private static readonly SearchValues<byte> s_plainBytes =
        SearchValues.Create(" !#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]^_`abcdefghijklmnopqrstuvwxyz{|}~"u8);

    /// <summary>The UTF-16 surrogates, <c>U+D800</c> to <c>U+DFFF</c>, either half of a pair.</summary>
    private static readonly SearchValues<char> s_surrogates = CreateSurrogates();

    /// <summary>
    /// Gets the uppercase hexadecimal digits of a <c>\uXXXX</c> escape.
    /// </summary>
    /// <value>The digits <c>0</c> to <c>9</c> and <c>A</c> to <c>F</c>, in UTF-8.</value>
    private static ReadOnlySpan<byte> HexDigits => "0123456789ABCDEF"u8;

    /// <summary>
    /// Indicates whether a key is a non-empty bare key composed solely of <c>A-Za-z0-9_-</c>.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="key" /> may be written without quoting; otherwise,
    /// <see langword="false" />.
    /// </returns>
    internal static bool IsBareKey(ReadOnlySpan<char> key) =>
        !key.IsEmpty && !key.ContainsAnyExcept(s_bareKeyChars);

    /// <summary>
    /// Indicates whether text holds a surrogate that is not one half of a pair, which has no UTF-8 encoding.
    /// </summary>
    /// <param name="text">The text to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="text" /> holds an unpaired surrogate; otherwise,
    /// <see langword="false" />.
    /// </returns>
    internal static bool HasUnpairedSurrogate(ReadOnlySpan<char> text)
    {
        // The search values find the range as IndexOfAnyInRange does, but the framework's precompiled code for that
        // generic method boxes its bounds on every call until the method is compiled again, which these do not.
        int index = text.IndexOfAny(s_surrogates);
        if (index < 0)
            return false;

        for (int i = index; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                    return true;

                i++;
                continue;
            }

            if (char.IsLowSurrogate(c))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Encodes a key as the bytes the writer writes for it, once, so it can be written repeatedly without being checked
    /// or encoded again.
    /// </summary>
    /// <param name="key">The key text.</param>
    /// <returns>
    /// The key's bytes, bare or basic-quoted; or <see langword="null" /> when <paramref name="key" /> holds an unpaired
    /// surrogate, which the writer rejects.
    /// </returns>
    internal static byte[]? EncodeKey(string key)
    {
        if (HasUnpairedSurrogate(key))
            return null;

        var buffer = new TomlWriterBuffer();
        WriteKey(buffer, key);
        byte[] encoded = buffer.WrittenSpan.ToArray();
        buffer.Release();
        return encoded;
    }

    /// <summary>
    /// Encodes a string value as the basic string the writer writes for it, once, so it can be written repeatedly
    /// without being checked or encoded again.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>
    /// The basic string's bytes, quotes included; or <see langword="null" /> when <paramref name="value" /> holds an
    /// unpaired surrogate, which the writer rejects.
    /// </returns>
    internal static byte[]? EncodeString(string value)
    {
        if (HasUnpairedSurrogate(value))
            return null;

        var buffer = new TomlWriterBuffer();
        WriteBasicString(buffer, value);
        byte[] encoded = buffer.WrittenSpan.ToArray();
        buffer.Release();
        return encoded;
    }

    /// <summary>
    /// Writes a key, bare when it may be and basic-quoted otherwise.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="key">The key text, holding no unpaired surrogate.</param>
    internal static void WriteKey(TomlWriterBuffer buffer, ReadOnlySpan<char> key)
    {
        if (IsBareKey(key))
            WriteBareKey(buffer, key);
        else
            WriteBasicString(buffer, key);
    }

    /// <summary>
    /// Writes a bare key, as it is.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="key">The key text, a bare key.</param>
    internal static void WriteBareKey(TomlWriterBuffer buffer, ReadOnlySpan<char> key)
    {
        Span<byte> span = buffer.Reserve(key.Length);
        _ = Ascii.FromUtf16(key, span, out int written);
        buffer.Advance(written);
    }

    /// <summary>
    /// Writes text as a basic (double-quoted) TOML string, escaping control and reserved characters and encoding the
    /// rest as UTF-8.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The text, holding no unpaired surrogate.</param>
    internal static void WriteBasicString(TomlWriterBuffer buffer, ReadOnlySpan<char> value) =>
        WriteBasicString(buffer, value, PlainLength(value));

    /// <summary>
    /// Writes text as a basic (double-quoted) TOML string, given the length of its leading run of plain characters.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The text, holding no unpaired surrogate.</param>
    /// <param name="plain">The length of the leading run, from <see cref="PlainLength" />.</param>
    internal static void WriteBasicString(TomlWriterBuffer buffer, ReadOnlySpan<char> value, int plain)
    {
        // The leading run of characters that are themselves in one byte each, which is most or all of most strings,
        // is copied in one pass with the quote that opens the string.
        Span<byte> span = buffer.Reserve(plain + 2);
        span[0] = (byte)'"';
        _ = Ascii.FromUtf16(value[..plain], span[1..], out int written);
        buffer.Advance(written + 1);

        if (plain < value.Length)
            WriteEscapedRest(buffer, value[plain..]);

        buffer.Append((byte)'"');
    }

    /// <summary>
    /// Measures the leading run of characters a basic string holds as themselves, in one byte each: printable ASCII
    /// other than <c>"</c> and <c>\</c>.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The length of the run, which is the length of <paramref name="value" /> when it is all plain.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int PlainLength(ReadOnlySpan<char> value)
    {
        int plain = value.IndexOfAnyExcept(s_plainChars);
        return plain < 0 ? value.Length : plain;
    }

    /// <summary>
    /// Copies bytes, such as an encoded key, to the start of a destination that holds them.
    /// </summary>
    /// <param name="source">The bytes, which do not overlap the destination.</param>
    /// <param name="destination">The destination, at least as long as <paramref name="source" />.</param>
    /// <remarks>
    /// Most keys are a few bytes long, so one of four to sixteen bytes is copied in two overlapping loads and stores
    /// rather than through a call, and any other through the span copy.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CopyShort(byte[] source, Span<byte> destination)
    {
        nuint length = (uint)source.Length;
        if ((uint)destination.Length >= length && length - 4 <= 12)
        {
            ref byte from = ref MemoryMarshal.GetArrayDataReference(source);
            ref byte to = ref MemoryMarshal.GetReference(destination);
            if (length >= 8)
            {
                ulong head = Unsafe.ReadUnaligned<ulong>(ref from);
                ulong tail = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref from, length - 8));
                Unsafe.WriteUnaligned(ref to, head);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, length - 8), tail);
            }
            else
            {
                uint head = Unsafe.ReadUnaligned<uint>(ref from);
                uint tail = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref from, length - 4));
                Unsafe.WriteUnaligned(ref to, head);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, length - 4), tail);
            }

            return;
        }

        source.CopyTo(destination);
    }

    /// <summary>
    /// Indicates whether UTF-8 text is made only of the characters a basic string holds as themselves, in one byte, so
    /// that the text between the quotes is the text itself.
    /// </summary>
    /// <param name="utf8Value">The UTF-8 text.</param>
    /// <returns>
    /// <see langword="true" /> when every byte is printable ASCII other than <c>"</c> and <c>\</c>; otherwise,
    /// <see langword="false" />.
    /// </returns>
    internal static bool IsPlain(ReadOnlySpan<byte> utf8Value) =>
        !utf8Value.ContainsAnyExcept(s_plainBytes);

    /// <summary>
    /// Formats text made only of plain characters as a basic string.
    /// </summary>
    /// <param name="destination">
    /// The destination, with room for two bytes more than <paramref name="value" /> has characters.
    /// </param>
    /// <param name="value">The text, every character of which is plain.</param>
    /// <returns>The number of bytes written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FormatPlainString(Span<byte> destination, ReadOnlySpan<char> value)
    {
        destination[0] = (byte)'"';
        _ = Ascii.FromUtf16(value, destination[1..], out int written);
        destination[written + 1] = (byte)'"';
        return written + 2;
    }

    /// <summary>
    /// Writes a 64-bit integer in decimal.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value.</param>
    internal static void WriteInteger(TomlWriterBuffer buffer, long value)
    {
        Span<byte> span = buffer.Reserve(MaxIntegerLength);
        buffer.Advance(FormatInteger(span, value));
    }

    /// <summary>
    /// Formats a 64-bit integer in decimal.
    /// </summary>
    /// <param name="destination">The destination, with room for <see cref="MaxIntegerLength" /> bytes.</param>
    /// <param name="value">The value.</param>
    /// <returns>The number of bytes written.</returns>
    /// <remarks>
    /// <see cref="Utf8Formatter" /> writes the digits <see cref="long.ToString(IFormatProvider)" /> writes under the
    /// invariant culture, an ASCII hyphen-minus before a negative value, without resolving the culture's number format.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FormatInteger(Span<byte> destination, long value)
    {
        _ = Utf8Formatter.TryFormat(value, destination, out int written);
        return written;
    }

    /// <summary>
    /// Writes a double as a TOML float: <c>nan</c>, <c>inf</c> or <c>-inf</c>, or its shortest round-trippable spelling
    /// with a fractional point or exponent.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value.</param>
    internal static void WriteFloat(TomlWriterBuffer buffer, double value)
    {
        Span<byte> span = buffer.Reserve(MaxFloatLength);
        buffer.Advance(FormatFloat(span, value));
    }

    /// <summary>
    /// Formats a double as a TOML float: <c>nan</c>, <c>inf</c> or <c>-inf</c>, or its shortest round-trippable
    /// spelling with a fractional point or exponent.
    /// </summary>
    /// <param name="destination">The destination, with room for <see cref="MaxFloatLength" /> bytes.</param>
    /// <param name="value">The value.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatFloat(Span<byte> destination, double value)
    {
        if (double.IsNaN(value))
        {
            "nan"u8.CopyTo(destination);
            return 3;
        }

        if (double.IsPositiveInfinity(value))
        {
            "inf"u8.CopyTo(destination);
            return 3;
        }

        if (double.IsNegativeInfinity(value))
        {
            "-inf"u8.CopyTo(destination);
            return 4;
        }

        _ = value.TryFormat(destination, out int written, "R", CultureInfo.InvariantCulture);

        // A spelling with neither a point nor an exponent would read back as an integer, so it gains a fraction.
        if (destination[..written].IndexOfAny((byte)'.', (byte)'e', (byte)'E') < 0)
        {
            destination[written++] = (byte)'.';
            destination[written++] = (byte)'0';
        }

        return written;
    }

    /// <summary>
    /// Writes a Boolean as <c>true</c> or <c>false</c>.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value.</param>
    internal static void WriteBoolean(TomlWriterBuffer buffer, bool value) =>
        buffer.Append(value ? "true"u8 : "false"u8);

    /// <summary>
    /// Formats a Boolean as <c>true</c> or <c>false</c>.
    /// </summary>
    /// <param name="destination">The destination, with room for five bytes.</param>
    /// <param name="value">The value.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatBoolean(Span<byte> destination, bool value)
    {
        ReadOnlySpan<byte> text = value ? "true"u8 : "false"u8;
        text.CopyTo(destination);
        return text.Length;
    }

    /// <summary>
    /// Writes an offset date-time in RFC 3339 form, using <c>Z</c> for a zero offset.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value.</param>
    /// <remarks>
    /// The date and time of day are the sortable standard format, <c>yyyy'-'MM'-'dd'T'HH':'mm':'ss</c>, which the
    /// framework writes without parsing a custom pattern; the offset is written digit by digit, as the <c>hh':'mm</c>
    /// pattern writes the whole minutes an offset always holds.
    /// </remarks>
    internal static void WriteOffsetDateTime(TomlWriterBuffer buffer, DateTimeOffset value)
    {
        Span<byte> span = buffer.Reserve(40);
        _ = value.TryFormat(span, out int written, "s", CultureInfo.InvariantCulture);
        written += WriteFraction(span[written..], value.Ticks);

        int minutes = (int)(value.Offset.Ticks / TimeSpan.TicksPerMinute);
        if (minutes == 0)
        {
            span[written++] = (byte)'Z';
        }
        else
        {
            span[written] = minutes < 0 ? (byte)'-' : (byte)'+';
            minutes = Math.Abs(minutes);
            WriteTwoDigits(span[(written + 1)..], minutes / 60);
            span[written + 3] = (byte)':';
            WriteTwoDigits(span[(written + 4)..], minutes % 60);
            written += 6;
        }

        buffer.Advance(written);
    }

    /// <summary>
    /// Writes a local date-time in RFC 3339 form, without any offset.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value, whose kind the TOML form does not carry.</param>
    /// <remarks>
    /// The sortable standard format, <c>yyyy'-'MM'-'dd'T'HH':'mm':'ss</c>, writes neither a kind nor an offset, and the
    /// framework writes it without parsing a custom pattern.
    /// </remarks>
    internal static void WriteLocalDateTime(TomlWriterBuffer buffer, DateTime value)
    {
        Span<byte> span = buffer.Reserve(32);
        _ = value.TryFormat(span, out int written, "s", CultureInfo.InvariantCulture);
        written += WriteFraction(span[written..], value.Ticks);
        buffer.Advance(written);
    }

    /// <summary>
    /// Writes a local date in RFC 3339 form, <c>yyyy-MM-dd</c>, digit by digit.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value.</param>
    internal static void WriteLocalDate(TomlWriterBuffer buffer, DateOnly value)
    {
        Span<byte> span = buffer.Reserve(10);
        value.Deconstruct(out int year, out int month, out int day);
        WriteTwoDigits(span, year / 100);
        WriteTwoDigits(span[2..], year % 100);
        span[4] = (byte)'-';
        WriteTwoDigits(span[5..], month);
        span[7] = (byte)'-';
        WriteTwoDigits(span[8..], day);
        buffer.Advance(10);
    }

    /// <summary>
    /// Writes a local time in RFC 3339 form, <c>HH:mm:ss</c> and the fraction of a second, digit by digit.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The value.</param>
    internal static void WriteLocalTime(TomlWriterBuffer buffer, TimeOnly value)
    {
        Span<byte> span = buffer.Reserve(24);
        long ticks = value.Ticks;
        WriteTwoDigits(span, (int)(ticks / TimeSpan.TicksPerHour));
        span[2] = (byte)':';
        WriteTwoDigits(span[3..], (int)((ticks / TimeSpan.TicksPerMinute) % 60));
        span[5] = (byte)':';
        WriteTwoDigits(span[6..], (int)((ticks / TimeSpan.TicksPerSecond) % 60));
        buffer.Advance(8 + WriteFraction(span[8..], ticks));
    }

    /// <summary>
    /// Writes the fractional-second portion of a tick count, the seven digits of the <c>D7</c> format trimmed of
    /// trailing zeros, or nothing when there is none.
    /// </summary>
    /// <param name="span">The destination, with room for eight bytes.</param>
    /// <param name="ticks">The tick count, not negative.</param>
    /// <returns>The number of bytes written.</returns>
    private static int WriteFraction(Span<byte> span, long ticks)
    {
        int fraction = (int)(ticks % TicksPerSecond);
        if (fraction == 0)
            return 0;

        int length = 7;
        while (fraction % 10 == 0)
        {
            fraction /= 10;
            length--;
        }

        span[0] = (byte)'.';
        for (int i = length; i > 0; i--)
        {
            span[i] = (byte)('0' + (fraction % 10));
            fraction /= 10;
        }

        return length + 1;
    }

    /// <summary>
    /// Writes a number from 0 to 99 as two decimal digits.
    /// </summary>
    /// <param name="span">The destination, with room for two bytes.</param>
    /// <param name="value">The number.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteTwoDigits(Span<byte> span, int value)
    {
        span[1] = (byte)('0' + (value % 10));
        span[0] = (byte)('0' + (value / 10));
    }

    /// <summary>
    /// Creates the search values of the surrogate range.
    /// </summary>
    /// <returns>The search values of every character from <c>U+D800</c> to <c>U+DFFF</c>.</returns>
    private static SearchValues<char> CreateSurrogates()
    {
        var surrogates = new char[0xE000 - 0xD800];
        for (int i = 0; i < surrogates.Length; i++)
            surrogates[i] = (char)(0xD800 + i);

        return SearchValues.Create(surrogates);
    }

    /// <summary>
    /// Writes the characters of a basic string after its leading run of plain characters, escaping the ones that need
    /// it and encoding the rest as UTF-8, a chunk at a time.
    /// </summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="value">The characters, which begin with one that is not plain.</param>
    private static void WriteEscapedRest(TomlWriterBuffer buffer, ReadOnlySpan<char> value)
    {
        int i = 0;
        while (i < value.Length)
        {
            // A chunk never ends between the halves of a surrogate pair, so each pair is encoded whole.
            int end = Math.Min(value.Length, i + CharsPerChunk);
            if (end < value.Length && char.IsHighSurrogate(value[end - 1]))
                end++;

            Span<byte> span = buffer.Reserve((end - i) * MaxBytesPerChar);
            int written = 0;
            for (; i < end; i++)
            {
                char c = value[i];
                if (c < 0x80)
                {
                    written += WriteAscii(span[written..], c);
                }
                else if (char.IsHighSurrogate(c))
                {
                    written += new Rune(c, value[++i]).EncodeToUtf8(span[written..]);
                }
                else
                {
                    written += new Rune(c).EncodeToUtf8(span[written..]);
                }
            }

            buffer.Advance(written);
        }
    }

    /// <summary>
    /// Writes one ASCII character of a basic string: itself, or its escape.
    /// </summary>
    /// <param name="span">The destination, with room for six bytes.</param>
    /// <param name="c">The character, below U+0080.</param>
    /// <returns>The number of bytes written.</returns>
    private static int WriteAscii(Span<byte> span, char c)
    {
        switch (c)
        {
            case '"':
                span[0] = (byte)'\\';
                span[1] = (byte)'"';
                return 2;
            case '\\':
                span[0] = (byte)'\\';
                span[1] = (byte)'\\';
                return 2;
            case '\b':
                span[0] = (byte)'\\';
                span[1] = (byte)'b';
                return 2;
            case '\t':
                span[0] = (byte)'\\';
                span[1] = (byte)'t';
                return 2;
            case '\n':
                span[0] = (byte)'\\';
                span[1] = (byte)'n';
                return 2;
            case '\f':
                span[0] = (byte)'\\';
                span[1] = (byte)'f';
                return 2;
            case '\r':
                span[0] = (byte)'\\';
                span[1] = (byte)'r';
                return 2;
            default:
                if (c < 0x20 || c == 0x7F)
                {
                    span[0] = (byte)'\\';
                    span[1] = (byte)'u';
                    span[2] = (byte)'0';
                    span[3] = (byte)'0';
                    span[4] = HexDigits[c >> 4];
                    span[5] = HexDigits[c & 0xF];
                    return 6;
                }

                span[0] = (byte)c;
                return 1;
        }
    }
}
