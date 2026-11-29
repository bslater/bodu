// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlScalarReference.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Formats a string as a YAML scalar the way the writer did before it formatted scalars straight into its output: the
/// replaced code, kept as the oracle the writer is held to.
/// </summary>
/// <remarks>
/// A string is plain when no YAML 1.1 or 1.2 reader would read it as another value, and double-quoted, with its quote,
/// backslash, line breaks, tab, NUL and other controls escaped, otherwise. The plain test transcodes the string and
/// resolves it under both schemas, as the writer once did for every scalar.
/// </remarks>
internal static class YamlScalarReference
{
    /// <summary>
    /// Formats a string, which holds no unpaired surrogate, as the writer formats it.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>The scalar literal.</returns>
    internal static string Format(string value) =>
        IsPlainSafe(value) ? value : DoubleQuote(value);

    /// <summary>
    /// Determines whether a string can be emitted as a plain scalar without changing its meaning.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns><see langword="true" /> when plain emission is safe.</returns>
    internal static bool IsPlainSafe(string value)
    {
        if (value.Length == 0)
            return false;

        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
            return false;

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

        foreach (char c in value)
        {
            if (c < 0x20 || (c >= 0x7F && c <= 0x9F))
                return false;
        }

        if (value.Contains(": ", StringComparison.Ordinal) || value.EndsWith(':') ||
            value.Contains(" #", StringComparison.Ordinal))
        {
            return false;
        }

        if (value == "<<" || IsSexagesimal(value))
            return false;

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
    /// Determines whether a string has the form of a YAML 1.1 sexagesimal number.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns><see langword="true" /> when the string is sexagesimal.</returns>
    private static bool IsSexagesimal(string value)
    {
        int i = 0;
        if (i < value.Length && value[i] is '+' or '-')
            i++;

        if (i >= value.Length || !char.IsAsciiDigit(value[i]))
            return false;

        while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '_'))
            i++;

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
}
