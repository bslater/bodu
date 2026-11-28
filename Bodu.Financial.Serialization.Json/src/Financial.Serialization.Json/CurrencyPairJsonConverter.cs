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

    /// <summary>The property names the object form reads, compared ignoring case.</summary>
    private static readonly string[] s_propertyNames = ["from", "to"];

    /// <summary>The <c>"from"</c> property name, encoded once for writing.</summary>
    private static readonly JsonEncodedText s_fromName = JsonEncodedText.Encode("from");

    /// <summary>The <c>"to"</c> property name, encoded once for writing.</summary>
    private static readonly JsonEncodedText s_toName = JsonEncodedText.Encode("to");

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

        string from = value.From == CurrencyCode.None ? string.Empty : value.From.ToString();
        string to = value.To == CurrencyCode.None ? string.Empty : value.To.ToString();

        if (_policy == FinancialJsonPolicy.Compact)
        {
            writer.WriteStringValue($"{from}/{to}");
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

        string text = reader.GetString()!;
        int slashIndex = text.IndexOf('/');
        if (slashIndex <= 0 || slashIndex >= text.Length - 1 || text.LastIndexOf('/') != slashIndex)
            throw CompactPairFormatException(text);

        string from = text[..slashIndex];
        string to = text[(slashIndex + 1)..];

        try
        {
            return new CurrencyPair(CurrencyInfo.ParseCurrencyCode(from), CurrencyInfo.ParseCurrencyCode(to));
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

        string? from = null;
        string? to = null;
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
                    from = ReadIsoString(ref reader, "from");
                    break;

                case ToProperty:
                    if (toSeen)
                        throw JsonTokenReader.DuplicateProperty("to");
                    toSeen = true;
                    to = ReadIsoString(ref reader, "to");
                    break;

                default:
                    reader.Skip();
                    break;
            }
        }

        if (from is null) throw JsonTokenReader.MissingProperty("from");
        if (to is null) throw JsonTokenReader.MissingProperty("to");

        if (_policy == FinancialJsonPolicy.Lenient)
        {
            from = LenientIsoCode.Normalize(from);
            to = LenientIsoCode.Normalize(to);
        }

        try
        {
            return new CurrencyPair(CurrencyInfo.ParseCurrencyCode(from), CurrencyInfo.ParseCurrencyCode(to));
        }
        catch (ArgumentException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Reads a JSON string token and returns its value, throwing a typed error when the token is not a string.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The JSON property name reported in the exception message.</param>
    /// <returns>The string value.</returns>
    private static string ReadIsoString(ref Utf8JsonReader reader, string propertyName)
    {
        return reader.TokenType != JsonTokenType.String
            ? throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_PropertyMustBeString, propertyName))
            : reader.GetString()!;
    }

    /// <summary>
    /// Builds a <see cref="JsonException" /> describing an invalid compact pair string.
    /// </summary>
    /// <param name="text">The offending input.</param>
    /// <returns>The exception to throw.</returns>
    private static JsonException CompactPairFormatException(string text) =>
        new(string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_CompactCurrencyPairForm, text));
}
