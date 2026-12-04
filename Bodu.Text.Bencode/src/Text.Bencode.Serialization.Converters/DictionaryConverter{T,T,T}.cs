// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DictionaryConverter{T,T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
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
    /// <summary>The comparison that orders a string-keyed dictionary's entries by the UTF-8 bytes of their keys, as the writer orders keys.</summary>
    private static readonly Comparison<KeyValuePair<string, TValue>> s_keyOrder = static (left, right) => BencodeKeyOrder.Compare(left.Key, right.Key);

    /// <summary>Whether the values' converter takes part in speculative writes: <c>1</c> when it does, <c>-1</c> when it does not, and <c>0</c> until a write first asks.</summary>
    private int _valueSupportsSpeculation;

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
            entries[key] = _valueConverter.Read(ref reader, options);
        }

        return Materialize(entries);
    }

    /// <inheritdoc />
    /// <remarks>
    /// <para>
    /// A dictionary of exactly <see cref="Dictionary{TKey, TValue}" /> keyed by <see cref="string" />, whose values'
    /// converter takes part in speculative writes, is written with its entries sorted by the UTF-8 bytes of their keys
    /// beforehand, straight through, rather than recorded and sorted when it closes. Such a write is speculative: two
    /// keys that encode to the same bytes, a failure, or a value that turns out to need code of the caller's withdraw
    /// it, and the dictionary is written again in enumeration order, which fails, or runs the code, exactly where it
    /// always has.
    /// </para>
    /// <para>
    /// Inside another speculative write a dictionary is written only when it is exactly a
    /// <see cref="Dictionary{TKey, TValue}" />, whose enumeration is the framework's own, and its values' converter
    /// takes part in speculative writes.
    /// </para>
    /// </remarks>
    public override void Write(Utf8BencodeWriter writer, TDictionary value, BencodeSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        BencodeWriteStack state = writer.WriteStack;
        if (state.HasFailure)
            return;

        if (state.IsAttached && writer.CurrentDepth >= writer.EffectiveMaxDepth)
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
            return;
        }

        bool speculative = state.IsAttached && CanWriteSpeculatively(value, options);
        if (state.IsSpeculating)
        {
            if (!speculative)
            {
                state.AbandonSpeculation();
                return;
            }

            if (_keyKind == DictionaryKeyKind.String)
                _ = WriteInKeyOrder(writer, (Dictionary<string, TValue>)(object)value, options);
            else
                WriteInEnumerationOrder(writer, value, options);

            return;
        }

        if (speculative && _keyKind == DictionaryKeyKind.String && TryWriteSpeculatively(writer, (Dictionary<string, TValue>)(object)value, options))
            return;

        WriteInEnumerationOrder(writer, value, options);
    }

    /// <summary>
    /// Writes the dictionary's entries in enumeration order into a dictionary sorted when it closes.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The dictionary.</param>
    /// <param name="options">The serializer options.</param>
    private void WriteInEnumerationOrder(Utf8BencodeWriter writer, TDictionary value, BencodeSerializerOptions options)
    {
        BencodeWriteStack state = writer.WriteStack;

        writer.WriteStartDictionary();
        foreach (KeyValuePair<TKey, TValue> entry in new EntryEnumerator<TKey, TValue>((IEnumerable<KeyValuePair<TKey, TValue>>)value))
        {
            if (entry.Value is null)
                continue;

            writer.WritePropertyName(FormatKey(entry.Key));
            _valueConverter.Write(writer, entry.Value, options);
            if (state.HasFailure)
                return;
        }

        writer.WriteEndDictionary();
    }

    /// <summary>
    /// Writes the dictionary with its entries in canonical key order as a speculative write, withdrawing it when the
    /// write is abandoned.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The dictionary.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// <see langword="true" /> when the dictionary was written; <see langword="false" /> when the write was abandoned
    /// and withdrawn, and the dictionary is still to be written.
    /// </returns>
    /// <remarks>
    /// A <see cref="BencodeSerializationException" /> thrown during the write also withdraws it: no code of the
    /// caller's runs in a speculative write, so the exception comes from the library, and the enumeration-order write
    /// that follows throws it again, or the failure it meets first, where that write meets it.
    /// </remarks>
    private bool TryWriteSpeculatively(Utf8BencodeWriter writer, Dictionary<string, TValue> value, BencodeSerializerOptions options)
    {
        BencodeWriteStack state = writer.WriteStack;
        Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();

        bool written = false;
        state.BeginSpeculation();
        try
        {
            written = WriteInKeyOrder(writer, value, options);
        }
        catch (BencodeSerializationException)
        {
            // The enumeration-order write that follows reproduces the failure where it arises.
        }
        finally
        {
            state.EndSpeculation();
        }

        if (!written)
            writer.Rollback(in checkpoint);

        return written;
    }

    /// <summary>
    /// Writes a string-keyed dictionary's entries in ascending order of their keys' UTF-8 bytes into a dictionary whose
    /// keys therefore arrive in order.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The dictionary.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// <see langword="true" /> when the dictionary was written; <see langword="false" /> when the write stopped.
    /// </returns>
    /// <remarks>
    /// The entries whose value is <see langword="null" />, which Bencode omits, are left out before sorting, as the
    /// enumeration-order write skips them before writing their keys. The entries are gathered into an array rented from
    /// the pool, which is cleared and returned after the write, so the write allocates nothing in steady state.
    /// </remarks>
    private bool WriteInKeyOrder(Utf8BencodeWriter writer, Dictionary<string, TValue> value, BencodeSerializerOptions options)
    {
        BencodeWriteStack state = writer.WriteStack;

        KeyValuePair<string, TValue>[] rented = ArrayPool<KeyValuePair<string, TValue>>.Shared.Rent(Math.Max(value.Count, 1));
        int count = 0;
        try
        {
            bool sorted = true;
            foreach (KeyValuePair<string, TValue> entry in value)
            {
                if (entry.Value is null)
                    continue;

                if (count == rented.Length)
                    rented = GrowEntries(rented, count);

                sorted = sorted && (count == 0 || BencodeKeyOrder.Compare(rented[count - 1].Key, entry.Key) <= 0);
                rented[count++] = entry;
            }

            // Entries already in key order, as a dictionary filled in that order holds them, need no sort.
            Span<KeyValuePair<string, TValue>> entries = rented.AsSpan(0, count);
            if (!sorted)
                entries.Sort(s_keyOrder);

            writer.WriteStartPresortedDictionary();
            foreach (KeyValuePair<string, TValue> entry in entries)
            {
                writer.WritePropertyName(entry.Key.AsSpan());
                _valueConverter.Write(writer, entry.Value, options);
                if (state.HasFailure)
                    return false;
            }

            writer.WriteEndDictionary();
            return !state.HasFailure;
        }
        finally
        {
            rented.AsSpan(0, count).Clear();
            ArrayPool<KeyValuePair<string, TValue>>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Rents a larger array for a dictionary's entries, copying the gathered entries and returning the outgrown array,
    /// cleared, to the pool.
    /// </summary>
    /// <param name="rented">The full array.</param>
    /// <param name="count">The number of entries gathered into it.</param>
    /// <returns>The larger array.</returns>
    /// <remarks>
    /// A dictionary holds no more entries than its count while it is enumerated, so only one that another thread
    /// changes between reading its count and enumerating it grows the array.
    /// </remarks>
    private static KeyValuePair<string, TValue>[] GrowEntries(KeyValuePair<string, TValue>[] rented, int count)
    {
        KeyValuePair<string, TValue>[] larger = ArrayPool<KeyValuePair<string, TValue>>.Shared.Rent(rented.Length * 2);
        rented.AsSpan(0, count).CopyTo(larger);
        rented.AsSpan(0, count).Clear();
        ArrayPool<KeyValuePair<string, TValue>>.Shared.Return(rented);
        return larger;
    }

    /// <summary>
    /// Determines whether the dictionary may be written inside a speculative write: it is exactly a
    /// <see cref="Dictionary{TKey, TValue}" />, whose enumeration is the framework's own, and its values' converter
    /// takes part in speculative writes.
    /// </summary>
    /// <param name="value">The dictionary.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns><see langword="true" /> when the dictionary may be written speculatively.</returns>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "The values' converter was resolved by the options' converter pipeline, which requires unreferenced code itself, when this converter was created; a nullable values' converter is asked for the underlying type's converter, which that pipeline resolved and cached then.")]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "The values' converter was resolved by the options' converter pipeline, which requires dynamic code itself, when this converter was created; a nullable values' converter is asked for the underlying type's converter, which that pipeline resolved and cached then.")]
    private bool CanWriteSpeculatively(TDictionary value, BencodeSerializerOptions options)
    {
        if (value.GetType() != typeof(Dictionary<TKey, TValue>))
            return false;

        // The answer depends only on the value converter and the options, which resolved it, so it is kept.
        int supported = _valueSupportsSpeculation;
        if (supported == 0)
            _valueSupportsSpeculation = supported = SpeculativeWrite.Supports(_valueConverter.Converter, options) ? 1 : -1;

        return supported > 0;
    }
}
