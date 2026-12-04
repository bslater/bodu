// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization.Metadata;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts an object of type <typeparamref name="T" /> to and from a YAML mapping, mapping each serializable member to
/// a key/value pair. Members are read into a buffer and then bound either through a parameterless constructor and
/// setters or through a parameterized constructor, according to the type's resolved metadata.
/// </summary>
/// <typeparam name="T">The object type.</typeparam>
/// <remarks>
/// Writing dispatches on the value's runtime type: a value whose runtime type differs from <typeparamref name="T" />
/// re-enters converter resolution so a polymorphic member serializes exactly as its concrete instance would. A member
/// whose value is <see langword="null" /> writes the YAML null scalar unless the member's ignore condition - or the
/// serializer-wide <see cref="YamlSerializerOptions.DefaultIgnoreCondition" /> - omits it.
/// </remarks>
[RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
internal sealed partial class ObjectConverter<T>
    : YamlConverter<T>, IPopulatingConverter
{
    /// <summary>Whether <typeparamref name="T" /> implements <see cref="IOnSerializing" />, which an instance written as exactly <typeparamref name="T" /> does exactly when its type does.</summary>
    private readonly bool _notifiesSerializing = typeof(IOnSerializing).IsAssignableFrom(typeof(T));

    /// <summary>Whether <typeparamref name="T" /> implements <see cref="IOnSerialized" />, which an instance written as exactly <typeparamref name="T" /> does exactly when its type does.</summary>
    private readonly bool _notifiesSerialized = typeof(IOnSerialized).IsAssignableFrom(typeof(T));

    /// <summary>
    /// Checks that the reader is on a mapping that can be read as a <typeparamref name="T" />, before its members are
    /// read.
    /// </summary>
    /// <param name="reader">The reader, positioned on the mapping's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The metadata of <typeparamref name="T" />.</returns>
    /// <exception cref="YamlSerializationException">
    /// The reader is not on a mapping, or <typeparamref name="T" /> cannot be constructed.
    /// </exception>
    private TypeMetadata StartMembers(ref Utf8YamlReader reader, YamlSerializerOptions options)
    {
        if (reader.TokenType != YamlTokenType.StartMapping)
            throw new YamlSerializationException(YamlResourceStrings.Op_Invalid_YamlExpectedMapping);

        TypeMetadata metadata = GetReadMetadata(options);
        if (!metadata.CanConstruct)
            throw new YamlSerializationException(string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlTypeNotInstantiable, typeof(T)));

        return metadata;
    }

    /// <summary>
    /// Reads the members of the mapping at the reader's position into a member buffer, without constructing an
    /// instance.
    /// </summary>
    /// <param name="reader">The reader, positioned on the mapping's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="metadata">The metadata of <typeparamref name="T" />.</param>
    /// <param name="buffer">The buffer that receives each member's read value, and records that it was read.</param>
    /// <param name="extensionEntries">
    /// When this method returns, the entries no member matched, or <see langword="null" /> when there are none.
    /// </param>
    /// <exception cref="YamlSerializationException">
    /// A member's value cannot be read, a key maps to no member while unmapped members are disallowed, or a required
    /// member is missing.
    /// </exception>
    private static void ReadMembers(
        ref Utf8YamlReader reader,
        YamlSerializerOptions options,
        TypeMetadata metadata,
        MemberBuffer buffer,
        out Dictionary<string, object?>? extensionEntries)
    {
        // Duplicate keys are governed by the reader's duplicate-key policy, so a key that survives it (last-wins)
        // overwrites the earlier read value rather than failing here.
        extensionEntries = null;
        int cursor = 0;
        while (true)
        {
            // A key that matches the member expected next is matched on its UTF-8 bytes and not decoded; any other key
            // is decoded and looked up by name, so the name is known in every branch below but the first, which
            // decodes it from the bytes only for a failure's path.
            string? name = null;
            ReadOnlySpan<byte> utf8Name;
            PropertyMetadata? property;
            if (reader.IsBetweenMappingEntries)
            {
                // The reader steps from the end of one member's value to the next member's value at once; the name
                // between them is looked up afterwards, which reads nothing from the reader but the name.
                if (!reader.ReadPropertyValue(out utf8Name, out int nameRow))
                    break;

                if (!metadata.TryGetProperty(utf8Name, ref cursor, out property))
                {
                    name = reader.GetPropertyName(nameRow);
                    _ = metadata.TryGetProperty(name, ref cursor, out property);
                }
            }
            else
            {
                // A converter that left the reader elsewhere than between this mapping's entries is followed token by
                // token, as it always was.
                if (!reader.Read() || reader.TokenType == YamlTokenType.EndMapping)
                    break;

                if (!reader.TryGetPropertyNameUtf8(out utf8Name) || !metadata.TryGetProperty(utf8Name, ref cursor, out property))
                {
                    name = reader.GetString();
                    _ = metadata.TryGetProperty(name, ref cursor, out property);
                }

                reader.Read();
            }

            if (property is not null)
            {
                // A member populated under ObjectCreationHandling.Populate is read without being constructed,
                // because the instance it holds can be reached only once this object exists.
                // A failure's path names the key as the document spells it, which a case-insensitive match can differ
                // from the member's own name.
                if (reader.TokenType == YamlTokenType.StartMapping && ObjectBinder.PopulatesObject(metadata, property, options))
                    buffer.SetReference(property.SlotIndex, ChildBinder.ReadPopulation(ref reader, (IPopulatingConverter)property.Converter, property.PropertyType, options, name ?? Encoding.UTF8.GetString(utf8Name)));
                else
                    ChildBinder.ReadMember(ref reader, property, options, buffer, name, utf8Name);

                buffer.SetPresent(property.SlotIndex);
            }
            else if (metadata.ExtensionData is not null)
            {
                extensionEntries ??= new Dictionary<string, object?>(StringComparer.Ordinal);
                extensionEntries[name!] = ChildBinder.Read(ref reader, options.GetConverter(typeof(object)), typeof(object), options, name!);
            }
            else if ((metadata.UnmappedMemberHandling ?? options.UnmappedMemberHandling) == UnmappedMemberHandling.Disallow)
            {
                throw new YamlSerializationException(string.Format(
                    CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlUnmappedMember, name!, typeof(T)));
            }
            else
            {
                reader.Skip();
            }
        }

        foreach (PropertyMetadata property in metadata.RequiredProperties)
        {
            // The missing member's name starts the path, so each enclosing member's binder prepends its own.
            if (!buffer.IsPresent(property.SlotIndex))
            {
                throw new YamlSerializationException(string.Format(
                    CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlMissingRequiredMember, property.WireName, typeof(T)))
                {
                    Path = property.WireName,
                };
            }
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8YamlWriter writer, T value, YamlSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(options);

        // Dispatch on the runtime type so a derived instance held by a base-typed member serializes its own members,
        // mirroring the runtime-first converter resolution of the former write walker. The runtime type is compared
        // with T as the object's type handle, and taken as a type only when it differs.
        if (value!.GetType() != typeof(T))
        {
            options.GetConverter(value.GetType()).WriteAsObject(writer, value, options);
            return;
        }

        YamlWriteStack? state = writer.WriteStack;
        if (state is { HasFailure: true })
            return;

        // A value type cannot participate in a reference cycle, so only reference instances are tracked.
        bool tracked = !typeof(T).IsValueType;
        if (tracked && state is not null && !state.TryEnterReference(value!))
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlCycleDetected, typeof(T)));
            return;
        }

        try
        {
            // The runtime type is T, so the instance implements a callback interface exactly when T does, which is
            // known once rather than tested on every instance.
            if (_notifiesSerializing)
                ((IOnSerializing)value!).OnSerializing();

            WriteMetadata cached = GetWriteMetadata(options);
            TypeMetadata metadata = cached.Metadata;

            writer.WriteStartMapping();
            foreach (PropertyMetadata property in metadata.Properties)
            {
                if (state is { HasFailure: true })
                    break;

                _ = property.WriteMember(writer, value!, options);
            }

            if (state is { HasFailure: true })
                return;

            if (metadata.ExtensionData is not null)
            {
                WriteExtensionData(writer, cached, value!, options);

                if (state is { HasFailure: true })
                    return;
            }

            writer.WriteEndMapping();

            if (_notifiesSerialized)
                ((IOnSerialized)value!).OnSerialized();
        }
        finally
        {
            if (tracked && state is not null)
                state.ExitReference(value!);
        }
    }

    /// <summary>
    /// Writes the entries held by the type's extension-data member after its declared members, rejecting an entry whose
    /// key collides with a declared member's wire name.
    /// </summary>
    /// <param name="writer">The destination writer, positioned inside the open mapping.</param>
    /// <param name="cached">The type metadata and the declared wire names, cached for the options.</param>
    /// <param name="value">The instance being written.</param>
    /// <param name="options">The serializer options.</param>
    /// <exception cref="YamlSerializationException">
    /// Thrown when an extension-data key collides with a declared member's wire name.
    /// </exception>
    private static void WriteExtensionData(Utf8YamlWriter writer, WriteMetadata cached, T value, YamlSerializerOptions options)
    {
        if (cached.Metadata.ExtensionData is not { } member)
            return;

        if (member.GetValue(value!) is not IDictionary<string, object?> entries || entries.Count == 0)
            return;

        YamlWriteStack? state = writer.WriteStack;

        // The collision check covers every declared wire name - including members omitted from this document by an
        // ignore condition - matching the walker's contract that extension data never shadows a declared member.
        HashSet<string> declared = cached.DeclaredWireNames!;

        foreach (KeyValuePair<string, object?> entry in entries)
        {
            if (state is { HasFailure: true })
                return;

            if (declared.Contains(entry.Key))
            {
                throw new YamlSerializationException(string.Format(
                    CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlExtensionDataKeyCollision, entry.Key, value!.GetType()));
            }

            state?.PushPath(entry.Key);
            writer.WritePropertyName(entry.Key);

            if (entry.Value is null)
                writer.WriteNull();
            else
                options.GetConverter(entry.Value.GetType()).WriteAsObject(writer, entry.Value, options);

            state?.PopPath();
        }
    }
}
