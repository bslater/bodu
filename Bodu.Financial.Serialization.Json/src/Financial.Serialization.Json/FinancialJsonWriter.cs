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
/// <remarks>
/// <see cref="WriteCompactAmount(Utf8JsonWriter, decimal, int, string)" /> takes the fixed-point format from a table
/// rather than from a buffer its caller allocates on the stack, so a money converter's <c>Write</c> allocates nothing
/// on the stack: the JIT does not inline a method that does, and the serializer inlines a small converter's
/// <c>Write</c> into the loop that calls it.
/// </remarks>
internal static class FinancialJsonWriter
{
    /// <summary>The number of characters of compact text formatted on the stack; longer text is formatted as a string.</summary>
    private const int StackBufferLength = 128;

    /// <summary>The fixed-point formats <c>F0</c> to <c>F28</c>, one for each scale a decimal has, by scale.</summary>
    private static readonly string[] s_fixedPointFormats = CreateFixedPointFormats();

    /// <summary>
    /// Writes the compact monetary form <c>"&lt;amount&gt; &lt;ISO&gt;"</c>: <paramref name="amount" /> in the general
    /// format of the invariant culture, a single space, then <paramref name="isoCode" />.
    /// </summary>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="isoCode">The ISO code, or the empty string for a value without a currency.</param>
    internal static void WriteCompactAmount(Utf8JsonWriter writer, decimal amount, string isoCode) =>
        WriteCompactAmountCore(writer, amount, string.Empty, isoCode);

    /// <summary>
    /// Writes the compact monetary form <c>"&lt;amount&gt; &lt;ISO&gt;"</c>: <paramref name="amount" /> in the
    /// fixed-point format of the invariant culture with <paramref name="decimals" /> decimal places, a single space,
    /// then <paramref name="isoCode" />.
    /// </summary>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="decimals">The number of decimal places the amount is padded or rounded to.</param>
    /// <param name="isoCode">The ISO code, or the empty string for a value without a currency.</param>
    internal static void WriteCompactAmount(Utf8JsonWriter writer, decimal amount, int decimals, string isoCode) =>
        WriteCompactAmountCore(writer, amount, FixedPointFormat(decimals), isoCode);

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

    /// <summary>
    /// Writes the compact monetary form <c>"&lt;amount&gt; &lt;ISO&gt;"</c> with <paramref name="amount" /> in
    /// <paramref name="format" />.
    /// </summary>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="format">The standard numeric format of the amount; empty for the general format.</param>
    /// <param name="isoCode">The ISO code, or the empty string for a value without a currency.</param>
    private static void WriteCompactAmountCore(Utf8JsonWriter writer, decimal amount, ReadOnlySpan<char> format, string isoCode)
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
    /// Returns the fixed-point numeric format <c>F&lt;decimals&gt;</c>.
    /// </summary>
    /// <param name="decimals">The number of decimal places.</param>
    /// <returns>The format, from <see cref="s_fixedPointFormats" /> when it holds it.</returns>
    private static string FixedPointFormat(int decimals) =>
        (uint)decimals < (uint)s_fixedPointFormats.Length
            ? s_fixedPointFormats[decimals]
            : "F" + decimals.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Creates the formats <see cref="s_fixedPointFormats" /> holds.
    /// </summary>
    /// <returns>The formats <c>F0</c> to <c>F28</c>.</returns>
    private static string[] CreateFixedPointFormats()
    {
        var formats = new string[29];
        for (int decimals = 0; decimals < formats.Length; decimals++)
            formats[decimals] = "F" + decimals.ToString(CultureInfo.InvariantCulture);

        return formats;
    }
}
