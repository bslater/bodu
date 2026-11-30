// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization.Metadata;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Converts an object of type <typeparamref name="T" /> to and from a TOML table, mapping each serializable member to a
/// key/value pair. Members are read into a buffer and then bound either through a parameterless constructor and setters
/// or through a parameterized constructor, according to the type's resolved metadata.
/// </summary>
/// <typeparam name="T">The object type.</typeparam>
/// <remarks>
/// TOML has no null, so a member whose value is <see langword="null" /> is omitted from the output rather than written
/// with a placeholder.
/// </remarks>
[RequiresUnreferencedCode(TomlTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(TomlTrimming.RequiresDynamicCodeMessage)]
internal sealed partial class ObjectConverter<T>
    : TomlConverter<T>, IPopulatingConverter
{
    /// <summary>
    /// Checks that the reader is on a table that can be read as a <typeparamref name="T" />, before its members are
    /// read.
    /// </summary>
    /// <param name="reader">The reader, positioned on the table's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The metadata of <typeparamref name="T" />.</returns>
    /// <exception cref="TomlSerializationException">
    /// The reader is not on a table, or <typeparamref name="T" /> cannot be constructed.
    /// </exception>
    private TypeMetadata StartMembers(ref TomlDocumentReader reader, TomlSerializerOptions options)
    {
        if (reader.TokenType != TomlTokenType.StartTable)
        {
            throw new TomlSerializationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ExpectedTable, reader.TokenType));
        }

        TypeMetadata metadata = GetReadMetadata(options);
        if (!metadata.CanConstruct)
            throw new TomlSerializationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_NotSupported_Deserialize, typeof(T)));

        return metadata;
    }

    /// <summary>
    /// Reads the members of the table at the reader's position into a member buffer, without constructing an instance.
    /// </summary>
    /// <param name="reader">The reader, positioned on the table's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="metadata">The metadata of <typeparamref name="T" />.</param>
    /// <param name="buffer">The buffer that receives each member's read value, and records that it was read.</param>
    /// <param name="extensionEntries">
    /// When this method returns, the entries no member matched, or <see langword="null" /> when there are none.
    /// </param>
    /// <exception cref="TomlSerializationException">
    /// A member's value cannot be read, a key repeats, a key maps to no member while unmapped members are disallowed,
    /// or a required member is missing.
    /// </exception>
    private static void ReadMembers(
        ref TomlDocumentReader reader,
        TomlSerializerOptions options,
        TypeMetadata metadata,
        MemberBuffer buffer,
        out Dictionary<string, TomlNode?>? extensionEntries)
    {
        extensionEntries = null;
        int cursor = 0;
        while (reader.Read() && reader.TokenType != TomlTokenType.EndTable)
        {
            // A key that matches the member expected next is matched on its UTF-8 bytes and not decoded; any other key
            // is decoded and looked up by name, so the name is known in every branch below but the first. The first
            // decodes it, from the row the key names, only for a failure's path or message.
            int nameRow = reader.CurrentRowIndex;
            string? name = null;
            if (!reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8Name) || !metadata.TryGetProperty(utf8Name, ref cursor, out PropertyMetadata? property))
            {
                name = reader.GetString();
                _ = metadata.TryGetProperty(name, ref cursor, out property);
            }

            reader.Read();

            if (property is not null)
            {
                try
                {
                    // A member populated under ObjectCreationHandling.Populate is read without being constructed,
                    // because the instance it holds can be reached only once this object exists.
                    if (reader.TokenType == TomlTokenType.StartTable && ObjectBinder.PopulatesObject(metadata, property, options))
                        buffer.SetReference(property.SlotIndex, ((IPopulatingConverter)property.Converter).ReadPopulation(ref reader, options));
                    else
                        property.ReadValue(ref reader, options, buffer);
                }
                catch (TomlSerializationException ex)
                {
                    ex.Path = TomlSerializationException.CombinePath(name ?? reader.GetKeyString(nameRow), ex.Path);
                    reader.StampPosition(ex);
                    throw;
                }

                // A repeated key is refused once its value has been read, so a malformed value is reported first.
                if (buffer.IsPresent(property.SlotIndex))
                {
                    throw new TomlSerializationException(
                        string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_DuplicateProperty, name ?? reader.GetKeyString(nameRow)));
                }

                buffer.SetPresent(property.SlotIndex);
            }
            else if (metadata.ExtensionData is not null)
            {
                extensionEntries ??= new Dictionary<string, TomlNode?>(StringComparer.Ordinal);
                extensionEntries[name!] = TomlNode.ReadFrom(ref reader);
            }
            else if ((metadata.UnmappedMemberHandling ?? options.UnmappedMemberHandling) == UnmappedMemberHandling.Disallow)
            {
                throw new TomlSerializationException(
                    string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_UnmappedMember, name!, typeof(T)));
            }
            else
            {
                reader.Skip();
            }
        }

        foreach (PropertyMetadata property in metadata.RequiredProperties)
        {
            // The missing member's name starts the path, so each enclosing member's converter prepends its own.
            if (!buffer.IsPresent(property.SlotIndex))
            {
                throw new TomlSerializationException(
                    string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_MissingRequiredMember, property.WireName, typeof(T)))
                {
                    Path = property.WireName,
                };
            }
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8TomlWriter writer, T value, TomlSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(options);

        if (value is null)
            return;

        TomlWriteStack? state = writer.WriteStack;
        if (state is { HasFailure: true })
            return;

        // A value type cannot participate in a reference cycle, so only reference instances are tracked.
        bool tracked = !typeof(T).IsValueType;
        if (tracked && state is not null && !state.TryEnterReference(value!))
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_CycleDetected, typeof(T)));
            return;
        }

        HashSet<string>? emittedKeys = null;
        try
        {
            // An instance of a sealed type that does not implement a callback's interface cannot, so it is not tested.
            if (_maySerializing)
                (value as IOnSerializing)?.OnSerializing();

            WriteCache cache = GetWriteCache(options);
            TypeMetadata metadata = cache.Metadata;

            // Track emitted keys only when extension data may follow, so a colliding overflow entry is rejected as a
            // serialization error rather than surfacing as a writer-level duplicate-key failure. Under the serializer
            // the set is one an earlier object of the same write returned.
            if (metadata.ExtensionData is not null)
                emittedKeys = state is not null ? state.RentKeySet() : new HashSet<string>(StringComparer.Ordinal);

            // Refuse to descend past the ceiling before opening the table, so the failure is recorded cooperatively and
            // the recursion unwinds through returns rather than throwing from the deepest writer frame.
            if (state is not null && writer.Depth >= writer.EffectiveMaxDepth)
            {
                state.SetFailure(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
                return;
            }

            writer.WriteStartTable();

            // Each member's key was encoded once, when the converter first wrote with these options, so the writer
            // writes it to this table without checking or encoding it again.
            writer.UsePropertyKeys(cache.Keys);
            foreach (PropertyMetadata property in metadata.Properties)
            {
                if (!property.WriteMember(writer, value!, options))
                    continue;

                if (state is { HasFailure: true })
                    return;

                _ = emittedKeys?.Add(property.WireName);
            }

            WriteExtensionData(writer, metadata, value, emittedKeys);

            writer.WriteEndTable();

            if (_maySerialized)
                (value as IOnSerialized)?.OnSerialized();
        }
        finally
        {
            if (emittedKeys is not null && state is not null)
                state.ReturnKeySet(emittedKeys);

            if (tracked && state is not null)
                state.ExitReference(value!);
        }
    }

    /// <summary>
    /// Writes the entries held by the type's extension-data member, when one is declared and populated.
    /// </summary>
    /// <param name="writer">The destination writer, positioned inside the open table.</param>
    /// <param name="metadata">The type metadata.</param>
    /// <param name="value">The instance being written.</param>
    /// <param name="emittedKeys">
    /// The wire names already written for declared members, or <see langword="null" />.
    /// </param>
    /// <exception cref="TomlSerializationException">
    /// Thrown when an extension-data key collides with a key already written to the table.
    /// </exception>
    private static void WriteExtensionData(Utf8TomlWriter writer, TypeMetadata metadata, T value, HashSet<string>? emittedKeys)
    {
        if (metadata.ExtensionData is not { } member)
            return;

        object? data = member.GetValue(value!);

        // A dictionary of exactly the usual type is enumerated through its own enumerator, which yields the entries the
        // interface does in the same order, rather than through an enumerator boxed per object.
        if (data is not null && data.GetType() == typeof(Dictionary<string, TomlNode>))
        {
            foreach (KeyValuePair<string, TomlNode?> entry in (Dictionary<string, TomlNode?>)data)
                WriteExtensionEntry(writer, entry, emittedKeys);

            return;
        }

        if (data is not IEnumerable<KeyValuePair<string, TomlNode?>> entries)
            return;

        foreach (KeyValuePair<string, TomlNode?> entry in entries)
            WriteExtensionEntry(writer, entry, emittedKeys);
    }

    /// <summary>
    /// Writes one entry held by the type's extension-data member, skipping an entry whose value is
    /// <see langword="null" />.
    /// </summary>
    /// <param name="writer">The destination writer, positioned inside the open table.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="emittedKeys">The keys already written to the table, or <see langword="null" />.</param>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the entry's key collides with a key already written to the table.
    /// </exception>
    private static void WriteExtensionEntry(Utf8TomlWriter writer, KeyValuePair<string, TomlNode?> entry, HashSet<string>? emittedKeys)
    {
        if (entry.Value is null)
            return;

        if (emittedKeys is not null && !emittedKeys.Add(entry.Key))
        {
            throw new TomlSerializationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ExtensionDataKeyCollision, entry.Key, typeof(T)));
        }

        writer.WritePropertyName(entry.Key);
        entry.Value.WriteTo(writer);
    }
}
