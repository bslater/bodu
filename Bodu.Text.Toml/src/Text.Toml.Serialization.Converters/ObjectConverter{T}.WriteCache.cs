// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.WriteCache.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Serialization.Metadata;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization.Converters;

internal sealed partial class ObjectConverter<T>
{
    /// <summary>Whether an instance written may implement <see cref="IOnSerializing" />: <typeparamref name="T" /> implements it, or is not sealed, so a derived type may.</summary>
    private readonly bool _maySerializing = !typeof(T).IsSealed || typeof(IOnSerializing).IsAssignableFrom(typeof(T));

    /// <summary>Whether an instance written may implement <see cref="IOnSerialized" />: <typeparamref name="T" /> implements it, or is not sealed, so a derived type may.</summary>
    private readonly bool _maySerialized = !typeof(T).IsSealed || typeof(IOnSerialized).IsAssignableFrom(typeof(T));

    /// <summary>The metadata and encoded member keys the converter last wrote with, and the options they were resolved for; <see langword="null" /> until the first write.</summary>
    private WriteCache? _writeCache;

    /// <summary>
    /// Gets the metadata of <typeparamref name="T" /> under the specified options, with each member's key encoded as
    /// the writer writes it, resolving them on the first write with those options.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    /// <returns>The metadata and encoded keys.</returns>
    /// <remarks>
    /// The options cache their converters, so a converter normally serves one options instance, and the metadata the
    /// options resolve for <typeparamref name="T" /> is the same instance on every call. A converter registered on more
    /// than one options instance resolves the metadata again when the options it is called with change, so each write
    /// uses the metadata of its own options. The cache is replaced as a whole, so a thread that reads it while another
    /// replaces it sees one consistent entry.
    /// </remarks>
    private WriteCache GetWriteCache(TomlSerializerOptions options)
    {
        WriteCache? cache = _writeCache;
        if (cache is not null && ReferenceEquals(cache.Options, options))
            return cache;

        cache = new WriteCache(options, options.GetTypeMetadata(typeof(T)));
        _writeCache = cache;
        return cache;
    }

    /// <summary>
    /// Holds the metadata of <typeparamref name="T" /> resolved for one options instance, with the encoded key of each
    /// of its members.
    /// </summary>
    private sealed class WriteCache
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="WriteCache" /> class, encoding each member's key.
        /// </summary>
        /// <param name="options">The options the metadata was resolved for.</param>
        /// <param name="metadata">The metadata of <typeparamref name="T" />.</param>
        internal WriteCache(TomlSerializerOptions options, TypeMetadata metadata)
        {
            Options = options;
            Metadata = metadata;

            ReadOnlySpan<PropertyMetadata> properties = metadata.Properties;
            string[] names = new string[properties.Length];
            for (int i = 0; i < names.Length; i++)
                names[i] = properties[i].WireName;

            Keys = new TomlPropertyKeys(names);
        }

        /// <summary>
        /// Gets the options the metadata was resolved for.
        /// </summary>
        /// <value>The options.</value>
        internal TomlSerializerOptions Options { get; }

        /// <summary>
        /// Gets the metadata of <typeparamref name="T" />.
        /// </summary>
        /// <value>The metadata.</value>
        internal TypeMetadata Metadata { get; }

        /// <summary>
        /// Gets the members' keys, the wire names in the order of <see cref="TypeMetadata.Properties" />, each encoded
        /// as the writer writes it.
        /// </summary>
        /// <value>The encoded keys.</value>
        internal TomlPropertyKeys Keys { get; }
    }
}
