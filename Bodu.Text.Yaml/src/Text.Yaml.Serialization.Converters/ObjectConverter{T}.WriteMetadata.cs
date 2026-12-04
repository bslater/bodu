// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.WriteMetadata.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Yaml.Serialization.Metadata;

namespace Bodu.Text.Yaml.Serialization.Converters;

internal sealed partial class ObjectConverter<T>
{
    /// <summary>What a write needs of the type, cached for the options this converter last wrote with, or <see langword="null" /> before its first write.</summary>
    private WriteMetadata? _writeMetadata;

    /// <summary>
    /// Gets what a write needs of the type under the options, resolving it on the type's first write with them.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    /// <returns>The cached write metadata.</returns>
    /// <remarks>
    /// The options resolve one converter per type, and this converter is the one they resolved for
    /// <typeparamref name="T" />, so the metadata is looked up once rather than for every instance written; a converter
    /// called with other options looks it up for them in its place. The options cache the metadata themselves, so the
    /// instance cached here is the one a lookup returns.
    /// </remarks>
    private WriteMetadata GetWriteMetadata(YamlSerializerOptions options)
    {
        WriteMetadata? cached = _writeMetadata;
        if (cached is null || !ReferenceEquals(cached.Options, options))
            _writeMetadata = cached = new WriteMetadata(options, options.GetTypeMetadata(typeof(T)));

        return cached;
    }

    /// <summary>
    /// Holds what writing an instance of <typeparamref name="T" /> needs under one options instance: the type's
    /// metadata, and for a type with extension data the declared wire names an extension-data key may not repeat.
    /// </summary>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    private sealed class WriteMetadata
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="WriteMetadata" /> class.
        /// </summary>
        /// <param name="options">The serializer options the metadata was resolved under.</param>
        /// <param name="metadata">The type's metadata.</param>
        internal WriteMetadata(YamlSerializerOptions options, TypeMetadata metadata)
        {
            Options = options;
            Metadata = metadata;
            if (metadata.ExtensionData is null)
                return;

            var declared = new HashSet<string>(StringComparer.Ordinal);
            foreach (PropertyMetadata property in metadata.Properties)
                declared.Add(property.WireName);

            DeclaredWireNames = declared;
        }

        /// <summary>
        /// Gets the options the metadata was resolved under.
        /// </summary>
        /// <value>The serializer options.</value>
        internal YamlSerializerOptions Options { get; }

        /// <summary>
        /// Gets the type's metadata.
        /// </summary>
        /// <value>The type metadata.</value>
        internal TypeMetadata Metadata { get; }

        /// <summary>
        /// Gets every declared member's wire name, which no extension-data key may repeat, or <see langword="null" />
        /// for a type without extension data. The set is only read once built, so concurrent writes share it.
        /// </summary>
        /// <value>The declared wire names, or <see langword="null" />.</value>
        internal HashSet<string>? DeclaredWireNames { get; }
    }
}
