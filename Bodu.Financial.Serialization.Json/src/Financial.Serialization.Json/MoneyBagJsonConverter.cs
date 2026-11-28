// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MoneyBagJsonConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bodu.Financial.Currencies;

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Converts a <see cref="MoneyBag" /> to and from JSON using the policy supplied at construction.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="FinancialJsonPolicy.Strict" /> and <see cref="FinancialJsonPolicy.Lenient" /> use the canonical wrapper
/// form <c>{ "balances": { "AUD": 12.34, "USD": 56.78 } }</c>. <see cref="FinancialJsonPolicy.Compact" /> drops the
/// wrapper and emits a flat ISO-code-to-amount map (<c>{ "AUD": 12.34, "USD": 56.78 }</c>); this is the natural minimal
/// shape when the consumer already knows the payload is a bag.
/// </para>
/// <para>
/// When reading, every policy rejects a balances map that names the same currency twice with a
/// <see cref="JsonException" />, rather than summing the repeated balances; <see cref="FinancialJsonPolicy.Strict" />
/// and <see cref="FinancialJsonPolicy.Lenient" /> also reject a repeated <c>"balances"</c> property.
/// <see cref="FinancialJsonPolicy.Lenient" /> trims each ISO code key and converts it to uppercase before resolving the
/// currency, so keys that differ only in case or surrounding white space name the same currency.
/// </para>
/// </remarks>
public sealed class MoneyBagJsonConverter
    : JsonConverter<MoneyBag>
{
    /// <summary>The index of <c>"balances"</c> in <see cref="s_propertyNames" />.</summary>
    private const int BalancesProperty = 0;

    /// <summary>The <c>"balances"</c> property name, encoded once.</summary>
    private static readonly JsonEncodedText s_balancesName = JsonEncodedText.Encode("balances");

    /// <summary>The property names the wrapped form reads, compared ignoring case and indexed by the constants above.</summary>
    private static readonly JsonEncodedText[] s_propertyNames = [s_balancesName];

    /// <summary>The policy used by this converter instance.</summary>
    private readonly FinancialJsonPolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoneyBagJsonConverter" /> class configured for the
    /// <see cref="FinancialJsonPolicy.Strict" /> shape.
    /// </summary>
    public MoneyBagJsonConverter()
        : this(FinancialJsonPolicy.Strict)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MoneyBagJsonConverter" /> class configured for the supplied
    /// <paramref name="policy" />.
    /// </summary>
    /// <param name="policy">The serialization policy.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="policy" /> is not a defined <see cref="FinancialJsonPolicy" /> value.
    /// </exception>
    public MoneyBagJsonConverter(FinancialJsonPolicy policy)
    {
        ThrowHelper.ThrowIfEnumValueIsUndefined(policy);
        _policy = policy;
    }

    /// <inheritdoc />
    public override MoneyBag Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_ExpectedObject_MoneyBag);

        return _policy == FinancialJsonPolicy.Compact ? ReadCompactBalances(ref reader) : ReadWrappedBalances(ref reader);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, MoneyBag value, JsonSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(writer);
        ThrowHelper.ThrowIfNull(value);

        if (_policy == FinancialJsonPolicy.Compact)
        {
            writer.WriteStartObject();
            foreach (Money balance in value)
                writer.WriteNumber(IsoCurrencyCodes.GetName(balance.Code), balance.Amount);
            writer.WriteEndObject();
            return;
        }

        writer.WriteStartObject();
        writer.WriteStartObject(JsonTokenWriter.EncodedFor(writer, s_balancesName));
        foreach (Money balance in value)
            writer.WriteNumber(IsoCurrencyCodes.GetName(balance.Code), balance.Amount);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>
    /// Reads the wrapped form: an outer object whose single significant property <c>"balances"</c> contains the
    /// ISO-to-amount map. Used by <see cref="FinancialJsonPolicy.Strict" /> and
    /// <see cref="FinancialJsonPolicy.Lenient" />.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <returns>The deserialized bag.</returns>
    /// <exception cref="JsonException">The payload is malformed, or repeats the <c>"balances"</c> property.</exception>
    private MoneyBag ReadWrappedBalances(ref Utf8JsonReader reader)
    {
        List<Money> entries = new();
        bool balancesSeen = false;

        while (JsonTokenReader.TryReadProperty(ref reader, s_propertyNames, out int property))
        {
            if (property != BalancesProperty)
            {
                reader.Skip();
                continue;
            }

            if (balancesSeen)
                throw JsonTokenReader.DuplicateProperty("balances");
            balancesSeen = true;

            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_BalancesMustBeObject);

            ReadBalanceMap(ref reader, entries);
        }

        return new MoneyBag(entries);
    }

    /// <summary>
    /// Reads the compact form: a flat ISO-to-amount map directly under the outer object, with no wrapper key.
    /// </summary>
    /// <param name="reader">The reader positioned at the value to convert.</param>
    /// <returns>The deserialized bag.</returns>
    /// <exception cref="JsonException">
    /// The map is malformed, names an unknown currency, or names the same currency twice.
    /// </exception>
    private MoneyBag ReadCompactBalances(ref Utf8JsonReader reader)
    {
        List<Money> entries = new();
        ReadBalanceMap(ref reader, entries);
        return new MoneyBag(entries);
    }

    /// <summary>
    /// Reads an ISO-to-amount property map, treating every property as a balance entry. The reader must already be
    /// positioned at the <see cref="JsonTokenType.StartObject" /> token of the map.
    /// </summary>
    /// <param name="reader">The reader positioned at the map's <c>StartObject</c>.</param>
    /// <param name="entries">The list that receives the per-currency balances.</param>
    /// <exception cref="JsonException">
    /// The map is malformed, names an unknown currency, or names the same currency twice.
    /// </exception>
    private void ReadBalanceMap(ref Utf8JsonReader reader, List<Money> entries)
    {
        bool lenient = _policy == FinancialJsonPolicy.Lenient;
        int first = entries.Count;
        Span<char> buffer = stackalloc char[JsonTokenReader.StackBufferLength];

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                break;

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_ExpectedPropertyNameInBalances);

            int length = JsonTokenReader.GetValueLength(ref reader);
            Span<char> name = length <= buffer.Length ? buffer : new char[length];
            name = name[..reader.CopyString(name)];
            if (!reader.Read())
                throw new JsonException(FinancialJsonResourceStrings.Json_Invalid_UnexpectedEndInBalances);

            if (!FinancialJsonReader.TryReadDecimal(ref reader, out decimal amount))
            {
                throw new JsonException(
                    string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Json_Invalid_BalanceMustBeNumber, name.ToString()));
            }

            if (lenient)
                name = name[..LenientIsoCode.Normalize(name, name)];

            string iso = IsoCurrencyCodes.Resolve(name, out CurrencyCode code);
            if (code == CurrencyCode.None)
            {
                throw new JsonException(
                    string.Format(CultureInfo.CurrentCulture, FinancialJsonResourceStrings.Arg_Invalid_UnknownCurrencyRejected, iso));
            }

            // Every policy rejects a repeated currency: summing the repeated balances would misreport the bag.
            for (int i = first; i < entries.Count; i++)
            {
                if (entries[i].Code == code)
                    throw JsonTokenReader.DuplicateProperty(iso);
            }

            entries.Add(new Money(amount, code));
        }
    }
}
