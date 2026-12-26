// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DictionaryConverter{T,T,T}.Entries.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

// The format-neutral half of the dictionary converter: its construction, the conversion between a dictionary key and
// its text, and the materialization of the declared dictionary type from the entries the format's own part (its Read
// method, beside its Write) has read.
internal sealed partial class DictionaryConverter<TDictionary, TKey, TValue>
{
    /// <summary>The converter for the value type.</summary>
    private readonly TypedConverter<TValue> _valueConverter;

    /// <summary>The kind of key conversion applied between <typeparamref name="TKey" /> and the key's text.</summary>
    private readonly DictionaryKeyKind _keyKind;

    /// <summary>The strategy used to materialize the dictionary when reading.</summary>
    private readonly DictionaryStrategy _strategy;

    /// <summary>Reads and writes an enumeration key, or <see langword="null" /> when <typeparamref name="TKey" /> is not an enumeration.</summary>
    private readonly IEnumKeyConverter<TKey>? _enumKeys;

    /// <summary>
    /// Initializes a new instance of the <see cref="DictionaryConverter{TDictionary, TKey, TValue}" /> class.
    /// </summary>
    /// <param name="valueConverter">The converter for the value type.</param>
    /// <param name="keyKind">The kind of key conversion to apply.</param>
    /// <param name="strategy">The strategy used to materialize the dictionary.</param>
    /// <param name="enumKeys">
    /// The converter that reads and writes an enumeration key, or <see langword="null" /> when
    /// <typeparamref name="TKey" /> is not an enumeration.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="valueConverter" /> is <see langword="null" />, or when <paramref name="keyKind" />
    /// is <see cref="DictionaryKeyKind.Enum" /> and <paramref name="enumKeys" /> is <see langword="null" />.
    /// </exception>
    /// <remarks>
    /// A concrete dictionary of exactly <see cref="Dictionary{TKey, TValue}" /> is materialized as the dictionary the
    /// entries were read into, which a new dictionary filled from it, entry by entry in the same order, would only
    /// copy.
    /// </remarks>
    public DictionaryConverter(FormatConverter valueConverter, DictionaryKeyKind keyKind, DictionaryStrategy strategy, IEnumKeyConverter<TKey>? enumKeys)
    {
        ThrowHelper.ThrowIfNull(valueConverter);
        if (keyKind == DictionaryKeyKind.Enum) ThrowHelper.ThrowIfNull(enumKeys);

        _valueConverter = new TypedConverter<TValue>(valueConverter);
        _keyKind = keyKind;
        _strategy = strategy == DictionaryStrategy.ConcreteDictionary && typeof(TDictionary) == typeof(Dictionary<TKey, TValue>)
            ? DictionaryStrategy.DictionaryAssignable
            : strategy;
        _enumKeys = enumKeys;
    }

#if YAML
    /// <summary>
    /// Converts a dictionary key to its mapping-key text.
    /// </summary>
    /// <param name="key">The key to convert.</param>
    /// <returns>The key's name for an enumeration key; otherwise its invariant-culture text.</returns>
    private string FormatKey(TKey key) =>
        _keyKind == DictionaryKeyKind.Enum
            ? _enumKeys!.WriteKey(key)
            : Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>
    /// Parses a mapping key back to <typeparamref name="TKey" />: strings pass through, enumeration keys are read by
    /// name, and every other supported kind converts from its invariant text.
    /// </summary>
    /// <param name="text">The key text read from the document.</param>
    /// <returns>The parsed key.</returns>
    /// <exception cref="YamlSerializationException">
    /// Thrown when <typeparamref name="TKey" /> is an enumeration and <paramref name="text" /> names no value of it.
    /// </exception>
    private TKey ParseKey(string text) =>
        _keyKind switch
        {
            DictionaryKeyKind.String => (TKey)(object)text,
            DictionaryKeyKind.Enum => _enumKeys!.TryReadKey(text, out TKey parsedEnum)
                ? parsedEnum
                : throw new YamlSerializationException(string.Format(
                    CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlDictionaryKeyParse, text, typeof(TKey))),
            _ => (TKey)Convert.ChangeType(text, typeof(TKey), CultureInfo.InvariantCulture),
        };
#else
    /// <summary>
    /// Converts a dictionary key to the text of its key in the container.
    /// </summary>
    /// <param name="key">The key to convert.</param>
    /// <returns>The round-trippable invariant-culture text for the key.</returns>
    private string FormatKey(TKey key) =>
        _keyKind switch
        {
            DictionaryKeyKind.String => (string)(object)key,
            DictionaryKeyKind.Integer => ((IFormattable)key).ToString(null, CultureInfo.InvariantCulture),
            DictionaryKeyKind.Guid => ((Guid)(object)key).ToString("D", CultureInfo.InvariantCulture),
            DictionaryKeyKind.Enum => _enumKeys!.WriteKey(key),
            _ => key.ToString()!,
        };

