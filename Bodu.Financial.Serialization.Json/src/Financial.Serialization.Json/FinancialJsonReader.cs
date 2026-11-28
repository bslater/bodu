// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FinancialJsonReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using Bodu.Financial.Currencies;

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Reads the values the financial converters share, without allocating intermediate strings.
/// </summary>
internal static class FinancialJsonReader
{
    /// <summary>
    /// Attempts to read the current number or string token as a <see cref="decimal" /> amount.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="value">When this method returns <see langword="true" />, the amount.</param>
    /// <returns>
    /// <see langword="true" /> when the token is a number, or a string that parses under
    /// <see cref="NumberStyles.Number" /> and the invariant culture; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="FormatException">The token is a number that does not fit a <see cref="decimal" />.</exception>
    internal static bool TryReadDecimal(ref Utf8JsonReader reader, out decimal value)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            value = reader.GetDecimal();
            return true;
        }

        return JsonTokenReader.TryParseNumber(ref reader, NumberStyles.Number, out value);
    }

    /// <summary>
    /// Reads the current string token as an ISO currency code and resolves it.
    /// </summary>
    /// <param name="reader">The reader positioned at a string token.</param>
    /// <param name="lenient">
    /// <see langword="true" /> to normalize the code first, as <see cref="FinancialJsonPolicy.Lenient" /> does.
    /// </param>
    /// <param name="code">
    /// When this method returns, the currency the code names, or <see cref="CurrencyCode.None" /> when it names none.
    /// </param>
    /// <returns>
    /// The code, normalized when <paramref name="lenient" /> is <see langword="true" />: a cached string when it names
    /// a currency, and a new string otherwise.
    /// </returns>
    internal static string ReadIsoCode(ref Utf8JsonReader reader, bool lenient, out CurrencyCode code)
    {
        int length = JsonTokenReader.GetValueLength(ref reader);
        Span<char> buffer = length <= JsonTokenReader.StackBufferLength
            ? stackalloc char[JsonTokenReader.StackBufferLength]
            : new char[length];

        Span<char> text = buffer[..reader.CopyString(buffer)];
        if (lenient)
            text = text[..LenientIsoCode.Normalize(text, text)];

        return IsoCurrencyCodes.Resolve(text, out code);
    }

    /// <summary>
    /// Reads the current token as an ISO currency code property value and resolves it.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The property name reported when the token is not a string.</param>
    /// <param name="lenient">
    /// <see langword="true" /> to normalize the code first, as <see cref="FinancialJsonPolicy.Lenient" /> does.
    /// </param>
    /// <param name="code">
    /// When this method returns, the currency the code names, or <see cref="CurrencyCode.None" /> when it names none.
    /// </param>
    /// <returns>The code, as <see cref="ReadIsoCode" /> returns it.</returns>
    /// <exception cref="JsonException">The token is not a string.</exception>
    internal static string ReadIsoCodeProperty(ref Utf8JsonReader reader, string propertyName, bool lenient, out CurrencyCode code)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeString, propertyName));
        }

        return ReadIsoCode(ref reader, lenient, out code);
    }

    /// <summary>
    /// Returns the currency an ISO code read from the payload names, reporting a code that names none as
    /// <see cref="CurrencyInfo.ParseCurrencyCode(string)" /> does.
    /// </summary>
    /// <param name="isoCode">The code as read, normalized under <see cref="FinancialJsonPolicy.Lenient" />.</param>
    /// <param name="code">
    /// The currency <paramref name="isoCode" /> was resolved to, or <see cref="CurrencyCode.None" />.
    /// </param>
    /// <returns>The currency <paramref name="isoCode" /> names.</returns>
    /// <exception cref="ArgumentException"><paramref name="isoCode" /> names no currency.</exception>
    internal static CurrencyCode ParseCurrencyCode(string isoCode, CurrencyCode code) =>
        code != CurrencyCode.None ? code : CurrencyInfo.ParseCurrencyCode(isoCode);

    /// <summary>
    /// Throws when the ISO code read from a monetary object form is malformed or names no currency.
    /// </summary>
    /// <param name="isoCode">The code as read, normalized under <see cref="FinancialJsonPolicy.Lenient" />.</param>
    /// <param name="code">The currency <paramref name="isoCode" /> names, or <see cref="CurrencyCode.None" />.</param>
    /// <exception cref="JsonException">
    /// <paramref name="isoCode" /> is not three upper-case ASCII letters, or names no currency.
    /// </exception>
    /// <remarks>
    /// The shape is checked first so that a malformed code surfaces as <see cref="JsonException" /> rather than as the
    /// <see cref="ArgumentException" /> the monetary constructors would raise.
    /// </remarks>
    internal static void ThrowIfNotCurrency(string isoCode, CurrencyCode code)
    {
        if (isoCode.Length != 3
            || !char.IsAsciiLetterUpper(isoCode[0])
            || !char.IsAsciiLetterUpper(isoCode[1])
            || !char.IsAsciiLetterUpper(isoCode[2]))
        {
            throw new JsonException(FinancialJsonResourceStrings.Arg_Invalid_IsoCodeShape);
        }

        if (code == CurrencyCode.None)
        {
            throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Arg_Invalid_UnknownCurrencyRejected, isoCode));
        }
    }

    /// <summary>
    /// Splits the compact <c>"FROM/TO"</c> currency pair form at its separator.
    /// </summary>
    /// <param name="text">The pair text.</param>
    /// <param name="separator">When this method returns <see langword="true" />, the index of the separator.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="text" /> holds exactly one <c>/</c>, with text on both sides of it;
    /// otherwise <see langword="false" />.
    /// </returns>
    internal static bool TryFindPairSeparator(ReadOnlySpan<char> text, out int separator)
    {
        separator = text.IndexOf('/');
        return separator > 0 && separator < text.Length - 1 && text.LastIndexOf('/') == separator;
    }
}
