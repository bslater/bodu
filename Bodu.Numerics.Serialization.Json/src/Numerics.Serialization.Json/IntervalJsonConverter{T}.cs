// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IntervalJsonConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Converts an <see cref="Interval{T}" /> to and from JSON using the policy supplied at construction.
/// </summary>
/// <typeparam name="T">The numeric endpoint type of the interval.</typeparam>
/// <remarks>
/// <para>
/// The converter shape is selected by <see cref="NumericsJsonPolicy" />:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="NumericsJsonPolicy.Strict" /> - canonical object form
/// <c>{ "lower": 1, "upper": 5, "lowerInclusive": true, "upperInclusive": true }</c>; the empty interval emits as the
/// single-property object <c>{ "empty": true }</c>. A bounded side requires its endpoint value and inclusion flag; an
/// unbounded side emits the marker <c>"lowerUnbounded": true</c> / <c>"upperUnbounded": true</c> in place of both (for
/// example <c>{ "lower": 1, "upperUnbounded": true, "lowerInclusive": true }</c> for <c>[1, +&#x221E;)</c>, or
/// <c>{ "lowerUnbounded": true, "upperUnbounded": true }</c> for the whole line). An endpoint value is a JSON number,
/// except that an infinite endpoint of a bounded side is written as the string <c>"Infinity"</c> or <c>"-Infinity"</c>;
/// an endpoint may be read from either a number or a numeric string. Duplicate properties are rejected, an
/// <c>"empty": true</c> marker rejects any sibling endpoint or unbounded property, and a NaN endpoint on a bounded
/// side, such as <c>"lower": "NaN"</c>, is rejected because NaN has no place in the order of the endpoints.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="NumericsJsonPolicy.Lenient" /> - same object shape as <see cref="NumericsJsonPolicy.Strict" />, with
/// additional tolerance: <c>"min"</c> and <c>"max"</c> are accepted as aliases for <c>"lower"</c> and <c>"upper"</c>,
/// missing endpoint-inclusion flags default to closed (<see langword="true" />), and a top-level JSON string is
/// accepted and routed through <see cref="Interval{T}.TryParse(string?, IFormatProvider?, out Interval{T})" /> as a
/// fallback.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="NumericsJsonPolicy.Compact" /> - string form in ISO 31-11 bracket notation (for example <c>"[1, 5)"</c>)
/// or the empty-set glyph <c>"∅"</c>. Reads delegate to
/// <see cref="Interval{T}.TryParse(string?, IFormatProvider?, out Interval{T})" /> and writes call
/// <see cref="Interval{T}.ToString(string?, IFormatProvider?)" /> with the invariant culture, so an infinite endpoint
/// on an open side reads back as an unbounded side, as the text form does.
/// </description>
/// </item>
/// </list>
/// <para>
/// Under every policy, a payload that cannot form an interval, a NaN endpoint included, is reported as
/// <see cref="JsonException" />. A half-bounded interval whose bounded endpoint is the infinity on its unbounded side,
/// such as <c>[Infinity, +&#x221E;)</c>, holds no value and is the empty interval, so it is written, and read, as
/// <see cref="Interval{T}.Empty" /> is.
/// </para>
/// </remarks>
public sealed class IntervalJsonConverter<T>
    : JsonConverter<Interval<T>>
    where T : INumber<T>
{
    /// <summary>The index of <c>"lower"</c> in <see cref="s_propertyNames" />.</summary>
    private const int LowerProperty = 0;

    /// <summary>The index of <c>"upper"</c> in <see cref="s_propertyNames" />.</summary>
    private const int UpperProperty = 1;

    /// <summary>The index of <c>"lowerInclusive"</c> in <see cref="s_propertyNames" />.</summary>
    private const int LowerInclusiveProperty = 2;

    /// <summary>The index of <c>"upperInclusive"</c> in <see cref="s_propertyNames" />.</summary>
    private const int UpperInclusiveProperty = 3;

    /// <summary>The index of <c>"lowerUnbounded"</c> in <see cref="s_propertyNames" />.</summary>
    private const int LowerUnboundedProperty = 4;

    /// <summary>The index of <c>"upperUnbounded"</c> in <see cref="s_propertyNames" />.</summary>
    private const int UpperUnboundedProperty = 5;

    /// <summary>The index of <c>"empty"</c> in <see cref="s_propertyNames" />.</summary>
    private const int EmptyProperty = 6;

    /// <summary>The index of <c>"min"</c>, the <see cref="NumericsJsonPolicy.Lenient" /> alias of <c>"lower"</c>, in <see cref="s_propertyNames" />.</summary>
    private const int MinProperty = 7;

    /// <summary>The index of <c>"max"</c>, the <see cref="NumericsJsonPolicy.Lenient" /> alias of <c>"upper"</c>, in <see cref="s_propertyNames" />.</summary>
    private const int MaxProperty = 8;

    /// <summary>The <c>"lower"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_lowerName = JsonEncodedText.Encode("lower");

    /// <summary>The <c>"upper"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_upperName = JsonEncodedText.Encode("upper");

    /// <summary>The <c>"lowerInclusive"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_lowerInclusiveName = JsonEncodedText.Encode("lowerInclusive");

    /// <summary>The <c>"upperInclusive"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_upperInclusiveName = JsonEncodedText.Encode("upperInclusive");

    /// <summary>The <c>"lowerUnbounded"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_lowerUnboundedName = JsonEncodedText.Encode("lowerUnbounded");

    /// <summary>The <c>"upperUnbounded"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_upperUnboundedName = JsonEncodedText.Encode("upperUnbounded");

    /// <summary>The <c>"empty"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_emptyName = JsonEncodedText.Encode("empty");

    /// <summary>The <c>"min"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_minName = JsonEncodedText.Encode("min");

    /// <summary>The <c>"max"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_maxName = JsonEncodedText.Encode("max");

    /// <summary>The property names the object form reads, compared ignoring case and indexed by the constants above; the aliases are honored only under <see cref="NumericsJsonPolicy.Lenient" />.</summary>
    private static readonly JsonEncodedText[] s_propertyNames =
    [
        s_lowerName,
        s_upperName,
        s_lowerInclusiveName,
        s_upperInclusiveName,
        s_lowerUnboundedName,
        s_upperUnboundedName,
        s_emptyName,
        s_minName,
        s_maxName,
    ];

    /// <summary>The policy used by this converter instance.</summary>
    private readonly NumericsJsonPolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="IntervalJsonConverter{T}" /> class configured for the
    /// <see cref="NumericsJsonPolicy.Strict" /> shape.
    /// </summary>
    public IntervalJsonConverter()
        : this(NumericsJsonPolicy.Strict)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="IntervalJsonConverter{T}" /> class configured for the supplied
    /// <paramref name="policy" />.
    /// </summary>
    /// <param name="policy">The serialization policy.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="policy" /> is not a defined <see cref="NumericsJsonPolicy" /> value.
    /// </exception>
    public IntervalJsonConverter(NumericsJsonPolicy policy)
    {
        ThrowHelper.ThrowIfEnumValueIsUndefined(policy);
        _policy = policy;
    }

    /// <inheritdoc />
    public override Interval<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        _policy switch
        {
            NumericsJsonPolicy.Compact => ReadCompact(ref reader),
            NumericsJsonPolicy.Lenient when reader.TokenType == JsonTokenType.String => ReadCompact(ref reader),
            _ => ReadObject(ref reader),
        };

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Interval<T> value, JsonSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(writer);

        if (_policy == NumericsJsonPolicy.Compact)
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        if (value.IsEmpty)
        {
            writer.WriteStartObject();
            writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_emptyName), true);
            writer.WriteEndObject();
            return;
        }

        writer.WriteStartObject();

        // Endpoint values (or the unbounded marker) come first; the inclusivity flags trail them so a fully bounded
        // interval keeps the original lower/upper/lowerInclusive/upperInclusive property order. An unbounded side emits
        // only its marker - an infinite endpoint has no value and no inclusion.
        if (value.LowerUnbounded)
        {
            writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_lowerUnboundedName), true);
        }
        else
        {
            writer.WritePropertyName(JsonTokenWriter.EncodedFor(writer, s_lowerName));
            JsonNumberWriter.WriteNumberValue(writer, value.Lower);
        }

        if (value.UpperUnbounded)
        {
            writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_upperUnboundedName), true);
        }
        else
        {
            writer.WritePropertyName(JsonTokenWriter.EncodedFor(writer, s_upperName));
            JsonNumberWriter.WriteNumberValue(writer, value.Upper);
        }

        if (!value.LowerUnbounded)
            writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_lowerInclusiveName), value.LowerInclusive);

        if (!value.UpperUnbounded)
            writer.WriteBoolean(JsonTokenWriter.EncodedFor(writer, s_upperInclusiveName), value.UpperInclusive);

        writer.WriteEndObject();
    }

    /// <summary>
    /// Reads the compact string form (e.g. <c>"[1, 5)"</c> or <c>"∅"</c>) and constructs the interval via
    /// <see cref="Interval{T}.TryParse(ReadOnlySpan{char}, IFormatProvider?, out Interval{T})" />.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <returns>The deserialized interval.</returns>
    /// <exception cref="JsonException">
    /// The token is not a string, or the string is not a valid <see cref="Interval{T}" /> representation.
    /// </exception>
    private static Interval<T> ReadCompact(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(
                string.Format(
                    CultureInfo.CurrentCulture,
                    NumericsJsonResourceStrings.Json_Invalid_ExpectedCompactString_Interval,
                    typeof(T).Name));
        }

        return JsonTokenReader.TryParseString(ref reader, out Interval<T> result)
            ? result
            : throw new JsonException(
                string.Format(
                    CultureInfo.CurrentCulture,
                    NumericsJsonResourceStrings.Json_Invalid_CompactIntervalForm,
                    reader.GetString(),
                    typeof(T).Name));
    }

    /// <summary>
    /// Reads the canonical object form (Strict / Lenient policies share the same property set; Lenient additionally
    /// accepts <c>"min"</c>/<c>"max"</c> aliases and defaults missing endpoint-inclusion flags to closed).
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <returns>The deserialized interval.</returns>
    /// <exception cref="JsonException">
    /// Thrown when the JSON is not an object, declares a duplicate property, mixes an <c>"empty": true</c> marker with
    /// endpoint properties, is missing a required property, carries a value that cannot be parsed as
    /// <typeparamref name="T" />, or gives a bounded side a NaN endpoint.
    /// </exception>
    private Interval<T> ReadObject(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_ExpectedObject_Interval);

        T? lower = default;
        T? upper = default;
        bool lowerInclusive = false;
        bool upperInclusive = false;
        bool lowerUnbounded = false;
        bool upperUnbounded = false;
        bool empty = false;
        bool lowerSeen = false;
        bool upperSeen = false;
        bool lowerInclusiveSeen = false;
        bool upperInclusiveSeen = false;
        bool lowerUnboundedSeen = false;
        bool upperUnboundedSeen = false;
        bool emptySeen = false;

        bool lenient = _policy == NumericsJsonPolicy.Lenient;

        while (JsonTokenReader.TryReadProperty(ref reader, s_propertyNames, out int property))
        {
            switch (property)
            {
                case LowerProperty:
                case MinProperty when lenient:
                    if (lowerSeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateLower);
                    lowerSeen = true;
                    lower = ReadEndpointValue(ref reader, NumericsJsonResourceStrings.Json_Invalid_LowerMustBeNumber);
                    break;

                case UpperProperty:
                case MaxProperty when lenient:
                    if (upperSeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateUpper);
                    upperSeen = true;
                    upper = ReadEndpointValue(ref reader, NumericsJsonResourceStrings.Json_Invalid_UpperMustBeNumber);
                    break;

                case LowerInclusiveProperty:
                    if (lowerInclusiveSeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateLowerInclusive);
                    lowerInclusiveSeen = true;
                    lowerInclusive = JsonTokenReader.ReadBoolean(ref reader, "lowerInclusive");
                    break;

                case UpperInclusiveProperty:
                    if (upperInclusiveSeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateUpperInclusive);
                    upperInclusiveSeen = true;
                    upperInclusive = JsonTokenReader.ReadBoolean(ref reader, "upperInclusive");
                    break;

                case LowerUnboundedProperty:
                    if (lowerUnboundedSeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateLowerUnbounded);
                    lowerUnboundedSeen = true;
                    lowerUnbounded = JsonTokenReader.ReadBoolean(ref reader, "lowerUnbounded");
                    break;

                case UpperUnboundedProperty:
                    if (upperUnboundedSeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateUpperUnbounded);
                    upperUnboundedSeen = true;
                    upperUnbounded = JsonTokenReader.ReadBoolean(ref reader, "upperUnbounded");
                    break;

                case EmptyProperty:
                    if (emptySeen)
                        throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_DuplicateEmpty);
                    emptySeen = true;
                    empty = JsonTokenReader.ReadBoolean(ref reader, "empty");
                    break;

                default:
                    reader.Skip();
                    break;
            }
        }

        // An "unbounded": false marker is treated as "this side is not unbounded"; an unbounded side takes precedence
        // over any endpoint value that accompanies it.
        bool lowerIsUnbounded = lowerUnboundedSeen && lowerUnbounded;
        bool upperIsUnbounded = upperUnboundedSeen && upperUnbounded;

        if (emptySeen && empty)
        {
            return lowerSeen || upperSeen || lowerInclusiveSeen || upperInclusiveSeen || lowerIsUnbounded || upperIsUnbounded
                ? throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_EmptyIntervalExtraProperties)
                : Interval<T>.Empty;
        }

        if (!lowerIsUnbounded && !lowerSeen)
            throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_MissingLower);

        if (!upperIsUnbounded && !upperSeen)
            throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_MissingUpper);

        // NaN parses as a value of a floating-point T but is unordered, so Interval<T> rejects it as an endpoint with
        // ArgumentException; report it here as malformed JSON instead. A value beside an unbounded marker is ignored.
        if (!lowerIsUnbounded && T.IsNaN(lower!))
            throw new JsonException(FormatEndpointNaNMessage("lower"));

        if (!upperIsUnbounded && T.IsNaN(upper!))
            throw new JsonException(FormatEndpointNaNMessage("upper"));

        bool resolvedLowerInclusive = false;
        bool resolvedUpperInclusive = false;

        if (!lowerIsUnbounded)
        {
            if (lenient)
            {
                resolvedLowerInclusive = !lowerInclusiveSeen || lowerInclusive;
            }
            else
            {
                if (!lowerInclusiveSeen)
                    throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_MissingLowerInclusive);
                resolvedLowerInclusive = lowerInclusive;
            }
        }

        if (!upperIsUnbounded)
        {
            if (lenient)
            {
                resolvedUpperInclusive = !upperInclusiveSeen || upperInclusive;
            }
            else
            {
                if (!upperInclusiveSeen)
                    throw new JsonException(NumericsJsonResourceStrings.Json_Invalid_MissingUpperInclusive);
                resolvedUpperInclusive = upperInclusive;
            }
        }

        if (lowerIsUnbounded && upperIsUnbounded)
            return Interval<T>.All;

        if (lowerIsUnbounded)
            return resolvedUpperInclusive ? Interval<T>.AtMost(upper!) : Interval<T>.LessThan(upper!);

        if (upperIsUnbounded)
            return resolvedLowerInclusive ? Interval<T>.AtLeast(lower!) : Interval<T>.GreaterThan(lower!);

        return new Interval<T>(lower!, upper!, resolvedLowerInclusive, resolvedUpperInclusive);
    }

    /// <summary>
    /// Formats the message reported when the endpoint read from <paramref name="propertyName" /> is NaN.
    /// </summary>
    /// <param name="propertyName">The canonical name of the endpoint property.</param>
    /// <returns>The formatted message.</returns>
    private static string FormatEndpointNaNMessage(string propertyName) =>
        string.Format(CultureInfo.CurrentCulture, NumericsJsonResourceStrings.Json_Invalid_IntervalEndpointNaN, propertyName);

    /// <summary>
    /// Reads a <typeparamref name="T" />-typed endpoint value from either a JSON number or a JSON string token, using
    /// the invariant culture so wide-magnitude or high-precision values round-trip without loss.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <param name="typeMismatchMessage">
    /// The resource message reported when the token is neither a number nor a parseable string.
    /// </param>
    /// <returns>The parsed <typeparamref name="T" /> value.</returns>
    /// <exception cref="JsonException">The token is neither a number nor a parseable numeric string.</exception>
    private static T ReadEndpointValue(ref Utf8JsonReader reader, string typeMismatchMessage) =>
        JsonTokenReader.TryParseNumber<T>(ref reader, NumberStyles.Any, out T? parsed)
            ? parsed
            : throw new JsonException(typeMismatchMessage);
}
