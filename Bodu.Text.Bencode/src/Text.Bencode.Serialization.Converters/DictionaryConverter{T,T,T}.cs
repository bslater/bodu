// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DictionaryConverter{T,T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Unicode;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Writer;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Converts a dictionary of <typeparamref name="TKey" /> to <typeparamref name="TValue" /> to and from a Bencode
/// dictionary, where each entry becomes a key/value pair whose byte-string key is the stringified dictionary key.
/// </summary>
/// <typeparam name="TDictionary">
/// The declared dictionary type (a concrete dictionary or a dictionary interface).
/// </typeparam>
/// <typeparam name="TKey">The key type, one of the kinds named by <see cref="DictionaryKeyKind" />.</typeparam>
/// <typeparam name="TValue">The value type.</typeparam>
/// <remarks>
/// <para>
/// Bencode dictionary keys are byte strings, so a non-string key is converted to round-trippable invariant-culture text
/// on write and parsed back on read: integers use decimal text, <see cref="Guid" /> uses the hyphenated "D" format,
/// <see cref="bool" /> uses <c>True</c>/<c>False</c>, and <see cref="char" /> uses a single-character string. The
/// writer's canonical ordering applies to the stringified keys, so entries are emitted in ascending bytewise order of
/// their text form. A key that cannot be parsed back surfaces as a <see cref="BencodeSerializationException" />.
/// </para>
/// <para>
/// An enumeration key is read and written as System.Text.Json reads and writes an enumeration used as a property name,
/// through <see cref="IEnumKeyConverter{T}" />. When the options resolve a <see cref="BencodeStringEnumConverter" />
/// for the key type, keys follow its names, its naming policy and its rule for integer values; otherwise keys use the
/// members' names, honoring <see cref="StringEnumMemberNameAttribute" />, with no naming policy, and integer text
/// binds. A member is written by its name and a combination of flags by its flags' names joined by <c>", "</c>; any
/// other value is written as its decimal text. A name binds as written, and the name of a member that
/// <see cref="StringEnumMemberNameAttribute" /> does not rename also binds in any case.
/// </para>
/// <para>
/// Bencode has no null token, so an entry whose value is <see langword="null" /> is omitted from the output rather than
/// written with a placeholder.
/// </para>
/// </remarks>
internal sealed partial class DictionaryConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TDictionary, TKey, TValue>
    : BencodeConverter<TDictionary>
    where TDictionary : class
    where TKey : notnull
{
    /// <inheritdoc />
    public override TDictionary Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options)
    {
        if (reader.TokenType != BencodeTokenType.StartDictionary)
        {
            throw new BencodeSerializationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_ExpectedDictionary, reader.TokenType),
                reader.TokenStartIndex);
        }

        Dictionary<TKey, TValue> entries = [];
        while (reader.Read() && reader.TokenType != BencodeTokenType.EndDictionary)
        {
            // Every key kind is read from text, and a key that is not valid UTF-8 would decode with U+FFFD, which alters
            // it and can merge it with another key, so it is refused rather than changed.
            if (!Utf8.IsValid(reader.ValueSpan))
            {
                throw new BencodeSerializationException(
                    string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_DictionaryKeyNotUtf8, reader.TokenStartIndex, typeof(TDictionary)),
                    reader.TokenStartIndex);
            }

            TKey key = ParseKey(reader.GetString());
            reader.Read();
            entries[key] = (TValue)_valueConverter.ReadAsObject(ref reader, typeof(TValue), options)!;
        }

        return Materialize(entries);
    }

    /// <inheritdoc />
    public override void Write(Utf8BencodeWriter writer, TDictionary value, BencodeSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        BencodeWriteStack? state = writer.WriteStack;
        if (state is { HasFailure: true })
            return;

        if (state is not null && writer.CurrentDepth >= writer.EffectiveMaxDepth)
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
            return;
        }

        writer.WriteStartDictionary();
        foreach (KeyValuePair<TKey, TValue> entry in (IEnumerable<KeyValuePair<TKey, TValue>>)value)
        {
            if (entry.Value is null)
                continue;

            writer.WritePropertyName(FormatKey(entry.Key));
            _valueConverter.WriteAsObject(writer, entry.Value, options);
            if (state is { HasFailure: true })
                return;
        }

        writer.WriteEndDictionary();
    }
}
