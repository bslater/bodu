// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DotEnvSerializer.Binder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

using Bodu.Text.DotEnv.Reader;
using Bodu.Text.DotEnv.Writer;
using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv;

public static partial class DotEnvSerializer
{
    /// <summary>The most members whose slots a read keeps on the stack; a type with more rents them.</summary>
    private const int StackMemberCount = 32;

    /// <summary>The message describing why the serializer requires unreferenced code.</summary>
    internal const string RequiresUnreferencedCodeMessage =
        "Reflection-based DotEnv serialization may require members that trimming cannot statically determine.";

    /// <summary>The message describing why the serializer requires dynamic code.</summary>
    internal const string RequiresDynamicCodeMessage =
        "Reflection-based DotEnv serialization may require runtime code generation.";

    /// <summary>
    /// Writes the DotEnv object representation of a value, dispatching between dictionary and POCO shapes.
    /// </summary>
    /// <param name="writer">The writer that receives the DotEnv bytes.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="declaredType">The declared type of the value.</param>
    /// <param name="options">The serializer options.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when the value cannot be mapped to a DotEnv object, or a member or entry holds a value that is not a
    /// scalar.
    /// </exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static void WriteValue(ref Utf8DotEnvWriter writer, object? value, Type declaredType, DotEnvSerializerOptions options)
    {
        writer.WriteStartObject();

        if (value is not null)
        {
            (value as IOnSerializing)?.OnSerializing();

            if (FlatBinding.TryGetDictionary(value, out IDictionary? dictionary, out Type? valueType))
                WriteDictionary(ref writer, dictionary, valueType, options);
            else if (IsScalarOrEnumerable(value.GetType()))
                throw new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvRootType, value.GetType()));
            else
                WritePoco(ref writer, value, options);

            (value as IOnSerialized)?.OnSerialized();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes the entries of a dictionary keyed by <see cref="string" />.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="dictionary">The dictionary to write.</param>
    /// <param name="valueType">The dictionary value type.</param>
    /// <param name="options">The serializer options.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when an entry that is written holds a value that is not a scalar, or has a key the reader would not read
    /// back.
    /// </exception>
    private static void WriteDictionary(ref Utf8DotEnvWriter writer, IDictionary dictionary, Type valueType, DotEnvSerializerOptions options)
    {
        FlatScalarKind valueKind = InvariantScalarCodec.Classify(valueType);

        foreach (DictionaryEntry entry in dictionary)
        {
            if (FlatBinding.ShouldSkipDictionaryValue(entry.Value, options.DefaultIgnoreCondition))
                continue;

            string key = Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty;
            ThrowIfNotScalar(entry.Value, valueType, valueKind, key);

            WriteKey(ref writer, key);
            writer.WriteString(ValueToString(entry.Value));
        }
    }

