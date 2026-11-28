// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ExchangeRateJsonConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bodu.Financial.Currencies;
using Bodu.Financial.ExchangeRates;

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Converts an <see cref="ExchangeRate" /> observation to and from JSON using the policy supplied at construction.
/// </summary>
/// <remarks>
/// <para>
/// Shape vocabulary:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="FinancialJsonPolicy.Strict" /> emits the full canonical object
/// <c>{ "from", "to", "date", "rate", "provider", "isInverted" }</c> in declaration order and rejects malformed inputs
/// (non-string ISO codes, non-numeric rate, missing fields, duplicate fields, currency-mismatch shape).
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="FinancialJsonPolicy.Lenient" /> shares the Strict shape but normalizes lowercase ISO codes to uppercase
/// and trims surrounding whitespace before validation. Intended for ingesting external feeds.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="FinancialJsonPolicy.Compact" /> emits a smaller object that combines the currencies into a single
/// <c>"pair": "FROM/TO"</c> property, drops <c>isInverted</c> when it is <see langword="false" />, and uses ISO date
/// string for <c>date</c>. Reads accept both the canonical and compact shapes (presence of <c>"pair"</c> or
/// <c>"from"</c>/<c>"to"</c> selects the shape).
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class ExchangeRateJsonConverter
    : JsonConverter<ExchangeRate>
{
    /// <summary>The index of <c>"from"</c> in <see cref="s_propertyNames" />.</summary>
    private const int FromProperty = 0;

    /// <summary>The index of <c>"to"</c> in <see cref="s_propertyNames" />.</summary>
    private const int ToProperty = 1;

    /// <summary>The index of <c>"pair"</c> in <see cref="s_propertyNames" />.</summary>
    private const int PairProperty = 2;

    /// <summary>The index of <c>"date"</c> in <see cref="s_propertyNames" />.</summary>
    private const int DateProperty = 3;

    /// <summary>The index of <c>"rate"</c> in <see cref="s_propertyNames" />.</summary>
    private const int RateProperty = 4;

    /// <summary>The index of <c>"provider"</c> in <see cref="s_propertyNames" />.</summary>
    private const int ProviderProperty = 5;

    /// <summary>The index of <c>"isInverted"</c> in <see cref="s_propertyNames" />.</summary>
    private const int IsInvertedProperty = 6;

    /// <summary>The index of <c>"observedRate"</c> in <see cref="s_propertyNames" />.</summary>
    private const int ObservedRateProperty = 7;

    /// <summary>The index of <c>"fetchedAtUtc"</c> in <see cref="s_propertyNames" />.</summary>
    private const int FetchedAtUtcProperty = 8;

    /// <summary>The <c>"from"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_fromName = JsonEncodedText.Encode("from");

    /// <summary>The <c>"to"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_toName = JsonEncodedText.Encode("to");

    /// <summary>The <c>"pair"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_pairName = JsonEncodedText.Encode("pair");

    /// <summary>The <c>"date"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_dateName = JsonEncodedText.Encode("date");

    /// <summary>The <c>"rate"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_rateName = JsonEncodedText.Encode("rate");

    /// <summary>The <c>"provider"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_providerName = JsonEncodedText.Encode("provider");

    /// <summary>The <c>"isInverted"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_isInvertedName = JsonEncodedText.Encode("isInverted");

    /// <summary>The <c>"observedRate"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_observedRateName = JsonEncodedText.Encode("observedRate");

    /// <summary>The <c>"fetchedAtUtc"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_fetchedAtUtcName = JsonEncodedText.Encode("fetchedAtUtc");

    /// <summary>The property names the canonical and compact shapes read, compared ignoring case and indexed by the constants above.</summary>
    private static readonly JsonEncodedText[] s_propertyNames =
    [
        s_fromName,
        s_toName,
        s_pairName,
        s_dateName,
        s_rateName,
        s_providerName,
        s_isInvertedName,
        s_observedRateName,
        s_fetchedAtUtcName,
    ];

    /// <summary>The policy used by this converter instance.</summary>
    private readonly FinancialJsonPolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExchangeRateJsonConverter" /> class configured for the
    /// <see cref="FinancialJsonPolicy.Strict" /> shape.
    /// </summary>
    public ExchangeRateJsonConverter()
        : this(FinancialJsonPolicy.Strict)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExchangeRateJsonConverter" /> class configured for the supplied
    /// <paramref name="policy" />.
    /// </summary>
    /// <param name="policy">The serialization policy.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="policy" /> is not a defined <see cref="FinancialJsonPolicy" /> value.
    /// </exception>
    public ExchangeRateJsonConverter(FinancialJsonPolicy policy)
    {
        ThrowHelper.ThrowIfEnumValueIsUndefined(policy);
        _policy = policy;
    }

    /// <inheritdoc />
    public override ExchangeRate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_ExpectedObject_ExchangeRate);

        bool lenient = _policy == FinancialJsonPolicy.Lenient;
        string? from = null;
        string? to = null;
        CurrencyCode fromCode = CurrencyCode.None;
        CurrencyCode toCode = CurrencyCode.None;
        DateOnly? date = null;
        decimal? rate = null;
        string? provider = null;
        bool isInverted = false;
        decimal? observedRate = null;
        DateTimeOffset? fetchedAtUtc = null;
        bool seenFrom = false;
        bool seenTo = false;
        bool seenPair = false;
        bool seenDate = false;
        bool seenRate = false;
        bool seenProvider = false;
        bool seenIsInverted = false;
        bool seenObservedRate = false;
        bool seenFetchedAtUtc = false;

        while (JsonTokenReader.TryReadProperty(ref reader, s_propertyNames, out int property))
        {
            switch (property)
            {
                case FromProperty:
                    if (seenFrom || seenPair) throw JsonTokenReader.DuplicateProperty("from");
                    seenFrom = true;
                    from = FinancialJsonReader.ReadIsoCodeProperty(ref reader, "from", lenient, out fromCode);
                    break;

                case ToProperty:
                    if (seenTo || seenPair) throw JsonTokenReader.DuplicateProperty("to");
                    seenTo = true;
                    to = FinancialJsonReader.ReadIsoCodeProperty(ref reader, "to", lenient, out toCode);
                    break;

                case PairProperty:
                    if (seenPair || seenFrom || seenTo) throw JsonTokenReader.DuplicateProperty("pair");
                    seenPair = true;
                    (from, to) = ReadCompactPair(ref reader, lenient, out fromCode, out toCode);
                    break;

                case DateProperty:
                    if (seenDate) throw JsonTokenReader.DuplicateProperty("date");
                    seenDate = true;
                    date = ReadDateProperty(ref reader, "date");
                    break;

                case RateProperty:
                    if (seenRate) throw JsonTokenReader.DuplicateProperty("rate");
                    seenRate = true;
                    rate = ReadDecimalProperty(ref reader, "rate");
                    break;

                case ProviderProperty:
                    if (seenProvider) throw JsonTokenReader.DuplicateProperty("provider");
                    seenProvider = true;
                    provider = ReadStringProperty(ref reader, "provider");
                    break;

                case IsInvertedProperty:
                    if (seenIsInverted) throw JsonTokenReader.DuplicateProperty("isInverted");
                    seenIsInverted = true;
                    isInverted = JsonTokenReader.ReadBoolean(ref reader, "isInverted");
                    break;

                case ObservedRateProperty:
                    if (seenObservedRate) throw JsonTokenReader.DuplicateProperty("observedRate");
                    seenObservedRate = true;
                    observedRate = ReadDecimalProperty(ref reader, "observedRate");
                    break;

                case FetchedAtUtcProperty:
                    if (seenFetchedAtUtc) throw JsonTokenReader.DuplicateProperty("fetchedAtUtc");
                    seenFetchedAtUtc = true;
                    fetchedAtUtc = ReadInstantProperty(ref reader, "fetchedAtUtc");
                    break;

                default:
                    reader.Skip();
                    break;
            }
        }

        if (from is null) throw JsonTokenReader.MissingProperty("from");
        if (to is null) throw JsonTokenReader.MissingProperty("to");
        if (date is null) throw JsonTokenReader.MissingProperty("date");
        if (rate is null) throw JsonTokenReader.MissingProperty("rate");
        if (provider is null) throw JsonTokenReader.MissingProperty("provider");

        if (lenient)
            provider = provider.Trim();

        try
        {
            fromCode = FinancialJsonReader.ParseCurrencyCode(from, fromCode);
            toCode = FinancialJsonReader.ParseCurrencyCode(to, toCode);

            // When the originally observed rate is present, restore both the reported multiplier and the observed rate
            // exactly so neither is recomputed (and re-rounded) from the other; otherwise use the reported multiplier.
            return observedRate is not null
                ? ExchangeRate.FromComponents(fromCode, toCode, date.Value, rate.Value, observedRate.Value, provider, isInverted, fetchedAtUtc)
                : new ExchangeRate(fromCode, toCode, date.Value, rate.Value, provider, isInverted, fetchedAtUtc);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ExchangeRate value, JsonSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(writer);

        writer.WriteStartObject();

        string from = IsoCurrencyCodes.GetIsoCodeOrEmpty(value.From);
        string to = IsoCurrencyCodes.GetIsoCodeOrEmpty(value.To);

        if (_policy == FinancialJsonPolicy.Compact)
        {
            Span<char> pair = stackalloc char[16];
            writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_pairName), FinancialJsonWriter.FormatPair(from, to, pair));
            WriteDate(writer, value.Date);
            writer.WriteNumber(JsonTokenWriter.EncodedFor(writer, s_rateName), value.Rate);
            writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_providerName), value.Provider);
            if (value.IsInverted)
            {
                writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_isInvertedName), true);
                writer.WriteNumber(JsonTokenWriter.EncodedFor(writer, s_observedRateName), value.ObservedRate);
            }

            if (value.FetchedAtUtc is { } fetched)
                WriteInstant(writer, fetched);
        }
        else
        {
            writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_fromName), from);
            writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_toName), to);
            WriteDate(writer, value.Date);
            writer.WriteNumber(JsonTokenWriter.EncodedFor(writer, s_rateName), value.Rate);
            writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_providerName), value.Provider);
            writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_isInvertedName), value.IsInverted);
            if (value.IsInverted)
                writer.WriteNumber(JsonTokenWriter.EncodedFor(writer, s_observedRateName), value.ObservedRate);

            if (value.FetchedAtUtc is { } fetched)
                WriteInstant(writer, fetched);
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes the <c>"date"</c> property as an ISO <c>yyyy-MM-dd</c> string, formatted on the stack.
    /// </summary>
    /// <param name="writer">The writer that receives the property.</param>
    /// <param name="date">The observation date.</param>
    private static void WriteDate(Utf8JsonWriter writer, DateOnly date)
    {
        Span<char> buffer = stackalloc char[16];
        ReadOnlySpan<char> text = date.TryFormat(buffer, out int written, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            ? buffer[..written]
            : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_dateName), text);
    }

    /// <summary>
    /// Writes the <c>"fetchedAtUtc"</c> property as a round-trippable (ISO 8601 <c>O</c>) string, formatted on the
    /// stack.
    /// </summary>
    /// <param name="writer">The writer that receives the property.</param>
    /// <param name="fetchedAtUtc">The instant the rate was fetched.</param>
    private static void WriteInstant(Utf8JsonWriter writer, DateTimeOffset fetchedAtUtc)
    {
        Span<char> buffer = stackalloc char[64];
        ReadOnlySpan<char> text = fetchedAtUtc.TryFormat(buffer, out int written, "O", CultureInfo.InvariantCulture)
            ? buffer[..written]
            : fetchedAtUtc.ToString("O", CultureInfo.InvariantCulture);
        writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_fetchedAtUtcName), text);
    }

    /// <summary>
    /// Reads a slash-separated <c>"FROM/TO"</c> compact pair string from the current token and resolves its codes.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="lenient">
    /// <see langword="true" /> to normalize each code first, as <see cref="FinancialJsonPolicy.Lenient" /> does.
    /// </param>
    /// <param name="fromCode">
    /// When this method returns, the currency the first code names, or <see cref="CurrencyCode.None" /> when it names
    /// none.
    /// </param>
    /// <param name="toCode">
    /// When this method returns, the currency the second code names, or <see cref="CurrencyCode.None" /> when it names
    /// none.
    /// </param>
    /// <returns>The <c>From</c> and <c>To</c> ISO codes split out of the input.</returns>
    /// <exception cref="JsonException">
    /// Thrown when the token is not a string or the string lacks the expected slash separator.
    /// </exception>
    private static (string From, string To) ReadCompactPair(
        ref Utf8JsonReader reader,
        bool lenient,
        out CurrencyCode fromCode,
        out CurrencyCode toCode)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_ExpectedCompactString_CurrencyPair);

        int length = JsonTokenReader.GetValueLength(ref reader);
        Span<char> buffer = length <= JsonTokenReader.StackBufferLength
            ? stackalloc char[JsonTokenReader.StackBufferLength]
            : new char[length];
        Span<char> text = buffer[..reader.CopyString(buffer)];
        if (!FinancialJsonReader.TryFindPairSeparator(text, out int separator))
        {
            throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_CompactCurrencyPairForm, text.ToString()));
        }

        Span<char> from = text[..separator];
        Span<char> to = text[(separator + 1)..];
        if (lenient)
        {
            from = from[..LenientIsoCode.Normalize(from, from)];
            to = to[..LenientIsoCode.Normalize(to, to)];
        }

        return (IsoCurrencyCodes.Resolve(from, out fromCode), IsoCurrencyCodes.Resolve(to, out toCode));
    }

    /// <summary>
    /// Reads a string-typed property value, throwing when the token is not a string.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The originating property name (used in the error message).</param>
    /// <returns>The string value.</returns>
    private static string ReadStringProperty(ref Utf8JsonReader reader, string propertyName)
    {
        return reader.TokenType == JsonTokenType.String
            ? reader.GetString()!
            : throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeString, propertyName));
    }

    /// <summary>
    /// Reads a numeric property as a <see cref="decimal" />, accepting both number and string tokens (string is parsed
    /// under invariant culture).
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The originating property name (used in the error message).</param>
    /// <returns>The decimal value.</returns>
    private static decimal ReadDecimalProperty(ref Utf8JsonReader reader, string propertyName) =>
        FinancialJsonReader.TryReadDecimal(ref reader, out decimal parsed)
            ? parsed
            : throw JsonTokenReader.PropertyMustBeNumber(propertyName);

    /// <summary>
    /// Reads a date property as a <see cref="DateOnly" /> in ISO <c>yyyy-MM-dd</c> form.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The originating property name (used in the error message).</param>
    /// <returns>The parsed date.</returns>
    private static DateOnly ReadDateProperty(ref Utf8JsonReader reader, string propertyName)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeDateString, propertyName));
        }

        string? text = reader.GetString();
        return text is not null
            && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed)
            ? parsed
            : throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeDateString, propertyName));
    }

    /// <summary>
    /// Reads an instant property as a <see cref="DateTimeOffset" /> from a round-trippable (ISO 8601 <c>O</c>) string.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The originating property name (used in the error message).</param>
    /// <returns>The parsed instant.</returns>
    /// <exception cref="JsonException">
    /// Thrown when the token is not a string or does not parse as a round-trippable instant.
    /// </exception>
    private static DateTimeOffset ReadInstantProperty(ref Utf8JsonReader reader, string propertyName)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeDateString, propertyName));
        }

        string? text = reader.GetString();
        return text is not null
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed)
            ? parsed
            : throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeDateString, propertyName));
    }
}
