// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CurrencyPairJsonConverter.cs" company="Bodu Pty. Ltd.">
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
/// Converts an <see cref="CurrencyPair" /> to and from JSON using the policy supplied at construction.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="FinancialJsonPolicy.Strict" /> and <see cref="FinancialJsonPolicy.Lenient" /> use the canonical object
/// form <c>{ "from": "USD", "to": "JPY" }</c>; Lenient additionally normalizes lowercase ISO codes to uppercase and
/// trims surrounding whitespace. <see cref="FinancialJsonPolicy.Compact" /> uses the slash-separated string form
/// <c>"USD/JPY"</c>.
/// </para>
/// </remarks>
public sealed class CurrencyPairJsonConverter
    : JsonConverter<CurrencyPair>
{
    /// <summary>The index of <c>"from"</c> in <see cref="s_propertyNames" />.</summary>
    private const int FromProperty = 0;

    /// <summary>The index of <c>"to"</c> in <see cref="s_propertyNames" />.</summary>
    private const int ToProperty = 1;

    /// <summary>The <c>"from"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_fromName = JsonEncodedText.Encode("from");

    /// <summary>The <c>"to"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_toName = JsonEncodedText.Encode("to");

    /// <summary>The property names the object form reads, compared ignoring case and indexed by the constants above.</summary>
    private static readonly JsonEncodedText[] s_propertyNames = [s_fromName, s_toName];

    /// <summary>The policy used by this converter instance.</summary>
    private readonly FinancialJsonPolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="CurrencyPairJsonConverter" /> class configured for the
    /// <see cref="FinancialJsonPolicy.Strict" /> shape.
    /// </summary>
    public CurrencyPairJsonConverter()
        : this(FinancialJsonPolicy.Strict)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CurrencyPairJsonConverter" /> class configured for the supplied
    /// <paramref name="policy" />.
    /// </summary>
    /// <param name="policy">The serialization policy.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="policy" /> is not a defined <see cref="FinancialJsonPolicy" /> value.
    /// </exception>
    public CurrencyPairJsonConverter(FinancialJsonPolicy policy)
    {
        ThrowHelper.ThrowIfEnumValueIsUndefined(policy);
        _policy = policy;
    }

    /// <inheritdoc />
    public override CurrencyPair Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        _policy == FinancialJsonPolicy.Compact
            ? ReadCompact(ref reader)
            : ReadObject(ref reader);

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, CurrencyPair value, JsonSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(writer);

        string from = IsoCurrencyCodes.GetIsoCodeOrEmpty(value.From);
        string to = IsoCurrencyCodes.GetIsoCodeOrEmpty(value.To);

        if (_policy == FinancialJsonPolicy.Compact)
        {
            Span<char> pair = stackalloc char[16];
            writer.WriteStringValue(FinancialJsonWriter.FormatPair(from, to, pair));
            return;
        }

        writer.WriteStartObject();
        writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_fromName), from);
        writer.WriteString(JsonTokenWriter.EncodedFor(writer, s_toName), to);
        writer.WriteEndObject();
    }

    /// <summary>
    /// Reads the compact string form <c>"FROM/TO"</c> (e.g. <c>"USD/JPY"</c>).
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <returns>The deserialized pair.</returns>
    /// <exception cref="JsonException">
    /// Thrown when the token is not a string, or when the string is not a valid pair representation.
    /// </exception>
    private static CurrencyPair ReadCompact(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_ExpectedCompactString_CurrencyPair);

        int length = JsonTokenReader.GetValueLength(ref reader);
        Span<char> buffer = length <= JsonTokenReader.StackBufferLength
            ? stackalloc char[JsonTokenReader.StackBufferLength]
            : new char[length];
        ReadOnlySpan<char> text = buffer[..reader.CopyString(buffer)];
        if (!FinancialJsonReader.TryFindPairSeparator(text, out int separator))
            throw CompactPairFormatException(text.ToString());

        string from = IsoCurrencyCodes.Resolve(text[..separator], out CurrencyCode fromCode);
        string to = IsoCurrencyCodes.Resolve(text[(separator + 1)..], out CurrencyCode toCode);

        try
        {
            return new CurrencyPair(FinancialJsonReader.ParseCurrencyCode(from, fromCode), FinancialJsonReader.ParseCurrencyCode(to, toCode));
        }
        catch (ArgumentException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Reads the canonical object form (Strict / Lenient policies share the same shape; Lenient normalizes ISO codes).
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <returns>The deserialized pair.</returns>
    /// <exception cref="JsonException">
    /// Thrown when the JSON shape is invalid or a required property is missing.
    /// </exception>
    private CurrencyPair ReadObject(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_ExpectedObject_CurrencyPair);

        bool lenient = _policy == FinancialJsonPolicy.Lenient;
        string? from = null;
        string? to = null;
        CurrencyCode fromCode = CurrencyCode.None;
        CurrencyCode toCode = CurrencyCode.None;
        bool fromSeen = false;
        bool toSeen = false;

        while (JsonTokenReader.TryReadProperty(ref reader, s_propertyNames, out int property))
        {
            switch (property)
            {
                case FromProperty:
                    if (fromSeen)
                        throw JsonTokenReader.DuplicateProperty("from");
                    fromSeen = true;
                    from = FinancialJsonReader.ReadIsoCodeProperty(ref reader, "from", lenient, out fromCode);
                    break;

                case ToProperty:
                    if (toSeen)
                        throw JsonTokenReader.DuplicateProperty("to");
                    toSeen = true;
                    to = FinancialJsonReader.ReadIsoCodeProperty(ref reader, "to", lenient, out toCode);
                    break;

                default:
                    reader.Skip();
                    break;
            }
        }

        if (from is null) throw JsonTokenReader.MissingProperty("from");
        if (to is null) throw JsonTokenReader.MissingProperty("to");

        try
        {
            return new CurrencyPair(FinancialJsonReader.ParseCurrencyCode(from, fromCode), FinancialJsonReader.ParseCurrencyCode(to, toCode));
        }
        catch (ArgumentException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Builds a <see cref="JsonException" /> describing an invalid compact pair string.
    /// </summary>
    /// <param name="text">The offending input.</param>
    /// <returns>The exception to throw.</returns>
    private static JsonException CompactPairFormatException(string text) =>
        new(string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_CompactCurrencyPairForm, text));
}
