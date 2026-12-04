// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalJsonConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Converts a <see cref="BigDecimal" /> to and from JSON using the policy supplied at construction.
/// </summary>
/// <remarks>
/// <para>
/// The converter shape is selected by <see cref="NumericsJsonPolicy" />:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="NumericsJsonPolicy.Strict" /> - canonical object form <c>{ "unscaledValue": 1234, "scale": 2 }</c>. The
/// unscaled value is written as a raw JSON number and may be read from a number or a numeric string, so an
/// arbitrary-magnitude value round-trips without precision loss.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="NumericsJsonPolicy.Lenient" /> - the same object shape, and additionally a top-level JSON string is
/// accepted and routed through the compact parser.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="NumericsJsonPolicy.Compact" /> - the plain decimal string <c>"12.34"</c>. Because JSON numbers can lose
/// precision in some consumers, the value is written as a string rather than a bare number.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class BigDecimalJsonConverter
    : JsonConverter<BigDecimal>
{
    /// <summary>The index of <c>"unscaledValue"</c> in <see cref="s_propertyNames" />.</summary>
    private const int UnscaledValueProperty = 0;

    /// <summary>The index of <c>"scale"</c> in <see cref="s_propertyNames" />.</summary>
    private const int ScaleProperty = 1;

    /// <summary>The <c>"unscaledValue"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_unscaledValueName = JsonEncodedText.Encode("unscaledValue");

    /// <summary>The <c>"scale"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_scaleName = JsonEncodedText.Encode("scale");

    /// <summary>The property names the object form reads, compared ignoring case and indexed by the constants above.</summary>
    private static readonly JsonEncodedText[] s_propertyNames = [s_unscaledValueName, s_scaleName];

    /// <summary>The policy used by this converter instance.</summary>
    private readonly NumericsJsonPolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="BigDecimalJsonConverter" /> class configured for the
    /// <see cref="NumericsJsonPolicy.Strict" /> shape.
    /// </summary>
    public BigDecimalJsonConverter()
        : this(NumericsJsonPolicy.Strict)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BigDecimalJsonConverter" /> class configured for the supplied
    /// <paramref name="policy" />.
    /// </summary>
    /// <param name="policy">The serialization policy.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="policy" /> is not a defined <see cref="NumericsJsonPolicy" /> value.
    /// </exception>
    public BigDecimalJsonConverter(NumericsJsonPolicy policy)
    {
        ThrowHelper.ThrowIfEnumValueIsUndefined(policy);
        _policy = policy;
    }

    /// <inheritdoc />
    public override BigDecimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        _policy switch
        {
            NumericsJsonPolicy.Compact => ReadCompact(ref reader),
            NumericsJsonPolicy.Lenient when reader.TokenType == JsonTokenType.String => ReadCompact(ref reader),
            _ => ReadObject(ref reader),
        };

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, BigDecimal value, JsonSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(writer);

        if (_policy == NumericsJsonPolicy.Compact)
        {
            JsonCompactWriter.WriteBigDecimal(writer, value);
            return;
        }

        writer.WriteStartObject();
        writer.WritePropertyName(JsonTokenWriter.EncodedFor(writer, s_unscaledValueName));
        JsonNumberWriter.WriteNumberValue(writer, value.UnscaledValue);
        writer.WriteNumber(JsonTokenWriter.EncodedFor(writer, s_scaleName), value.Scale);
        writer.WriteEndObject();
    }

    /// <summary>
    /// Reads the compact string form (for example <c>"12.34"</c>) via
    /// <see cref="BigDecimal.TryParse(ReadOnlySpan{char}, IFormatProvider, out BigDecimal)" />.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="JsonException">
    /// The token is not a string, or the string is not a valid <see cref="BigDecimal" />.
    /// </exception>
    private static BigDecimal ReadCompact(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_ExpectedCompactString_BigDecimal);

        return JsonTokenReader.TryParseString(ref reader, out BigDecimal result)
            ? result
            : throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, NumericsJsonResourceStrings.Json_Invalid_CompactBigDecimalForm, reader.GetString()));
    }

    /// <summary>
    /// Reads the canonical object form <c>{ "unscaledValue": …, "scale": … }</c>.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="JsonException">
    /// The JSON is not an object, is missing a required property, declares a duplicate property, carries a value that
    /// cannot be parsed, or carries a scale outside the range <see cref="BigDecimal" /> accepts.
    /// </exception>
    private static BigDecimal ReadObject(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_ExpectedObject_BigDecimal);

        BigInteger unscaledValue = default;
        int scale = 0;
        bool unscaledSeen = false;
        bool scaleSeen = false;

        while (JsonTokenReader.TryReadProperty(ref reader, s_propertyNames, out int property))
        {
            switch (property)
            {
                case UnscaledValueProperty:
                    if (unscaledSeen)
                        throw JsonTokenReader.DuplicateProperty("unscaledValue");
                    unscaledSeen = true;
                    unscaledValue = ReadBigInteger(ref reader, "unscaledValue");
                    break;

                case ScaleProperty:
                    if (scaleSeen)
                        throw JsonTokenReader.DuplicateProperty("scale");
                    scaleSeen = true;
                    scale = ReadInt32(ref reader, "scale");
                    break;

                default:
                    reader.Skip();
                    break;
            }
        }

        if (!unscaledSeen)
            throw JsonTokenReader.MissingProperty("unscaledValue");

        if (!scaleSeen)
            throw JsonTokenReader.MissingProperty("scale");

        // The constructor bounds the scale in both directions (a canonical scale above 1,000,000, a negative scale
        // below -1,000,000); a payload outside that range is a value this converter cannot read, as malformed text is.
        try
        {
            return new BigDecimal(unscaledValue, scale);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, NumericsJsonResourceStrings.Json_Invalid_BigDecimalScale, scale),
                ex);
        }
    }

    /// <summary>
    /// Reads a <see cref="BigInteger" /> from a JSON number or numeric string token.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <param name="propertyName">The property name, used in the error message.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="JsonException">The token is neither a number nor a parseable numeric string.</exception>
    private static BigInteger ReadBigInteger(ref Utf8JsonReader reader, string propertyName) =>
        JsonTokenReader.TryParseNumber(ref reader, NumberStyles.Integer, out BigInteger parsed)
            ? parsed
            : throw JsonTokenReader.PropertyMustBeNumber(propertyName);

    /// <summary>
    /// Reads a 32-bit integer from a JSON number token.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <param name="propertyName">The property name, used in the error message.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="JsonException">The token is not a 32-bit integer number.</exception>
    private static int ReadInt32(ref Utf8JsonReader reader, string propertyName) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int value)
            ? value
            : throw JsonTokenReader.PropertyMustBeNumber(propertyName);
}
