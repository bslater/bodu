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
internal sealed class DictionaryConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TDictionary, TKey, TValue>
    : BencodeConverter<TDictionary>
    where TDictionary : class
    where TKey : notnull
{
    /// <summary>The converter for the value type.</summary>
    private readonly BencodeConverter _valueConverter;

    /// <summary>The kind of key conversion applied between <typeparamref name="TKey" /> and the byte-string dictionary key.</summary>
    private readonly DictionaryKeyKind _keyKind;

    /// <summary>Indicates whether the declared type is a concrete dictionary that must be instantiated and populated.</summary>
    private readonly bool _concrete;

    /// <summary>Reads and writes an enumeration key, or <see langword="null" /> when <typeparamref name="TKey" /> is not an enumeration.</summary>
    private readonly IEnumKeyConverter<TKey>? _enumKeys;

    /// <summary>
    /// Initializes a new instance of the <see cref="DictionaryConverter{TDictionary, TKey, TValue}" /> class.
    /// </summary>
    /// <param name="valueConverter">The converter for the value type.</param>
    /// <param name="keyKind">The kind of key conversion to apply.</param>
    /// <param name="concrete">Whether the declared type is a concrete dictionary.</param>
    /// <param name="enumKeys">
    /// The converter that reads and writes an enumeration key, or <see langword="null" /> when
    /// <typeparamref name="TKey" /> is not an enumeration.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="valueConverter" /> is <see langword="null" />, or when <paramref name="keyKind" />
    /// is <see cref="DictionaryKeyKind.Enum" /> and <paramref name="enumKeys" /> is <see langword="null" />.
    /// </exception>
    public DictionaryConverter(BencodeConverter valueConverter, DictionaryKeyKind keyKind, bool concrete, IEnumKeyConverter<TKey>? enumKeys)
    {
        ThrowHelper.ThrowIfNull(valueConverter);
        if (keyKind == DictionaryKeyKind.Enum) ThrowHelper.ThrowIfNull(enumKeys);

        _valueConverter = valueConverter;
        _keyKind = keyKind;
        _concrete = concrete;
        _enumKeys = enumKeys;
    }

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

    /// <summary>
    /// Converts a dictionary key to its byte-string text form.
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
    /// Parses a byte-string dictionary key back to <typeparamref name="TKey" />.
    /// </summary>
    /// <param name="text">The key text read from the document.</param>
    /// <returns>The parsed key.</returns>
    /// <exception cref="BencodeSerializationException">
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
    /// Builds a <see cref="BencodeSerializationException" /> reporting that <paramref name="text" /> is not a valid
    /// representation of <typeparamref name="TKey" />.
    /// </summary>
    /// <param name="text">The offending key text.</param>
    /// <param name="inner">The underlying parse failure, when one is available.</param>
    /// <returns>The serialization exception to throw.</returns>
    private static BencodeSerializationException KeyParseException(string text, Exception? inner = null) =>
        new(
            string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_DictionaryKeyParse, text, typeof(TKey)),
            inner);

    /// <summary>
    /// Materializes the declared dictionary type from the read entries.
    /// </summary>
    /// <param name="entries">The read entries.</param>
    /// <returns>The materialized dictionary.</returns>
    private TDictionary Materialize(Dictionary<TKey, TValue> entries)
    {
        if (!_concrete)
            return (TDictionary)(object)entries;

        TDictionary instance = Activator.CreateInstance<TDictionary>()!;
        var dictionary = (IDictionary<TKey, TValue>)instance;
        foreach (KeyValuePair<TKey, TValue> entry in entries)
            dictionary[entry.Key] = entry.Value;

        return instance;
    }
}
