// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DictionaryConverter{T,T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts a dictionary of <typeparamref name="TKey" /> to <typeparamref name="TValue" /> to and from a YAML mapping,
/// where each entry becomes a key/value pair whose mapping key is the entry key's invariant text.
/// </summary>
/// <typeparam name="TDictionary">
/// The declared dictionary type (a concrete dictionary or a dictionary interface).
/// </typeparam>
/// <typeparam name="TKey">The key type, one of the kinds named by <see cref="DictionaryKeyKind" />.</typeparam>
/// <typeparam name="TValue">The value type.</typeparam>
/// <remarks>
/// <para>
/// YAML mapping keys are strings, so a non-string key is converted to its round-trippable invariant-culture text on
/// write and parsed back on read. Distinct keys whose string forms collide are rejected with
/// <see cref="YamlSerializationException" />, so the serializer never emits a document its own parser would reject as a
/// duplicate key. An entry whose value is <see langword="null" /> writes the YAML null scalar - YAML, unlike its
/// sibling formats, has a native null form.
/// </para>
/// <para>
/// An enumeration key is read and written as System.Text.Json reads and writes an enumeration used as a property name,
/// through <see cref="IEnumKeyConverter{T}" />. When the options resolve a <see cref="YamlStringEnumConverter" /> for
/// the key type, keys follow its names, its naming policy and its rule for integer values; otherwise keys use the
/// members' names, honoring <see cref="StringEnumMemberNameAttribute" />, with no naming policy, and integer text
/// binds. A key is written by name whatever <see cref="YamlSerializerOptions.WriteEnumsAsStrings" /> says: a member by
/// its name, a combination of flags by its flags' names joined by <c>", "</c>, and any other value as its decimal text.
/// A name binds as written, and the name of a member that <see cref="StringEnumMemberNameAttribute" /> does not rename
/// also binds in any case. A key that names no value throws <see cref="YamlSerializationException" />.
/// </para>
/// </remarks>
internal sealed partial class DictionaryConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TDictionary, TKey, TValue>
    : YamlConverter<TDictionary>
    where TDictionary : class
    where TKey : notnull
{
    /// <inheritdoc />
    public override TDictionary Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
    {
        if (reader.TokenType == YamlTokenType.Null)
            return null!;

        if (reader.TokenType != YamlTokenType.StartMapping)
            throw new YamlSerializationException(YamlResourceStrings.Op_Invalid_YamlExpectedMapping);

        Dictionary<TKey, TValue> entries = [];
        while (reader.Read() && reader.TokenType != YamlTokenType.EndMapping)
        {
            string keyText = reader.GetString();
            TKey key = ParseKey(keyText);
            reader.Read();
            entries[key] = ChildBinder.Read(ref reader, _valueConverter, options, keyText);
        }

        return Materialize(entries);
    }

    /// <inheritdoc />
    public override void Write(Utf8YamlWriter writer, TDictionary value, YamlSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        YamlWriteStack? state = writer.WriteStack;
        if (state is not null && !state.TryEnterReference(value))
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlCycleDetected, value.GetType()));
            return;
        }

        // The set that detects two keys with the same text is reused across the write's dictionaries. A dictionary
        // whose distinct keys cannot share a text needs none.
        HashSet<string>? seen = HasDistinctKeyTexts(value) ? null : state?.RentKeySet() ?? new HashSet<string>(StringComparer.Ordinal);

        // A value written as one scalar records no failure, so its key, which only a failure's path reads, is not
        // tracked.
        YamlWriteStack? pathState = _valueConverter.Converter.WritesScalar ? null : state;
        try
        {
            writer.WriteStartMapping();
            foreach (KeyValuePair<TKey, TValue> entry in new EntryEnumerator<TKey, TValue>((IEnumerable<KeyValuePair<TKey, TValue>>)value))
            {
                if (state is { HasFailure: true })
                    break;

                string keyText = FormatKey(entry.Key);
                if (seen is not null && !seen.Add(keyText))
                {
                    throw new YamlSerializationException(string.Format(
                        CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlDuplicateDictionaryKey, keyText));
                }

                pathState?.PushPath(keyText);
                writer.WritePropertyName(keyText);
                _valueConverter.Write(writer, entry.Value, options);
                pathState?.PopPath();
            }

            if (state is { HasFailure: true })
                return;

            writer.WriteEndMapping();
        }
        finally
        {
            if (state is not null)
            {
                state.ExitReference(value);
                if (seen is not null)
                    state.ReturnKeySet(seen);
            }
        }
    }

    /// <summary>
    /// Determines whether no two of a dictionary's keys can be written as the same text, so the check for a repeated
    /// key text can be skipped.
    /// </summary>
    /// <param name="value">The dictionary.</param>
    /// <returns>
    /// <see langword="true" /> when the dictionary is exactly a <see cref="Dictionary{TKey, TValue}" /> whose comparer
    /// is one of the framework's, under which keys with the same text are equal, and its keys' text is their invariant
    /// text, which differs for different keys; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The dictionary holds keys that differ under its comparer, and the framework's comparers find two identical
    /// strings, or two equal values, equal, so the keys of such a dictionary are different values and their texts
    /// differ. An enumeration's key is written by its name, which a naming policy could give two values alike, so it is
    /// always checked.
    /// </remarks>
    private bool HasDistinctKeyTexts(TDictionary value)
    {
        if (_keyKind == DictionaryKeyKind.Enum || value.GetType() != typeof(Dictionary<TKey, TValue>))
            return false;

        IEqualityComparer<TKey> comparer = ((Dictionary<TKey, TValue>)(object)value).Comparer;
        if (ReferenceEquals(comparer, EqualityComparer<TKey>.Default))
            return true;

        return typeof(TKey) == typeof(string)
            && (ReferenceEquals(comparer, StringComparer.Ordinal)
                || ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase)
                || ReferenceEquals(comparer, StringComparer.InvariantCulture)
                || ReferenceEquals(comparer, StringComparer.InvariantCultureIgnoreCase));
    }
}
