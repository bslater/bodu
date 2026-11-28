// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FinancialJsonWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Writes the compact text forms the financial converters share, formatting them on the stack rather than through
/// intermediate strings.
/// </summary>
internal static class FinancialJsonWriter
{
    /// <summary>The number of characters of compact text formatted on the stack; longer text is formatted as a string.</summary>
    private const int StackBufferLength = 128;

    /// <summary>
    /// Writes the compact monetary form <c>"&lt;amount&gt; &lt;ISO&gt;"</c>: <paramref name="amount" /> formatted in
    /// the invariant culture, a single space, then <paramref name="isoCode" />.
    /// </summary>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="format">
    /// The standard numeric format the amount is formatted with; empty for the general format.
    /// </param>
    /// <param name="isoCode">The ISO code, or the empty string for a value without a currency.</param>
    internal static void WriteCompactAmount(Utf8JsonWriter writer, decimal amount, ReadOnlySpan<char> format, string isoCode)
    {
        Span<char> buffer = stackalloc char[StackBufferLength];
        if (amount.TryFormat(buffer, out int written, format, CultureInfo.InvariantCulture)
            && written + 1 + isoCode.Length <= buffer.Length)
        {
            buffer[written++] = ' ';
            isoCode.CopyTo(buffer[written..]);
            writer.WriteStringValue(buffer[..(written + isoCode.Length)]);
            return;
        }

        writer.WriteStringValue(string.Concat(amount.ToString(format.ToString(), CultureInfo.InvariantCulture), " ", isoCode));
    }

    /// <summary>
    /// Formats the fixed-point numeric format <c>F&lt;digits&gt;</c> into <paramref name="destination" />.
    /// </summary>
    /// <param name="digits">The number of decimal places, from 0 to 28.</param>
    /// <param name="destination">The span that receives the format, at least three characters long.</param>
    /// <returns>The format.</returns>
    internal static ReadOnlySpan<char> FixedPointFormat(int digits, Span<char> destination)
    {
        destination[0] = 'F';
        digits.TryFormat(destination[1..], out int written, default, CultureInfo.InvariantCulture);
        return destination[..(1 + written)];
    }

    /// <summary>
    /// Formats the compact currency pair form <c>"FROM/TO"</c> into <paramref name="destination" />.
    /// </summary>
    /// <param name="from">The ISO code of the first currency, or the empty string.</param>
    /// <param name="to">The ISO code of the second currency, or the empty string.</param>
    /// <param name="destination">The span that receives the pair when it fits.</param>
    /// <returns>The pair, in <paramref name="destination" /> when it fits and in a new string otherwise.</returns>
    internal static ReadOnlySpan<char> FormatPair(string from, string to, Span<char> destination)
    {
        int length = from.Length + 1 + to.Length;
        if (length > destination.Length)
            return string.Concat(from, "/", to);

        from.CopyTo(destination);
        destination[from.Length] = '/';
        to.CopyTo(destination[(from.Length + 1)..]);
        return destination[..length];
    }
}
