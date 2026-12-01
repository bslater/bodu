// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DictionaryConverter{T,T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Converts a dictionary of <typeparamref name="TKey" /> to <typeparamref name="TValue" /> to and from a TOML table,
/// where each entry becomes a key/value pair whose table key is the stringified dictionary key.
/// </summary>
/// <typeparam name="TDictionary">
/// The declared dictionary type (a concrete dictionary or a dictionary interface).
/// </typeparam>
/// <typeparam name="TKey">The key type, one of the kinds named by <see cref="DictionaryKeyKind" />.</typeparam>
/// <typeparam name="TValue">The value type.</typeparam>
/// <remarks>
/// <para>
/// TOML table keys are strings, so a non-string key is converted to round-trippable invariant-culture text on write and
/// parsed back on read: integers use decimal text, <see cref="Guid" /> uses the hyphenated "D" format,
/// <see cref="bool" /> uses <c>True</c>/<c>False</c>, and <see cref="char" /> uses a single-character string. Entries
/// are written in the dictionary's enumeration (insertion) order - TOML output preserves document order, so the
/// stringified keys are <b>not</b> sorted, in contrast to the canonical bytewise key ordering of the Bencode twin. The
/// writer quotes a stringified key only when it does not match the bare-key grammar. A key that cannot be parsed back
/// surfaces as a <see cref="TomlSerializationException" />.
/// </para>
/// <para>
/// An enumeration key is read and written as System.Text.Json reads and writes an enumeration used as a property name,
/// through <see cref="IEnumKeyConverter{T}" />. When the options resolve a <see cref="TomlStringEnumConverter" /> for
/// the key type, keys follow its names, its naming policy and its rule for integer values; otherwise keys use the
/// members' names, honoring <see cref="StringEnumMemberNameAttribute" />, with no naming policy, and integer text
/// binds. A member is written by its name and a combination of flags by its flags' names joined by <c>", "</c>; any
/// other value is written as its decimal text. A name binds as written, and the name of a member that
/// <see cref="StringEnumMemberNameAttribute" /> does not rename also binds in any case.
/// </para>
/// <para>
/// TOML has no null, so an entry whose value is <see langword="null" /> is omitted from the output rather than written
/// with a placeholder.
/// </para>
/// </remarks>
internal sealed partial class DictionaryConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TDictionary, TKey, TValue>
    : TomlConverter<TDictionary>
    where TDictionary : class
    where TKey : notnull
{
    /// <inheritdoc />
    public override TDictionary Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options)
    {
        if (reader.TokenType != TomlTokenType.StartTable)
        {
            throw new TomlSerializationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ExpectedTable, reader.TokenType));
        }

        Dictionary<TKey, TValue> entries = [];
        while (reader.Read() && reader.TokenType != TomlTokenType.EndTable)
        {
            string keyText = reader.GetString();
            TKey key = ParseKey(keyText);
            reader.Read();
            try
            {
                entries[key] = _valueConverter.Read(ref reader, options);
            }
            catch (TomlSerializationException ex)
            {
                ex.Path = TomlSerializationException.CombinePath(keyText, ex.Path);
                reader.StampPosition(ex);
                throw;
            }
        }

        return Materialize(entries);
    }

    /// <inheritdoc />
    public override void Write(Utf8TomlWriter writer, TDictionary value, TomlSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        TomlWriteStack? state = writer.WriteStack;
        if (state is { HasFailure: true })
            return;

        if (state is not null && !state.TryEnterReference(value))
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_CycleDetected, typeof(TDictionary)));
            return;
        }

        try
        {
            if (state is not null && writer.Depth >= writer.EffectiveMaxDepth)
            {
                state.SetFailure(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
                return;
            }

            // A dictionary whose distinct keys cannot share a text writes them as such, so the writer need not compare
            // each with the others while the table holds only them.
            bool distinct = HasDistinctKeyTexts(value);
            writer.WriteStartTable();
            foreach (KeyValuePair<TKey, TValue> entry in EntryEnumerator<TKey, TValue>.Create(value))
            {
                if (entry.Value is null)
                    continue;

                string keyText = FormatKey(entry.Key);
                if (distinct)
                    writer.WriteDistinctPropertyName(keyText);
                else
                    writer.WritePropertyName(keyText);

                // A failure recorded while the value was written takes the entry's key onto its path as the write
                // unwinds.
                _valueConverter.Write(writer, entry.Value, options);
                if (state is { HasFailure: true })
                {
                    state.PrependPath(keyText);
                    return;
                }
            }

            writer.WriteEndTable();
        }
        finally
        {
            if (state is not null)
                state.ExitReference(value);
        }
    }

    /// <summary>
    /// Determines whether no two of a dictionary's keys can be written as the same text.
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