    /// <summary>
    /// Throws when the value of a member or dictionary entry is not a scalar, which no DotEnv value reads back as, so
    /// that it is not written as its <see cref="object.ToString" /> text.
    /// </summary>
    /// <param name="value">The value to write.</param>
    /// <param name="declaredType">The declared type of the member or of the dictionary's values.</param>
    /// <param name="declaredKind">The scalar kind of <paramref name="declaredType" />.</param>
    /// <param name="key">The key the value would be written under.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when <paramref name="declaredType" /> is not a scalar and not <see cref="object" />, whatever the value,
    /// or is <see cref="object" /> and the value is not <see langword="null" /> or a scalar.
    /// </exception>
    private static void ThrowIfNotScalar(object? value, Type declaredType, FlatScalarKind declaredKind, string key)
    {
        if (InvariantScalarCodec.GetUnmappedType(value, declaredType, declaredKind) is { } unmapped)
            throw new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvValueNotScalar, key, unmapped));
    }

    /// <summary>
    /// Writes a key, translating the writer's refusal of a key that would not read back into the serializer's
    /// exception.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="key">The key to write.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when <paramref name="key" /> is not a key the reader reads back; the writer's
    /// <see cref="ArgumentException" /> is the inner exception.
    /// </exception>
    private static void WriteKey(ref Utf8DotEnvWriter writer, string key)
    {
        try
        {
            writer.WritePropertyName(key);
        }
        catch (ArgumentException ex) when (ex.GetType() == typeof(ArgumentException))
        {
            throw new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvUnwritableKey, key), ex);
        }
    }

    /// <summary>
    /// Writes the mapped public members of a POCO.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The object to write.</param>
    /// <param name="options">The serializer options.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when two members map to one key, when a member's type is not a scalar, or when a member that is written
    /// holds a value that is not a scalar or has a name the reader would not read back.
    /// </exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static void WritePoco(ref Utf8DotEnvWriter writer, object value, DotEnvSerializerOptions options)
    {
        // The type is checked whole before any member is written, whatever the members hold, as reading checks it.
        ThrowIfAnyMemberIsNotScalar(value.GetType(), options);

        Span<byte> utf8 = stackalloc byte[FlatMemberAccessor.Utf8BufferLength];
        foreach (FlatMemberDescriptor member in GetMembers(value.GetType(), options))
        {
            if (!member.CanRead)
                continue;

            if (member.GetAccessor() is { } accessor)
            {
                WriteScalarMember(ref writer, value, member, accessor, options, utf8);
                continue;
            }

            object? memberValue = member.GetValue(value);

            if (FlatBinding.ShouldSkipOnWrite(memberValue, member.MemberType, member.IgnoreCondition, options.DefaultIgnoreCondition))
                continue;

            ThrowIfNotScalar(memberValue, member.MemberType, member.ScalarKind, member.Name);

            WriteKey(ref writer, member.Name);
            writer.WriteString(ValueToString(memberValue, member.ScalarKind));
        }
    }

    /// <summary>
    /// Writes a scalar member through its typed accessor: the value is read and formatted without boxing, and a key and
    /// value that need no checking are written in one line.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The object that holds the member.</param>
    /// <param name="member">The readable scalar member.</param>
    /// <param name="accessor">The member's typed accessor.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="utf8">
    /// A buffer of <see cref="FlatMemberAccessor.Utf8BufferLength" /> bytes for the value's text.
    /// </param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when the member's name is not a key the reader reads back.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The value is read, and the ignore condition applied, before the key is written, and a name the writer refuses is
    /// refused by the writer itself, so the member is written, or fails, at the same point and with the same exception
    /// as through reflection.
    /// </para>
    /// <para>
    /// A text value of plain ASCII is written by narrowing its characters, which writes the bytes encoding it would and
    /// asks the destination for the same buffer.
    /// </para>
    /// </remarks>
    private static void WriteScalarMember(ref Utf8DotEnvWriter writer, object value, FlatMemberDescriptor member, FlatMemberAccessor accessor, DotEnvSerializerOptions options, scoped Span<byte> utf8)
    {
        IgnoreCondition condition = member.IgnoreCondition ?? options.DefaultIgnoreCondition;
        FlatFormatResult result = accessor.Format(value, condition, InvariantScalarCodec.Policy.Configuration, utf8, out int length, out string? text);
        if (result == FlatFormatResult.Skipped)
            return;

        if (IsWritableKey(member))
        {
            if (result == FlatFormatResult.Utf8)
                writer.WritePlainEntry(member.NameUtf8, utf8[..length]);
            else if (Utf8DotEnvWriter.IsPlainAscii(text!))
                writer.WriteAsciiEntry(member.NameUtf8, text!);
            else
                writer.WriteStringEntry(member.NameUtf8, text!);

            return;
        }

        // The writer refuses the name, as it always has, before anything of the entry is written.
        WriteKey(ref writer, member.Name);
        if (result == FlatFormatResult.Utf8)
            writer.WritePlainValue(utf8[..length]);
        else
            writer.WriteString(text!);
    }

    /// <summary>
    /// Determines whether the writer writes a member's name as a key, keeping the verdict on the member.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns>
    /// <see langword="true" /> when the name is a key the reader reads back; <see langword="false" /> when the writer
    /// refuses it.
    /// </returns>
    private static bool IsWritableKey(FlatMemberDescriptor member)
    {
        int state = member.KeyState;
        if (state == 0)
        {
            state = Utf8DotEnvWriter.IsKey(member.Name) ? FlatMemberDescriptor.KeyAccepted : FlatMemberDescriptor.KeyRefused;
            member.KeyState = state;
        }

        return state == FlatMemberDescriptor.KeyAccepted;
    }

    /// <summary>
    /// Checks, before any input is read, that a type can hold a DotEnv document: that it is a string-keyed dictionary,
    /// or an object every member of which is a scalar or <see cref="object" />.
    /// </summary>
    /// <param name="targetType">The type to read the document into.</param>
    /// <param name="options">The read-only serializer options.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when <paramref name="targetType" /> is a scalar or a collection, when two of its members map to one key,
    /// or when a member's type is neither a scalar nor <see cref="object" />.
    /// </exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    private static void ThrowIfNotReadable(Type targetType, DotEnvSerializerOptions options)
    {
        if (FlatBinding.TryGetStringKeyedDictionary(targetType, out _))
            return;

        if (IsScalarOrEnumerable(targetType))
            throw new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvRootType, targetType));

        // A nullable structure is read into the structure, so the structure's members are checked.
        ThrowIfAnyMemberIsNotScalar(Nullable.GetUnderlyingType(targetType) ?? targetType, options);
    }

    /// <summary>
    /// Throws when a member of a type, readable, writable or both, is of a type that is neither a scalar nor
    /// <see cref="object" />, so that the type is rejected whole, by <c>Serialize</c> and <c>Deserialize</c> alike,
    /// whatever its members hold and whatever the ignore condition.
    /// </summary>
    /// <param name="type">The object type.</param>
    /// <param name="options">The read-only serializer options.</param>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when two members of <paramref name="type" /> map to one key, or a member's type is neither a scalar nor
    /// <see cref="object" />.
    /// </exception>
    /// <remarks>
    /// Such a member has no DotEnv value that reads back as it, so writing it would give the value's
    /// <see cref="object.ToString" /> text and reading its key would fail, as INI rejects such a member, and as
    /// <c>System.Text.Json</c> rejects a member type it cannot convert, in both directions. A member declared as
    /// <see cref="object" /> passes here and is tested on its value as it is written. A type that passes is remembered
    /// by the options, so it is checked once per options instance; one that fails is checked, and fails, every time.
    /// </remarks>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    private static void ThrowIfAnyMemberIsNotScalar(Type type, DotEnvSerializerOptions options)
    {
        if (options.CheckedTypes.ContainsKey(type))
            return;

        foreach (FlatMemberDescriptor member in GetMembers(type, options))
            ThrowIfNotScalar(null, member.MemberType, member.ScalarKind, member.Name);

        options.CheckedTypes.TryAdd(type, true);
    }

    /// <summary>
    /// Reads a DotEnv document into a value of the target type, dispatching between dictionary and POCO shapes.
    /// </summary>
    /// <param name="utf8DotEnv">The DotEnv source bytes.</param>
    /// <param name="targetType">The target type.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The materialized value.</returns>
    /// <exception cref="DotEnvFormatException">Thrown when the bytes are not valid DotEnv.</exception>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when the document cannot be mapped to the target type.
    /// </exception>
    /// <remarks>
    /// A target type that is a <see cref="Nullable{T}" /> of a structure is read into the structure, which the caller
    /// unboxes into the nullable type, as a root of the structure itself is read. The whole document is read before the
    /// instance is created, so a malformed document is reported before any constructor, callback or setter runs.
    /// </remarks>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static object ReadValue(ReadOnlySpan<byte> utf8DotEnv, Type targetType, DotEnvSerializerOptions options)
    {
        if (FlatBinding.TryGetStringKeyedDictionary(targetType, out Type? valueType))
            return ReadDictionary(ReadEntries(utf8DotEnv), targetType, valueType, options);

        // ThrowIfNotReadable has already rejected a scalar or a collection, before the input was read.
        return ReadPoco(utf8DotEnv, Nullable.GetUnderlyingType(targetType) ?? targetType, options);
    }

    /// <summary>
    /// Reads the document into a string-keyed dictionary.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="targetType">The dictionary type.</param>
    /// <param name="valueType">The dictionary value type.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The populated dictionary.</returns>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static object ReadDictionary(List<KeyValuePair<string, string>> entries, Type targetType, Type valueType, DotEnvSerializerOptions options)
    {
        object dictionary = CreateInstance(FlatBinding.ConcreteDictionaryType(targetType, valueType));

        foreach ((string key, string raw) in entries)
            FlatBinding.SetEntry(dictionary, valueType, key, ConvertFromString(raw, valueType, key));

        return dictionary;
    }

    /// <summary>
    /// Reads the document into a POCO by matching keys to writable members: each member is set from the last entry
    /// whose key names it, in member order, once the whole document has been read.
    /// </summary>
    /// <param name="utf8DotEnv">The DotEnv source bytes.</param>
    /// <param name="targetType">The POCO type.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The populated instance.</returns>
    /// <exception cref="DotEnvFormatException">Thrown when the bytes are not valid DotEnv.</exception>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when the type cannot be created, a value cannot be converted, or a required key is missing.
    /// </exception>
    /// <remarks>
    /// Keys are matched on their bytes as they are read, and each member keeps where its value is rather than the value
    /// itself, so no key is decoded and only the values set to string members become strings. The instance is created,
    /// and its members set, only after the whole document has been read, so a malformed document is reported before any
    /// constructor, callback or setter runs, as when every entry was collected first.
    /// </remarks>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static object ReadPoco(ReadOnlySpan<byte> utf8DotEnv, Type targetType, DotEnvSerializerOptions options)
    {
        FlatMemberDescriptor[] members = GetMembers(targetType, options);
        FlatNameLookup lookup = options.MemberCache.GetLookup(targetType, members, options.PropertyNameCaseInsensitive);

        ValueSlot[]? rentedSlots = null;
        int[]? rentedMatches = null;
        Span<ValueSlot> slots = members.Length <= StackMemberCount
            ? stackalloc ValueSlot[StackMemberCount]
            : (rentedSlots = ArrayPool<ValueSlot>.Shared.Rent(members.Length));
        Span<int> matches = members.Length <= StackMemberCount
            ? stackalloc int[StackMemberCount]
            : (rentedMatches = ArrayPool<int>.Shared.Rent(members.Length));

        slots = slots[..members.Length];
        slots.Clear();

        try
        {
            List<string>? decoded = ReadSlots(utf8DotEnv, lookup, slots, matches);
            return BindPoco(utf8DotEnv, targetType, members, slots, decoded);
        }
        finally
        {
            if (rentedSlots is not null)
                ArrayPool<ValueSlot>.Shared.Return(rentedSlots);

            if (rentedMatches is not null)
                ArrayPool<int>.Shared.Return(rentedMatches);
        }
    }

    /// <summary>
    /// Reads the whole document, keeping, for each member a key names, where the value of the last such entry is.
    /// </summary>
    /// <param name="utf8DotEnv">The DotEnv source bytes.</param>
    /// <param name="lookup">The lookup that finds the members a key names.</param>
    /// <param name="slots">The slot of each member, cleared, which receives where its value is.</param>
    /// <param name="matches">A buffer for the members a key names, at least one per member.</param>
    /// <returns>
    /// The decoded text of the values escape processing changed and a member keeps, or <see langword="null" /> when
    /// there are none.
    /// </returns>
    /// <exception cref="DotEnvFormatException">Thrown when the bytes are not valid DotEnv.</exception>
    /// <remarks>
    /// A later entry replaces an earlier one in each slot it shares, so each member is left with the last entry whose
    /// key names it, which is the entry a search of the entries from the end finds.
    /// </remarks>
    private static List<string>? ReadSlots(ReadOnlySpan<byte> utf8DotEnv, FlatNameLookup lookup, Span<ValueSlot> slots, Span<int> matches)
    {
        var reader = new Utf8DotEnvReader(utf8DotEnv);
        List<string>? decoded = null;
        int pending = 0;
        int hint = 0;

        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case DotEnvTokenType.PropertyName:
                    // The reader reads only keys of ASCII letters, digits and '_'. Documents usually list keys in member
                    // order, so the member after the last one named is tried first.
                    pending = lookup.Match(reader.ValueSpan, isAscii: true, hint, matches);
                    if (pending > 0)
                        hint = matches[0] + 1;

                    break;

                case DotEnvTokenType.String:
                    if (pending > 0)
                    {
                        int decodedIndex = -1;
                        if (reader.DecodedValue is { } text)
                        {
                            decoded ??= [];
                            decodedIndex = decoded.Count;
                            decoded.Add(text);
                        }

                        var slot = new ValueSlot(reader.ValueStart, reader.ValueSpan.Length, decodedIndex);
                        for (int i = 0; i < pending; i++)
                            slots[matches[i]] = slot;

                        pending = 0;
                    }

                    break;

                default:
                    break;
            }
        }

        return decoded;
    }

    /// <summary>
    /// Creates the POCO and sets each writable member that a key named from its slot, in member order.
    /// </summary>
    /// <param name="utf8DotEnv">The DotEnv source bytes the slots locate values in.</param>
    /// <param name="targetType">The POCO type.</param>
    /// <param name="members">The type's members.</param>
    /// <param name="slots">The slot of each member.</param>
    /// <param name="decoded">The decoded text of the values the slots name, or <see langword="null" />.</param>
    /// <returns>The populated instance.</returns>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when the type cannot be created, a value cannot be converted, or a required key is missing.
    /// </exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static object BindPoco(ReadOnlySpan<byte> utf8DotEnv, Type targetType, FlatMemberDescriptor[] members, ReadOnlySpan<ValueSlot> slots, List<string>? decoded)
    {
        object instance = CreateInstance(targetType);
        (instance as IOnDeserializing)?.OnDeserializing();

        for (int i = 0; i < members.Length; i++)
        {
            FlatMemberDescriptor member = members[i];
            if (!member.CanWrite)
                continue;

            ValueSlot slot = slots[i];
            if (slot.IsSet)
            {
                if (slot.DecodedIndex >= 0)
                    SetMember(instance, member, decoded![slot.DecodedIndex]);
                else
                    SetMember(instance, member, utf8DotEnv.Slice(slot.Start, slot.Length));
            }
            else if (member.Required)
            {
                throw new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvMissingRequiredKey, member.Name));
            }
        }

        (instance as IOnDeserialized)?.OnDeserialized();

        return instance;
    }

    /// <summary>
    /// Sets a member from the UTF-8 text of its value, through its typed accessor when the accessor reads the text, and
    /// otherwise as the string-based conversion sets it.
    /// </summary>
    /// <param name="instance">The instance that holds the member.</param>
    /// <param name="member">The writable member.</param>
    /// <param name="utf8">The value's UTF-8 text.</param>
    /// <exception cref="DotEnvSerializationException">Thrown when the value cannot be converted.</exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static void SetMember(object instance, FlatMemberDescriptor member, ReadOnlySpan<byte> utf8)
    {
        if (member.GetAccessor() is { } accessor && accessor.TrySetUtf8(instance, utf8, InvariantScalarCodec.Policy.Configuration))
            return;

        member.SetValue(instance, ConvertFromString(Encoding.UTF8.GetString(utf8), member));
    }

    /// <summary>
    /// Sets a member from the text of its value, through its typed accessor when the accessor reads the text, and
    /// otherwise as the string-based conversion sets it.
    /// </summary>
    /// <param name="instance">The instance that holds the member.</param>
    /// <param name="member">The writable member.</param>
    /// <param name="text">The value's text.</param>
    /// <exception cref="DotEnvSerializationException">Thrown when the value cannot be converted.</exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static void SetMember(object instance, FlatMemberDescriptor member, string text)
    {
        if (member.GetAccessor() is { } accessor && accessor.TrySetString(instance, text, InvariantScalarCodec.Policy.Configuration))
            return;

        member.SetValue(instance, ConvertFromString(text, member));
    }

    /// <summary>
    /// Creates an instance of a type the document is read into, after checking that the type can be created.
    /// </summary>
    /// <param name="type">The type to create.</param>
    /// <returns>The new instance.</returns>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when <paramref name="type" /> is an interface or an abstract class, or a class with no public
    /// parameterless constructor.
    /// </exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    private static object CreateInstance(Type type) =>
        FlatBinding.CreateInstance(
            type,
            static type => new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvTypeNotCreatable, type)));

    /// <summary>
    /// Converts a value to its DotEnv string representation using an invariant, round-trippable format.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The string representation.</returns>
    private static string ValueToString(object? value) =>
        InvariantScalarCodec.Format(value, InvariantScalarCodec.Policy.Configuration);

    /// <summary>
    /// Converts a member's value to its DotEnv string representation using an invariant, round-trippable format.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <param name="declaredKind">The scalar kind of the member's declared type.</param>
    /// <returns>The string representation.</returns>
    private static string ValueToString(object? value, FlatScalarKind declaredKind) =>
        InvariantScalarCodec.Format(value, declaredKind, InvariantScalarCodec.Policy.Configuration);

    /// <summary>
    /// Converts a string into a scalar while preserving this serializer's exception contract.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="targetType">The CLR type.</param>
    /// <param name="key">The diagnostic field name.</param>
    /// <returns>The converted scalar.</returns>
    /// <exception cref="DotEnvSerializationException">Thrown when the value cannot be converted.</exception>
    private static object? ConvertFromString(string raw, Type targetType, string key)
    {
        try
        {
            return InvariantScalarCodec.Parse(raw, targetType, InvariantScalarCodec.Policy.Configuration);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            throw new DotEnvSerializationException(
                string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Format_Invalid_DotEnvValueConversion, key, targetType), ex);
        }
    }

    /// <summary>
    /// Converts a string into a member's value while preserving this serializer's exception contract.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="member">The member the value is for.</param>
    /// <returns>The converted value.</returns>
    /// <exception cref="DotEnvSerializationException">Thrown when the value cannot be converted.</exception>
    private static object? ConvertFromString(string raw, FlatMemberDescriptor member)
    {
        try
        {
            return InvariantScalarCodec.Parse(raw, member.ScalarKind, member.ScalarType, member.IsNullable, InvariantScalarCodec.Policy.Configuration);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            throw new DotEnvSerializationException(
                string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Format_Invalid_DotEnvValueConversion, member.Name, member.MemberType), ex);
        }
    }

    /// <summary>
    /// Determines whether a type is a scalar or a collection, neither of which can be a DotEnv root.
    /// </summary>
    /// <param name="type">The type to test, which is not a string-keyed dictionary.</param>
    /// <returns><see langword="true" /> when the type cannot be a DotEnv object root.</returns>
    /// <remarks>
    /// A scalar cannot be a DotEnv root, although many scalars have public properties that would otherwise be bound as
    /// keys; <see cref="InvariantScalarCodec.IsScalar(Type)" /> lists the scalars. The callers test for a string-keyed
    /// dictionary first, so the collections this rejects include every dictionary whose type is not keyed by
    /// <see cref="string" />, such as a <see cref="Hashtable" /> or a <see cref="Dictionary{TKey, TValue}" /> keyed by
    /// <see cref="int" />, which would otherwise be bound as an object with no keys.
    /// </remarks>
    private static bool IsScalarOrEnumerable(Type type) =>
        InvariantScalarCodec.IsScalar(type) || typeof(IEnumerable).IsAssignableFrom(type);

    /// <summary>
    /// Gets the mapped members of a type, applying naming, inclusion, and ordering rules, from the options' cache.
    /// </summary>
    /// <param name="type">The type whose members to map.</param>
    /// <param name="options">The read-only serializer options.</param>
    /// <returns>The ordered member descriptors.</returns>
    /// <exception cref="DotEnvSerializationException">
    /// Thrown when two members of <paramref name="type" /> map to one key.
    /// </exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    private static FlatMemberDescriptor[] GetMembers(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] Type type,
        DotEnvSerializerOptions options) =>
        options.MemberCache.GetMembers(
            type,
            options.IncludeFields,
            options.PropertyNamingPolicy,
            static (type, key) => new DotEnvSerializationException(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvDuplicateKey, type, key)));
}
