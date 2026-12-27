// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SerializerOptions.ContainerInProgress.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
namespace Bodu.Text.Bencode;

public sealed partial class BencodeSerializerOptions
#elif TOML
namespace Bodu.Text.Toml;

public sealed partial class TomlSerializerOptions
#elif YAML
namespace Bodu.Text.Yaml;

public sealed partial class YamlSerializerOptions
#endif
{
    /// <summary>
    /// A collection type whose converter a thread is creating, linked to the one it is being created for.
    /// </summary>
    private sealed class ContainerInProgress
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ContainerInProgress" /> class.
        /// </summary>
        /// <param name="options">The options that create the converter.</param>
        /// <param name="type">The collection type.</param>
        /// <param name="outer">The collection type the converter is being created for, if any.</param>
        internal ContainerInProgress(FormatOptions options, Type type, ContainerInProgress? outer)
        {
            Options = options;
            Type = type;
            Outer = outer;
        }

        /// <summary>
        /// Gets the options that create the converter.
        /// </summary>
        /// <value>The options.</value>
        internal FormatOptions Options { get; }

        /// <summary>
        /// Gets the collection type.
        /// </summary>
        /// <value>The type.</value>
        internal Type Type { get; }

        /// <summary>
        /// Gets the collection type the converter is being created for.
        /// </summary>
        /// <value>The link, or <see langword="null" /> for the outermost.</value>
        internal ContainerInProgress? Outer { get; }
    }
}
