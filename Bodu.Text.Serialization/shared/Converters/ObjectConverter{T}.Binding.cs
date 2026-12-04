// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.Binding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Serialization;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
using Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
using Bodu.Text.Yaml.Serialization.Metadata;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

// The format-neutral half of the object converter: it turns the members the format's own part has read (its
// ReadMembers method, beside the converter's Write) into an instance, directly or through a Population buffer, so every
// format applies one construction, callback, and extension-data binding order.
internal sealed partial class ObjectConverter<T>
{
    /// <summary>The metadata of <typeparamref name="T" /> under the options this converter last read with, or <see langword="null" /> before its first read.</summary>
    private ReadMetadata? _readMetadata;

    /// <inheritdoc />
    /// <remarks>
    /// The members are read into a <see cref="MemberBuffer" /> the thread lends for the read and takes back once the
    /// instance is bound, or once the read fails, clearing what it holds.
    /// </remarks>
    public override T Read(ref FormatReader reader, Type typeToConvert, FormatOptions options)
    {
        ThrowHelper.ThrowIfNull(options);

#if YAML
        if (reader.TokenType == YamlTokenType.Null)
            return default!;
#endif

        TypeMetadata metadata = StartMembers(ref reader, options);
        MemberBuffer buffer = MemberBuffer.Rent(metadata);
        try
        {
            ReadMembers(ref reader, options, metadata, buffer, out Dictionary<string, FormatExtensionValue?>? extensionEntries);

            // Keep the constructed instance boxed through every mutation. For a value type, unboxing to a local T and
            // then passing it to the assignment helpers re-boxes a throwaway copy, so all settable-member and
            // extension-data writes (and any mutating deserialization callback) would be silently lost. Threading the
            // single box through and unboxing only at the return preserves those writes.
            object instance = ObjectBinder.Construct(metadata, buffer);
            Bind(metadata, buffer, extensionEntries, instance, options);
            return (T)instance;
        }
        finally
        {
            MemberBuffer.Return(buffer);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The members are read into a <see cref="MemberBuffer" /> of the population's own, since they are bound only once
    /// the population's owner exists.
    /// </remarks>
    ObjectPopulation IPopulatingConverter.ReadPopulation(ref FormatReader reader, FormatOptions options)
    {
        TypeMetadata metadata = StartMembers(ref reader, options);
        var buffer = new MemberBuffer(metadata);
        ReadMembers(ref reader, options, metadata, buffer, out Dictionary<string, FormatExtensionValue?>? extensionEntries);
        return new Population(metadata, buffer, extensionEntries, options);
    }

    /// <summary>
    /// Binds read members to an instance: runs its <see cref="IOnDeserializing" /> callback, assigns the members, adds
    /// the unmatched entries to its extension data, and runs its <see cref="IOnDeserialized" /> callback.
    /// </summary>
    /// <param name="metadata">The type metadata.</param>
    /// <param name="buffer">The buffer holding the read members.</param>
    /// <param name="extensionEntries">The entries no member matched, or <see langword="null" />.</param>
    /// <param name="instance">
    /// The instance to bind to, boxed when its type is a value type: a new one, or the one a populated member holds.
    /// </param>
    /// <param name="options">The serializer options.</param>
    private static void Bind(
        TypeMetadata metadata,
        MemberBuffer buffer,
        Dictionary<string, FormatExtensionValue?>? extensionEntries,
        object instance,
        FormatOptions options)
    {
        // A type whose instances cannot implement a callback, as the metadata knows of a sealed type, is not tested.
        if (metadata.MayBeDeserializing)
            (instance as IOnDeserializing)?.OnDeserializing();

        ObjectBinder.AssignMembers(metadata, buffer, instance, options.PreferredObjectCreationHandling);
        PopulateExtensionData(metadata, instance, extensionEntries);

        if (metadata.MayBeDeserialized)
            (instance as IOnDeserialized)?.OnDeserialized();
    }

    /// <summary>
    /// Gets the metadata of <typeparamref name="T" /> under the supplied options, as
    /// <see cref="FormatOptions.GetTypeMetadata" /> returns it, without looking it up again when the options are those
    /// this converter last read with.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    /// <returns>The metadata of <typeparamref name="T" />.</returns>
    /// <remarks>
    /// The options cache one metadata per type, so the remembered metadata is the one the lookup would return. A
    /// converter read with other options looks their metadata up and remembers that instead; the pair is replaced as a
    /// whole, so a converter read on several threads at once never pairs one options instance with another's metadata.
    /// </remarks>
    private TypeMetadata GetReadMetadata(FormatOptions options)
    {
        ReadMetadata? cached = Volatile.Read(ref _readMetadata);
        if (cached is not null && ReferenceEquals(cached.Options, options))
            return cached.Metadata;

        TypeMetadata metadata = options.GetTypeMetadata(typeof(T));
        Volatile.Write(ref _readMetadata, new ReadMetadata(options, metadata));
        return metadata;
    }

#if YAML
    /// <summary>
    /// Assigns the captured unmatched entries to the type's extension-data member, reusing the dictionary the member
    /// already holds or assigning a fresh one through the setter.
    /// </summary>
    /// <param name="metadata">The type metadata.</param>
    /// <param name="instance">The constructed instance.</param>
    /// <param name="entries">The captured unmatched entries, or <see langword="null" /> when none were read.</param>
    [SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The extension-data member may hold any IDictionary<string, object?>, as MetadataResolver accepts; only the fallback is a Dictionary, so narrowing the pattern would stop other dictionaries matching.")]
    private static void PopulateExtensionData(TypeMetadata metadata, object instance, Dictionary<string, object?>? entries)
    {
        if (metadata.ExtensionData is not { } member)
            return;

        if (member.GetValue(instance) is not IDictionary<string, object?> dictionary)
        {
            if (!member.CanSet)
                return;

            dictionary = new Dictionary<string, object?>(StringComparer.Ordinal);
            member.SetValue(instance, dictionary);
        }

        if (entries is null)
            return;

        foreach (KeyValuePair<string, object?> entry in entries)
            dictionary[entry.Key] = entry.Value;
    }
#else
    /// <summary>
    /// Assigns the captured unmatched entries to the type's extension-data member, materializing the member's declared
    /// type or adding into a pre-initialized instance when the member is get-only.
    /// </summary>
    /// <param name="metadata">The type metadata.</param>
    /// <param name="instance">The constructed instance, boxed when its type is a value type.</param>
    /// <param name="entries">The captured unmatched entries, or <see langword="null" /> when none were read.</param>
    private static void PopulateExtensionData(TypeMetadata metadata, object instance, Dictionary<string, FormatNode?>? entries)
    {
        if (entries is null || entries.Count == 0 || metadata.ExtensionData is not { } member)
            return;

        if (member.CanSet)
        {
            object materialized = member.PropertyType == typeof(FormatObject)
                ? new FormatObject(entries)
                : entries;
            member.SetValue(instance, materialized);
            return;
        }

        if (member.GetValue(instance) is IDictionary<string, FormatNode?> existing)
        {
            foreach (KeyValuePair<string, FormatNode?> entry in entries)
                existing[entry.Key] = entry.Value;
        }
    }
#endif

    /// <summary>
    /// Holds the members read for a <typeparamref name="T" /> keyed container that a populated member holds, until they
    /// are bound to that instance, or to a new one when the member holds none.
    /// </summary>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class Population
        : ObjectPopulation
    {
        /// <summary>The metadata of <typeparamref name="T" />.</summary>
        private readonly TypeMetadata _metadata;

        /// <summary>The buffer holding the read members, which is the population's own.</summary>
        private readonly MemberBuffer _buffer;

        /// <summary>The entries no member matched, or <see langword="null" />.</summary>
        private readonly Dictionary<string, FormatExtensionValue?>? _extensionEntries;

        /// <summary>The serializer options.</summary>
        private readonly FormatOptions _options;

        /// <summary>
        /// Initializes a new instance of the <see cref="Population" /> class.
        /// </summary>
        /// <param name="metadata">The metadata of <typeparamref name="T" />.</param>
        /// <param name="buffer">The buffer holding the read members, which the population keeps.</param>
        /// <param name="extensionEntries">The entries no member matched, or <see langword="null" />.</param>
        /// <param name="options">The serializer options.</param>
        internal Population(
            TypeMetadata metadata,
            MemberBuffer buffer,
            Dictionary<string, FormatExtensionValue?>? extensionEntries,
            FormatOptions options)
        {
            _metadata = metadata;
            _buffer = buffer;
            _extensionEntries = extensionEntries;
            _options = options;
        }

        /// <inheritdoc />
        internal override object Create()
        {
            object instance = ObjectBinder.Construct(_metadata, _buffer);
            Bind(_metadata, _buffer, _extensionEntries, instance, _options);
            return instance;
        }

        /// <inheritdoc />
        internal override void Populate(object instance) =>
            Bind(_metadata, _buffer, _extensionEntries, instance, _options);
    }

    /// <summary>
    /// Pairs serializer options with the metadata of <typeparamref name="T" /> they resolve, so that a converter
    /// remembers both as one.
    /// </summary>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class ReadMetadata
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ReadMetadata" /> class.
        /// </summary>
        /// <param name="options">The serializer options.</param>
        /// <param name="metadata">The metadata of <typeparamref name="T" /> the options resolve.</param>
        internal ReadMetadata(FormatOptions options, TypeMetadata metadata)
        {
            Options = options;
            Metadata = metadata;
        }

        /// <summary>
        /// Gets the serializer options.
        /// </summary>
        /// <value>The options.</value>
        internal FormatOptions Options { get; }

        /// <summary>
        /// Gets the metadata of <typeparamref name="T" /> the options resolve.
        /// </summary>
        /// <value>The metadata.</value>
        internal TypeMetadata Metadata { get; }
    }
}