    /// <summary>
    /// Parses the text of a container key back to <typeparamref name="TKey" />.
    /// </summary>
    /// <param name="text">The key text read from the document.</param>
    /// <returns>The parsed key.</returns>
    /// <exception cref="FormatSerializationException">
    /// Thrown when <paramref name="text" /> is not a valid representation of <typeparamref name="TKey" />.
    /// </exception>
    private TKey ParseKey(string text)
    {
        switch (_keyKind)
        {
            case DictionaryKeyKind.String:
                return (TKey)(object)text;

            case DictionaryKeyKind.Integer:
                // Scope the catch to the single conversion known to throw on malformed/overflowing input; an
                // InvalidCastException or ArgumentException here would indicate a converter-configuration bug and is
                // deliberately left to propagate rather than being relabelled as a bad-key input error.
                try
                {
                    return (TKey)Convert.ChangeType(text, typeof(TKey), CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException)
                {
                    throw KeyParseException(text, ex);
                }

            case DictionaryKeyKind.Enum:
                return _enumKeys!.TryReadKey(text, out TKey parsedEnum)
                    ? parsedEnum
                    : throw KeyParseException(text);

            case DictionaryKeyKind.Guid:
                return Guid.TryParseExact(text, "D", out Guid parsedGuid)
                    ? (TKey)(object)parsedGuid
                    : throw KeyParseException(text);

            case DictionaryKeyKind.Boolean:
                return bool.TryParse(text, out bool parsedBool)
                    ? (TKey)(object)parsedBool
                    : throw KeyParseException(text);

            default:
                return text.Length == 1
                    ? (TKey)(object)text[0]
                    : throw KeyParseException(text);
        }
    }

    /// <summary>
    /// Builds a <see cref="FormatSerializationException" /> reporting that <paramref name="text" /> is not a valid
    /// representation of <typeparamref name="TKey" />.
    /// </summary>
    /// <param name="text">The offending key text.</param>
    /// <param name="inner">The underlying parse failure, when one is available.</param>
    /// <returns>The serialization exception to throw.</returns>
    private static FormatSerializationException KeyParseException(string text, Exception? inner = null) =>
        new(
            string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_DictionaryKeyParse, text, typeof(TKey)),
            inner);
#endif

    /// <summary>
    /// Materializes the declared dictionary type from the read entries.
    /// </summary>
    /// <param name="entries">The read entries.</param>
    /// <returns>The materialized dictionary.</returns>
    private TDictionary Materialize(Dictionary<TKey, TValue> entries)
    {
        if (_strategy == DictionaryStrategy.DictionaryAssignable)
            return (TDictionary)(object)entries;

        if (_strategy != DictionaryStrategy.ConcreteDictionary)
            return (TDictionary)UnfillableCollections.Create(_strategy, entries);

        TDictionary instance = Activator.CreateInstance<TDictionary>()!;
        var dictionary = (IDictionary<TKey, TValue>)instance;
        foreach (KeyValuePair<TKey, TValue> entry in entries)
            dictionary[entry.Key] = entry.Value;

        return instance;
    }
}
