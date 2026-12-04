// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Unicode;
using Bodu.Text.Bencode.Nodes;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Serialization.Metadata;
using Bodu.Text.Bencode.Writer;

using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Converts an object of type <typeparamref name="T" /> to and from a Bencode dictionary, mapping each serializable
/// member to a key/value pair. Members are read into a buffer and then bound either through a parameterless constructor
/// and setters or through a parameterized constructor, according to the type's resolved metadata.
/// </summary>
/// <typeparam name="T">The object type.</typeparam>
/// <remarks>
/// Bencode has no null token, so a member whose value is <see langword="null" /> is omitted from the output rather than
/// written with a placeholder.
/// </remarks>
[RequiresUnreferencedCode(BencodeTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(BencodeTrimming.RequiresDynamicCodeMessage)]
internal sealed partial class ObjectConverter<T>
    : BencodeConverter<T>, IPopulatingConverter
{
    /// <summary>
    /// Checks that the reader is on a dictionary that can be read as a <typeparamref name="T" />, before its members
    /// are read.
    /// </summary>
    /// <param name="reader">The reader, positioned on the dictionary's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The metadata of <typeparamref name="T" />.</returns>
    /// <exception cref="BencodeSerializationException">
    /// The reader is not on a dictionary, or <typeparamref name="T" /> cannot be constructed.
    /// </exception>
    private TypeMetadata StartMembers(ref Utf8BencodeReader reader, BencodeSerializerOptions options)
    {
        if (reader.TokenType != BencodeTokenType.StartDictionary)
        {
            throw new BencodeSerializationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_ExpectedDictionary, reader.TokenType),
                reader.TokenStartIndex);
        }

        TypeMetadata metadata = GetReadMetadata(options);
        if (!metadata.CanConstruct)
            throw new BencodeSerializationException(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_NotSupported_Deserialize, typeof(T)));

        return metadata;
    }

    /// <summary>
    /// Reads the members of the dictionary at the reader's position into a member buffer, without constructing an
    /// instance.
    /// </summary>
    /// <param name="reader">The reader, positioned on the dictionary's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="metadata">The metadata of <typeparamref name="T" />.</param>
    /// <param name="buffer">The buffer that receives each member's read value, and records that it was read.</param>
    /// <param name="extensionEntries">
    /// When this method returns, the entries no member matched, or <see langword="null" /> when there are none.
    /// </param>
    /// <exception cref="BencodeSerializationException">
    /// A member's value cannot be read, a key repeats while duplicate keys are disallowed, a key maps to no member
    /// while unmapped members are disallowed, or a required member is missing.
    /// </exception>
    private static void ReadMembers(
        ref Utf8BencodeReader reader,
        BencodeSerializerOptions options,
        TypeMetadata metadata,
        MemberBuffer buffer,
        out Dictionary<string, BencodeNode?>? extensionEntries)
    {
        extensionEntries = null;
        int cursor = 0;
        while (reader.Read() && reader.TokenType != BencodeTokenType.EndDictionary)
        {
            // The key's bytes stay addressable after the reader moves on, because they are a slice of the input.
            ReadOnlySpan<byte> nameBytes = reader.ValueSpan;
            int nameOffset = reader.TokenStartIndex;

            // A key that matches the member expected next is not decoded; any other key is decoded and looked up, so
            // the name is known in every branch below but the first.
            string? name = null;
            if (!metadata.TryGetProperty(nameBytes, ref cursor, out PropertyMetadata? property))
            {
                name = reader.GetString();
                _ = metadata.TryGetProperty(name, ref cursor, out property);
            }

            reader.Read();

            if (property is not null)
            {
                // A member populated under ObjectCreationHandling.Populate is read without being constructed,
                // because the instance it holds can be reached only once this object exists.
                if (reader.TokenType == BencodeTokenType.StartDictionary && ObjectBinder.PopulatesObject(metadata, property, options))
                    buffer.SetReference(property.SlotIndex, ((IPopulatingConverter)property.Converter).ReadPopulation(ref reader, options));
                else
                    property.ReadValue(ref reader, options, buffer);

                // Lenient duplicate handling binds last-wins, matching the dictionary converter's indexer assignment. A
                // repeated key is refused once its value has been read, so a malformed value is reported first.
                if (!options.AllowDuplicateKeys && buffer.IsPresent(property.SlotIndex))
                {
                    throw new BencodeSerializationException(
                        string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_DuplicateProperty, name ?? Encoding.UTF8.GetString(nameBytes)),
                        reader.TokenStartIndex);
                }

                buffer.SetPresent(property.SlotIndex);
            }
            else if (metadata.ExtensionData is not null)
            {
                // An extension-data key is kept as text, so a key that is not valid UTF-8 is refused rather than altered.
                if (!Utf8.IsValid(nameBytes))
                {
                    throw new BencodeSerializationException(
                        string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_DictionaryKeyNotUtf8, nameOffset, typeof(T)),
                        nameOffset);
                }

                extensionEntries ??= new Dictionary<string, BencodeNode?>(StringComparer.Ordinal);
                extensionEntries[name!] = BencodeNode.ReadFrom(ref reader);
            }
            else if ((metadata.UnmappedMemberHandling ?? options.UnmappedMemberHandling) == UnmappedMemberHandling.Disallow)
            {
                throw new BencodeSerializationException(
                    string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_UnmappedMember, name!, typeof(T)),
                    reader.TokenStartIndex);
            }
            else
            {
                reader.Skip();
            }
        }

        foreach (PropertyMetadata property in metadata.RequiredProperties)
        {
            if (!buffer.IsPresent(property.SlotIndex))
            {
                throw new BencodeSerializationException(
                    string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_MissingRequiredMember, property.WireName, typeof(T)),
                    reader.TokenStartIndex);
            }
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// A type whose members can be written in any order without the order showing - every member read without running
    /// code of the caller's, through a converter that runs none either and fails only through the write state, and no
    /// two members sharing a key - is written with its members in canonical key order, straight through, rather than
    /// recorded and sorted when its dictionary closes. Such a write is speculative: should anything in it fail, or turn
    /// out to need code of the caller's, it is withdrawn before that code runs and the value is written again in
    /// declaration order, which reproduces the failure, or runs the code, exactly where the declaration-order write
    /// does. Every other type is written in declaration order.
    /// </remarks>
    public override void Write(Utf8BencodeWriter writer, T value, BencodeSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(options);

        if (value is null)
            return;

        BencodeWriteStack state = writer.WriteStack;
        if (state.HasFailure)
            return;

        // Inside a speculative write only a value whose own write runs no code of the caller's may be written: its type
        // must have shown that for its members, and it may not implement a serialization callback.
        if (state.IsSpeculating && !CanWriteSpeculatively(value, options))
        {
            state.AbandonSpeculation();
            return;
        }

        (value as IOnSerializing)?.OnSerializing();

        WritePlan plan = GetWritePlan(options);

        // Refuse to descend past the ceiling before opening the dictionary, so the failure is recorded cooperatively
        // and the recursion unwinds through returns rather than throwing from the deepest writer frame.
        if (state.IsAttached && writer.CurrentDepth >= writer.EffectiveMaxDepth)
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
            return;
        }

        bool written;
        if (state.IsSpeculating)
        {
            written = plan.WritesInKeyOrder ? WriteInKeyOrder(writer, plan, value, options) : WriteInDeclarationOrder(writer, plan.Metadata, value, options);
        }
        else if (state.IsAttached && plan.ShouldSpeculate)
        {
            written = TryWriteSpeculatively(writer, plan, value, options);
            if (!written)
            {
                // A value that writes in declaration order after its speculative write was abandoned has a runtime
                // shape the speculative write could not take, which the plan counts.
                written = WriteInDeclarationOrder(writer, plan.Metadata, value, options);
                if (written)
                    plan.RecordAbandonedSpeculation();
            }
        }
        else
        {
            written = WriteInDeclarationOrder(writer, plan.Metadata, value, options);
        }

        if (!written)
            return;

        (value as IOnSerialized)?.OnSerialized();
    }

    /// <summary>
    /// Writes the value with its members in canonical key order as a speculative write, withdrawing it when the write
    /// is abandoned.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="plan">The type's write plan, which writes in key order.</param>
    /// <param name="value">The value.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// <see langword="true" /> when the value was written; <see langword="false" /> when the write was abandoned and
    /// withdrawn, and the value is still to be written.
    /// </returns>
    /// <remarks>
    /// A <see cref="BencodeSerializationException" /> thrown during the write also withdraws it: no code of the
    /// caller's runs in a speculative write, so the exception comes from the library, and the declaration-order write
    /// that follows throws it again, or the failure it meets first, exactly where the declaration-order write meets it.
    /// </remarks>
    private static bool TryWriteSpeculatively(Utf8BencodeWriter writer, WritePlan plan, T value, BencodeSerializerOptions options)
    {
        BencodeWriteStack state = writer.WriteStack;
        Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();

        bool written = false;
        state.BeginSpeculation();
        try
        {
            written = WriteInKeyOrder(writer, plan, value, options);
        }
        catch (BencodeSerializationException)
        {
            // The declaration-order write that follows reproduces the failure where it arises.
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
    /// Writes the value's members in canonical key order into a dictionary whose keys therefore arrive in order.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="plan">The type's write plan, which writes in key order.</param>
    /// <param name="value">The value.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// <see langword="true" /> when the dictionary was written; <see langword="false" /> when the write stopped.
    /// </returns>
    /// <remarks>
    /// The plan writes in key order only when its members' encoded keys are distinct, and it sorted them by the
    /// bytewise comparison a presorted dictionary checks each key with, so the keys written, those of the members not
    /// omitted, ascend strictly: the dictionary is opened as one whose keys need no check.
    /// </remarks>
    private static bool WriteInKeyOrder(Utf8BencodeWriter writer, WritePlan plan, T value, BencodeSerializerOptions options)
    {
        BencodeWriteStack state = writer.WriteStack;

        // Every member is read without running code of the caller's, so one box serves every read of a value type.
        object owner = value!;

        writer.WriteStartKeyOrderedDictionary();
        foreach (PropertyMetadata property in plan.KeyOrder)
        {
            if (property.WriteMember(writer, owner, options) && state.HasFailure)
                return false;
        }

        writer.WriteEndDictionary();
        return !state.HasFailure;
    }

    /// <summary>
    /// Writes the value's members, and its extension data, in declaration order into a dictionary sorted when it
    /// closes.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="metadata">The type metadata.</param>
    /// <param name="value">The value.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// <see langword="true" /> when the dictionary was written; <see langword="false" /> when a member's write recorded
    /// a failure, or abandoned a speculative write, and the write stopped.
    /// </returns>
    private static bool WriteInDeclarationOrder(Utf8BencodeWriter writer, TypeMetadata metadata, T value, BencodeSerializerOptions options)
    {
        BencodeWriteStack state = writer.WriteStack;

        writer.WriteStartDictionary();
        foreach (PropertyMetadata property in metadata.Properties)
        {
            if (property.WriteMember(writer, value!, options) && state.HasFailure)
                return false;
        }

        WriteExtensionData(writer, metadata, value);

        writer.WriteEndDictionary();
        return true;
    }

    /// <summary>
    /// Determines whether the value may be written inside a speculative write: its type's write plan exists for these
    /// options and shows that its members are written without code of the caller's, and the value implements no
    /// serialization callback.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns><see langword="true" /> when the value may be written speculatively.</returns>
    /// <remarks>
    /// The plan must already exist: building it resolves the type's metadata, which may run code of the caller's (a
    /// naming policy, or a converter a member names), so a speculative write is abandoned rather than resolve it, and
    /// the type's first write builds it in declaration order.
    /// </remarks>
    private bool CanWriteSpeculatively(T value, BencodeSerializerOptions options) =>
        _writePlan is { } plan
            && ReferenceEquals(plan.Options, options)
            && plan.IsSpeculationSafe
            && value is not (IOnSerializing or IOnSerialized);

    /// <summary>
    /// Writes the entries held by the type's extension-data member, when one is declared and populated. The writer
    /// re-sorts dictionary keys on close, so the entries merge into canonical key order alongside the type's other
    /// members.
    /// </summary>
    /// <param name="writer">The destination writer, positioned inside the open dictionary.</param>
    /// <param name="metadata">The type metadata.</param>
    /// <param name="value">The instance being written.</param>
    private static void WriteExtensionData(Utf8BencodeWriter writer, TypeMetadata metadata, T value)
    {
        if (metadata.ExtensionData is not { } member)
            return;

        if (member.GetValue(value!) is not IEnumerable<KeyValuePair<string, BencodeNode?>> entries)
            return;

        foreach (KeyValuePair<string, BencodeNode?> entry in entries)
        {
            if (entry.Value is null)
                continue;

            writer.WritePropertyName(entry.Key);
            entry.Value.WriteTo(writer);
        }
    }
}
