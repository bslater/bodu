// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.Scalars.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml.Writer;

// How a string is presented: plain when no reader would take it for anything else, double-quoted and escaped otherwise.
public ref partial struct Utf8YamlWriter
{
    /// <summary>The characters whose presence a plain scalar must be checked around: the C0 and C1 controls and DEL, which force quoting, a colon, which does so when a space or the end follows it, and a number sign, which does so after a space.</summary>
    private static readonly SearchValues<char> s_plainBreakers = SearchValues.Create(BuildPlainBreakers());

    /// <summary>The characters a double-quoted scalar escapes: the quote, the backslash, and the C0 and C1 controls and DEL.</summary>
    private static readonly SearchValues<char> s_quotedEscapes = SearchValues.Create(BuildQuotedEscapes());

    /// <summary>The high and low surrogates, U+D800 to U+DFFF, the characters a string is searched for before its pairs are checked.</summary>
    private static readonly SearchValues<char> s_surrogates = SearchValues.Create(BuildSurrogates());

    /// <summary>The printable ASCII characters, U+0020 to U+007E: a string of only these holds no surrogate and no control character, so only a colon or a number sign of the characters <see cref="s_plainBreakers" /> holds can be among them.</summary>
    private static readonly SearchValues<char> s_printableAscii = SearchValues.Create(BuildPrintableAscii());

    /// <summary>The printable ASCII characters other than the colon and the number sign: a string of only these holds none of the characters <see cref="s_plainBreakers" /> holds.</summary>
    private static readonly SearchValues<char> s_plainAscii = SearchValues.Create(BuildPrintableAscii().Replace(":", string.Empty, StringComparison.Ordinal).Replace("#", string.Empty, StringComparison.Ordinal));

    /// <summary>The bytes of <see cref="s_plainAscii" />, in which a word given as UTF-8 is searched.</summary>
    private static readonly SearchValues<byte> s_plainAsciiUtf8 = SearchValues.Create(Encoding.ASCII.GetBytes(BuildPrintableAscii().Replace(":", string.Empty, StringComparison.Ordinal).Replace("#", string.Empty, StringComparison.Ordinal)));

    /// <summary>The characters of every integer and floating-point form of either schema: the digits, the signs, the decimal point, the digit-group separator, the hexadecimal digits in both cases, the letters of the radix prefixes, and those of the infinity and not-a-number spellings.</summary>
    private static readonly SearchValues<char> s_numericFormCharacters = SearchValues.Create("0123456789+-._abcdefABCDEFxoinIN");

    /// <summary>
    /// Attempts to format a string as the scalar <see cref="WriteString(string)" /> writes it as, so that a caller that
    /// writes the same string many times can format it once.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="scalar">
    /// When this method returns <see langword="true" />, the scalar literal: the string itself when it is safe to write
    /// plain, or its double-quoted, escaped form; otherwise, <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> holds no unpaired surrogate; otherwise,
    /// <see langword="false" />, when <see cref="WriteString(string)" /> rejects the string.
    /// </returns>
    /// <remarks>
    /// The form depends on the string alone, never on where it is written, so
    /// <see cref="WriteFormattedString(string)" /> writes the scalar exactly as <see cref="WriteString(string)" />
    /// writes the string it came from.
    /// </remarks>
    internal static bool TryFormatStringScalar(string value, [NotNullWhen(true)] out string? scalar)
    {
        if (!TryClassify(value, out bool plain, out _))
        {
            scalar = null;
            return false;
        }

        scalar = plain ? value : DoubleQuote(value);
        return true;
    }

    /// <summary>
    /// Determines whether a formatted key holds at most the characters an implicit key may hold.
    /// </summary>
    /// <param name="key">The formatted key, quotes included.</param>
    /// <returns>
    /// <see langword="true" /> when the key has at most <see cref="YamlLimits.MaxImplicitKeyLength" /> characters;
    /// otherwise <see langword="false" />.
    /// </returns>
    private static bool FitsImplicitKey(string key) =>
        key.Length <= YamlLimits.MaxImplicitKeyLength || FitsImplicitKeyByCharacters(key);

    /// <summary>
    /// Determines whether a formatted key longer than the limit in UTF-16 code units holds at most the characters an
    /// implicit key may hold.
    /// </summary>
    /// <param name="key">The formatted key, quotes included.</param>
    /// <returns>
    /// <see langword="true" /> when the key has at most <see cref="YamlLimits.MaxImplicitKeyLength" /> characters;
    /// otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A character outside the Basic Multilingual Plane takes two UTF-16 code units, so a key of at most the limit in
    /// code units is within it, and a longer one is counted by characters.
    /// </remarks>
    private static bool FitsImplicitKeyByCharacters(string key)
    {
        int characters = 0;
        foreach (char c in key)
        {
            if (!char.IsLowSurrogate(c))
                characters++;
        }

        return characters <= YamlLimits.MaxImplicitKeyLength;
    }

    /// <summary>
    /// Formats a mapping key as a plain scalar when unambiguous, or as a double-quoted scalar otherwise.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <returns>The scalar literal to emit.</returns>
    /// <exception cref="ArgumentException"><paramref name="name" /> contains an unpaired surrogate.</exception>
    private static string FormatKey(string name)
    {
        if (!TryClassify(name, out bool plain, out _))
            ThrowUnpairedSurrogate(nameof(name));

        return plain ? name : DoubleQuote(name);
    }

    /// <summary>
    /// Determines whether a text given as its UTF-8 bytes is a word, which is written plain wherever it stands:
    /// printable ASCII without a colon or a number sign, which begins with a letter, does not end with a space, and
    /// spells no null or Boolean value.
    /// </summary>
    /// <param name="utf8">The UTF-8 bytes of the text.</param>
    /// <returns>
    /// <see langword="true" /> when <see cref="IsPlainSafePrintableAscii" /> accepts the text's characters without more
    /// being asked of them; <see langword="false" /> when the characters must be classified to tell.
    /// </returns>
    private static bool IsPlainWord(scoped ReadOnlySpan<byte> utf8) =>
        !utf8.IsEmpty
        && (uint)((utf8[0] | 0x20) - 'a') <= 'z' - 'a'
        && utf8[^1] != (byte)' '
        && utf8.IndexOfAnyExcept(s_plainAsciiUtf8) < 0
        && (utf8.Length > 5 || !IsNullOrBooleanSpellingInAnyCase(utf8));

    /// <summary>
    /// Determines whether a text of at most five bytes is, in any mixture of cases, one of the spellings
    /// <see cref="IsNullOrBooleanSpelling" /> recognizes in three.
    /// </summary>
    /// <param name="utf8">The ASCII bytes of the text.</param>
    /// <returns><see langword="true" /> when the text may be such a spelling.</returns>
    private static bool IsNullOrBooleanSpellingInAnyCase(scoped ReadOnlySpan<byte> utf8) =>
        utf8.Length switch
        {
            1 => (utf8[0] | 0x20) is 'y' or 'n',
            2 => Ascii.EqualsIgnoreCase(utf8, "no"u8) || Ascii.EqualsIgnoreCase(utf8, "on"u8),
            3 => Ascii.EqualsIgnoreCase(utf8, "yes"u8) || Ascii.EqualsIgnoreCase(utf8, "off"u8),
            4 => Ascii.EqualsIgnoreCase(utf8, "null"u8) || Ascii.EqualsIgnoreCase(utf8, "true"u8),
            _ => Ascii.EqualsIgnoreCase(utf8, "false"u8),
        };

    /// <summary>
    /// Determines whether a string can be written, and whether it is written plain or double-quoted.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="plain">
    /// When this method returns <see langword="true" />, whether the string is written as a plain scalar rather than a
    /// double-quoted one.
    /// </param>
    /// <param name="printableAscii">
    /// When this method returns <see langword="true" />, whether every character of the string is printable ASCII, so
    /// that each is one byte of UTF-8.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the string holds no unpaired surrogate; otherwise <see langword="false" />, when
    /// the string cannot be encoded as valid UTF-8.
    /// </returns>
    /// <remarks>
    /// Most strings are printable ASCII without a colon or a number sign, which one vectorized search establishes: such
    /// a string holds no surrogate and none of the characters that rule out a plain scalar wherever they are, so it is
    /// decided by <see cref="IsPlainSafePrintableAscii" /> without searching for them. A printable ASCII string that
    /// holds a colon or a number sign is decided the same way, once the rest of it has been searched, and is searched
    /// for the two where they rule a plain scalar out. Any other string is checked for an unpaired surrogate and
    /// decided by <see cref="IsPlainSafe" />, which gives the same answer for a printable ASCII string.
    /// </remarks>
    private static bool TryClassify(scoped ReadOnlySpan<char> value, out bool plain, out bool printableAscii) =>
        TryClassify(value, value.IndexOfAnyExcept(s_plainAscii), out plain, out printableAscii);

    /// <summary>
    /// Determines whether a string can be written, and whether it is written plain or double-quoted, as
    /// <see cref="TryClassify(ReadOnlySpan{char}, out bool, out bool)" /> determines it, given where its first
    /// character that is not printable ASCII, or is a colon or a number sign, stands.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="stop">
    /// The index of the first character of <paramref name="value" /> outside <see cref="s_plainAscii" />, or a negative
    /// number when there is none.
    /// </param>
    /// <param name="plain">
    /// When this method returns <see langword="true" />, whether the string is written as a plain scalar rather than a
    /// double-quoted one.
    /// </param>
    /// <param name="printableAscii">
    /// When this method returns <see langword="true" />, whether every character of the string is printable ASCII, so
    /// that each is one byte of UTF-8.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the string holds no unpaired surrogate; otherwise <see langword="false" />, when
    /// the string cannot be encoded as valid UTF-8.
    /// </returns>
    private static bool TryClassify(scoped ReadOnlySpan<char> value, int stop, out bool plain, out bool printableAscii)
    {
        // The search stopped at the first character that is not printable ASCII or is a colon or a number sign, which
        // only a string holding one needs searched for again.
        if (stop < 0)
        {
            plain = IsPlainSafePrintableAscii(value, hasColonOrNumberSign: false);
            printableAscii = true;
            return true;
        }

        if (value[stop] is ':' or '#' && value[(stop + 1)..].IndexOfAnyExcept(s_printableAscii) < 0)
        {
            plain = IsPlainSafePrintableAscii(value, hasColonOrNumberSign: true);
            printableAscii = true;
            return true;
        }

        printableAscii = false;
        if (HasUnpairedSurrogate(value))
        {
            plain = false;
            return false;
        }

        plain = IsPlainSafe(value);
        return true;
    }

    /// <summary>
    /// Throws the exception that reports a string holding an unpaired surrogate, which could not be encoded as valid
    /// UTF-8.
    /// </summary>
    /// <param name="paramName">The name of the public parameter that held the string.</param>
    /// <exception cref="ArgumentException">Always.</exception>
    [DoesNotReturn]
    private static void ThrowUnpairedSurrogate(string paramName) =>
        throw new ArgumentException(YamlResourceStrings.Arg_Invalid_YamlUnpairedSurrogate, paramName);

    /// <summary>
    /// Determines whether a string contains an unpaired surrogate, which could not be encoded as valid UTF-8.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> holds a high surrogate not followed by a low surrogate,
    /// or a low surrogate not preceded by a high one; otherwise, <see langword="false" />.
    /// </returns>
    private static bool HasUnpairedSurrogate(scoped ReadOnlySpan<char> value)
    {
        // Most strings hold no surrogate at all, which one vectorized search establishes; the pairs are walked from
        // the first surrogate on. The search goes through search values rather than the generic range search, whose
        // unoptimized code for characters, which runs until the method is recompiled, boxes its bounds on every call.
        int start = value.IndexOfAny(s_surrogates);
        if (start < 0)
            return false;

        for (int i = start; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    return true;

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a string can be emitted as a plain scalar without changing its meaning.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns><see langword="true" /> when plain emission is safe.</returns>
    private static bool IsPlainSafe(scoped ReadOnlySpan<char> value)
    {
        if (value.Length == 0)
            return false;

        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
            return false;

        // A scalar that is, or begins with, a document marker (the marker optionally followed by content after a
        // space) would be misread as that marker when emitted plain at the start of a line.
        if (value is "---" or "..."
            || value.StartsWith("--- ", StringComparison.Ordinal)
            || value.StartsWith("... ", StringComparison.Ordinal))
        {
            return false;
        }

        char first = value[0];
        if (first is '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#' or '&' or '*'
            or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`' or ' ')
        {
            return false;
        }

        // Non-printable characters (C0 controls, DEL, and C1 controls) force quoting so they can be escaped, as does a
        // colon before a space or at the end, and a number sign after a space.
        if (HasPlainBreaker(value))
            return false;

        // Written plain, the merge key would read back as a merge rather than as the string, as a key or a value alike,
        // and a YAML 1.1 reader takes a sexagesimal form such as 1:30 for a number, though Bodu's reader does not.
        if (value is "<<" || IsSexagesimal(value))
            return false;

        // A plain scalar that would resolve to a non-string type under either specification version must be quoted to
        // preserve its string value (019 is an integer under YAML 1.2 only, yes a boolean under YAML 1.1 only).
        return ResolvesAsString(value);
    }

    /// <summary>
    /// Determines whether a string of printable ASCII characters can be emitted as a plain scalar without changing its
    /// meaning, as <see cref="IsPlainSafe" /> determines it.
    /// </summary>
    /// <param name="value">The string value, every character of which is in the range U+0020 to U+007E.</param>
    /// <param name="hasColonOrNumberSign">Whether the string holds a colon or a number sign.</param>
    /// <returns><see langword="true" /> when plain emission is safe.</returns>
    /// <remarks>
    /// Of the printable ASCII characters only the space is white space, so only a space at either end is; a string that
    /// is, or begins with, the document start marker begins with a hyphen, which the indicators rule out; and of the
    /// characters <see cref="HasPlainBreaker" /> searches for, only a colon and a number sign can be present, so the
    /// string is searched for them only when it holds one. The remaining tests are those of <see cref="IsPlainSafe" />.
    /// </remarks>
    private static bool IsPlainSafePrintableAscii(scoped ReadOnlySpan<char> value, bool hasColonOrNumberSign)
    {
        if (value.Length == 0)
            return false;

        char first = value[0];
        if (first is '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#' or '&' or '*'
            or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`' or ' ')
        {
            return false;
        }

        if (value[^1] == ' ')
            return false;

        if (first == '.' && (value is "..." || value.StartsWith("... ", StringComparison.Ordinal)))
            return false;

        if (hasColonOrNumberSign && HasPlainBreaker(value))
            return false;

        if (value is "<<" || IsSexagesimal(value))
            return false;

        return ResolvesAsString(value);
    }

    /// <summary>
    /// Determines whether a string holds a character that rules out a plain scalar: a C0 or C1 control or DEL, a colon
    /// followed by a space or ending the string, or a number sign after a space.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns><see langword="true" /> when the string must be quoted for one of those characters.</returns>
    private static bool HasPlainBreaker(ReadOnlySpan<char> value)
    {
        int offset = 0;
        while (true)
        {
            int found = value[offset..].IndexOfAny(s_plainBreakers);
            if (found < 0)
                return false;

            int i = offset + found;
            char c = value[i];
            if (c == ':')
            {
                if (i == value.Length - 1 || value[i + 1] == ' ')
                    return true;
            }
            else if (c == '#')
            {
                if (i > 0 && value[i - 1] == ' ')
                    return true;
            }
            else
            {
                return true;
            }

            offset = i + 1;
        }
    }

    /// <summary>
    /// Determines whether a plain scalar resolves to a string under both the YAML 1.2 core schema and the YAML 1.1
    /// schema.
    /// </summary>
    /// <param name="value">The scalar's text, which is not empty.</param>
    /// <returns><see langword="true" /> when neither schema reads the scalar as another value.</returns>
    /// <remarks>
    /// Only a scalar that is a null or boolean spelling, or whose first character is a digit, a sign or a decimal
    /// point, resolves to another value under either schema, as <see cref="YamlScalarResolver.Resolve" /> resolves
    /// them; any other scalar is decided by its first character, and a spelling by its text, without encoding it, while
    /// a numeric candidate is resolved as the reader resolves it.
    /// </remarks>
    private static bool ResolvesAsString(scoped ReadOnlySpan<char> value) =>
        value[0] switch
        {
            (>= '0' and <= '9') or '+' or '-' or '.' => ResolvesAsStringUnderBothSchemas(value),
            '~' => value.Length != 1,
            'n' or 'N' or 't' or 'T' or 'f' or 'F' or 'y' or 'Y' or 'o' or 'O' => !IsNullOrBooleanSpelling(value),
            _ => true,
        };

    /// <summary>
    /// Determines whether a string is one of the null or boolean spellings of either schema that begin with a letter:
    /// <c>null</c>, <c>true</c> and <c>false</c> in their three cases, and YAML 1.1's <c>yes</c>, <c>no</c>, <c>on</c>,
    /// <c>off</c>, <c>y</c> and <c>n</c>.
    /// </summary>
    /// <param name="value">The scalar's text.</param>
    /// <returns><see langword="true" /> when the text is such a spelling.</returns>
    private static bool IsNullOrBooleanSpelling(scoped ReadOnlySpan<char> value) =>
        value is "null" or "Null" or "NULL"
            or "true" or "True" or "TRUE" or "false" or "False" or "FALSE"
            or "yes" or "Yes" or "YES" or "on" or "On" or "ON" or "y" or "Y"
            or "no" or "No" or "NO" or "off" or "Off" or "OFF" or "n" or "N";

    /// <summary>
    /// Resolves a plain scalar that begins with a digit, a sign or a decimal point under both schemas, as the reader
    /// would read it.
    /// </summary>
    /// <param name="value">The scalar's text.</param>
    /// <returns><see langword="true" /> when both schemas resolve the scalar to a string.</returns>
    /// <remarks>
    /// <para>
    /// Every integer and floating-point form of either schema, as <see cref="YamlScalarResolver.Resolve" /> reads it,
    /// is spelled with the characters <see cref="s_numericFormCharacters" /> holds, and no null or Boolean spelling
    /// begins with a digit, a sign or a decimal point, so a scalar holding any other character, such as a date and time
    /// with its <c>T</c> and colons, resolves to a string under both without being resolved.
    /// </para>
    /// <para>
    /// No such form holds more than one decimal point either, so a dotted text such as a network address or a version,
    /// <c>10.0.0.1</c> or <c>1.2.3</c>, is a string under both as well.
    /// </para>
    /// <para>
    /// Any other scalar is resolved through the reader's resolver, which reads UTF-8, so the text is transcoded into a
    /// stack or rented buffer instead of a byte array per scalar.
    /// </para>
    /// </remarks>
    private static bool ResolvesAsStringUnderBothSchemas(scoped ReadOnlySpan<char> value)
    {
        if (value.IndexOfAnyExcept(s_numericFormCharacters) >= 0)
            return true;

        int point = value.IndexOf('.');
        if (point >= 0 && value[(point + 1)..].Contains('.'))
            return true;

        int count = Encoding.UTF8.GetByteCount(value);
        byte[]? rented = count > 256 ? ArrayPool<byte>.Shared.Rent(count) : null;
        Span<byte> bytes = rented is null ? stackalloc byte[256] : rented;
        int written = Encoding.UTF8.GetBytes(value, bytes);
        bool plain = YamlScalarResolver.Resolve(bytes[..written], YamlSpecVersion.V1_1, out _) == YamlValueKind.String
            && YamlScalarResolver.Resolve(bytes[..written], YamlSpecVersion.V1_2, out _) == YamlValueKind.String;

        if (rented is not null)
            ArrayPool<byte>.Shared.Return(rented);

        return plain;
    }

    /// <summary>
    /// Determines whether a string has the form of a YAML 1.1 base-60 (sexagesimal) integer or float, such as
    /// <c>1:30</c> or <c>190:20:30.15</c>, which a YAML 1.1 reader reads as a number.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>
    /// <see langword="true" /> when the string matches <c>[-+]?[0-9][0-9_]*(:[0-5]?[0-9])+(\.[0-9_]*)?</c>; otherwise
    /// <see langword="false" />.
    /// </returns>
    private static bool IsSexagesimal(scoped ReadOnlySpan<char> value)
    {
        int i = 0;
        if (i < value.Length && value[i] is '+' or '-')
            i++;

        if (i >= value.Length || !char.IsAsciiDigit(value[i]))
            return false;

        while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '_'))
            i++;

        // Each base-60 group is one digit, or two whose first is at most 5.
        int groups = 0;
        while (i < value.Length && value[i] == ':')
        {
            int start = ++i;
            while (i < value.Length && i - start < 2 && char.IsAsciiDigit(value[i]))
                i++;

            if (i == start || (i - start == 2 && value[start] > '5'))
                return false;

            groups++;
        }

        if (groups == 0)
            return false;

        if (i < value.Length && value[i] == '.')
        {
            i++;
            while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '_'))
                i++;
        }

        return i == value.Length;
    }

    /// <summary>
    /// Produces a double-quoted scalar literal with the necessary escapes.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>The quoted literal.</returns>
    private static string DoubleQuote(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\r': sb.Append("\\r"); break;
                case '\0': sb.Append("\\0"); break;
                default:
                    if (c < 0x20 || (c >= 0x7F && c <= 0x9F))
                        sb.Append("\\x").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                    else
                        sb.Append(c);

                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    /// <summary>
    /// Writes the content of a double-quoted scalar - the characters between its quotes, escaped as
    /// <see cref="DoubleQuote(string)" /> escapes them - as UTF-8, straight into a span.
    /// </summary>
    /// <param name="value">
    /// The characters, holding no unpaired surrogate and no surrogate pair split at either end.
    /// </param>
    /// <param name="destination">The span, at least four bytes per character long.</param>
    /// <returns>The number of bytes written.</returns>
    /// <remarks>
    /// The runs between the characters that need an escape are encoded whole; an escaped character is a quote, a
    /// backslash, or a control, never a surrogate, so no run splits a surrogate pair.
    /// </remarks>
    private static int WriteQuotedContent(ReadOnlySpan<char> value, Span<byte> destination)
    {
        int written = 0;
        while (true)
        {
            int found = value.IndexOfAny(s_quotedEscapes);
            ReadOnlySpan<char> run = found < 0 ? value : value[..found];
            written += Encoding.UTF8.GetBytes(run, destination[written..]);
            if (found < 0)
                return written;

            char c = value[found];
            destination[written++] = (byte)'\\';
            switch (c)
            {
                case '"': destination[written++] = (byte)'"'; break;
                case '\\': destination[written++] = (byte)'\\'; break;
                case '\n': destination[written++] = (byte)'n'; break;
                case '\t': destination[written++] = (byte)'t'; break;
                case '\r': destination[written++] = (byte)'r'; break;
                case '\0': destination[written++] = (byte)'0'; break;
                default:
                    destination[written++] = (byte)'x';
                    destination[written++] = (byte)"0123456789abcdef"[c >> 4];
                    destination[written++] = (byte)"0123456789abcdef"[c & 0xF];
                    break;
            }

            value = value[(found + 1)..];
        }
    }

    /// <summary>
    /// Formats a double in YAML canonical form, including the infinity and not-a-number spellings, as UTF-8.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="destination">The span, at least <see cref="MaxDoubleLength" /> bytes long.</param>
    /// <returns>The number of bytes written.</returns>
    private static int FormatDouble(double value, Span<byte> destination)
    {
        ReadOnlySpan<byte> special = double.IsNaN(value) ? ".nan"u8
            : double.IsPositiveInfinity(value) ? ".inf"u8
            : double.IsNegativeInfinity(value) ? "-.inf"u8
            : default;
        if (!special.IsEmpty)
        {
            special.CopyTo(destination);
            return special.Length;
        }

        // A whole-valued double formats without a decimal point ("1"), which the scalar resolver would reclassify as
        // an integer on read; append ".0" so the scalar round-trips as a float.
        _ = value.TryFormat(destination, out int written, "R", CultureInfo.InvariantCulture);
        if (destination[..written].IndexOfAny((byte)'.', (byte)'e', (byte)'E') >= 0)
            return written;

        ".0"u8.CopyTo(destination[written..]);
        return written + 2;
    }

    /// <summary>
    /// Builds the characters <see cref="s_plainBreakers" /> searches for.
    /// </summary>
    /// <returns>The characters.</returns>
    private static string BuildPlainBreakers()
    {
        var characters = new StringBuilder();
        for (char c = '\0'; c < ' '; c++)
            characters.Append(c);

        for (char c = '\x7F'; c <= '\x9F'; c++)
            characters.Append(c);

        return characters.Append(':').Append('#').ToString();
    }

    /// <summary>
    /// Builds the characters <see cref="s_surrogates" /> searches for.
    /// </summary>
    /// <returns>The characters.</returns>
    private static string BuildSurrogates()
    {
        var characters = new StringBuilder(0xE000 - 0xD800);
        for (int c = 0xD800; c < 0xE000; c++)
            characters.Append((char)c);

        return characters.ToString();
    }

    /// <summary>
    /// Builds the characters <see cref="s_printableAscii" /> holds.
    /// </summary>
    /// <returns>The characters.</returns>
    private static string BuildPrintableAscii()
    {
        var characters = new StringBuilder(0x7F - 0x20);
        for (char c = ' '; c < '\x7F'; c++)
            characters.Append(c);

        return characters.ToString();
    }

    /// <summary>
    /// Builds the characters <see cref="s_quotedEscapes" /> searches for.
    /// </summary>
    /// <returns>The characters.</returns>
    private static string BuildQuotedEscapes()
    {
        var characters = new StringBuilder("\"\\");
        for (char c = '\0'; c < ' '; c++)
            characters.Append(c);

        for (char c = '\x7F'; c <= '\x9F'; c++)
            characters.Append(c);

        return characters.ToString();
    }
}
