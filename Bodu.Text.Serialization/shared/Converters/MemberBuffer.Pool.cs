// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberBuffer.Pool.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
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

internal sealed partial class MemberBuffer
{
    /// <summary>
    /// Keeps the buffers one thread lends, one per level of nested object reads, and the level of the reads in progress
    /// on it.
    /// </summary>
    /// <remarks>
    /// Each buffer knows its pool and its level, so giving one back sets the level of its pool without looking the
    /// thread's pool up again.
    /// </remarks>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class Pool
    {
        /// <summary>The number of levels of nested object reads the pool holds before it first grows.</summary>
        private const int InitialDepth = 8;

        /// <summary>The buffers the pool lends, indexed by the level of nested object reads that uses each.</summary>
        private MemberBuffer?[] _buffers = new MemberBuffer?[InitialDepth];

        /// <summary>
        /// Gets or sets the level of nested object reads in progress on the pool's thread, which is the index of the
        /// next buffer the pool lends.
        /// </summary>
        /// <value>The number of buffers in use.</value>
        internal int Depth { get; set; }

        /// <summary>
        /// Lends the buffer of the next level, ready to hold the members of one object of the type described by
        /// <paramref name="metadata" />.
        /// </summary>
        /// <param name="metadata">The metadata of the type whose members the buffer holds.</param>
        /// <returns>The buffer.</returns>
        internal MemberBuffer Rent(TypeMetadata metadata)
        {
            int depth = Depth;
            MemberBuffer?[] buffers = _buffers;
            if (depth == buffers.Length)
            {
                Array.Resize(ref buffers, depth * 2);
                _buffers = buffers;
            }

            MemberBuffer? buffer = buffers[depth];
            if (buffer is null)
            {
                buffer = new MemberBuffer(this, depth);
                buffers[depth] = buffer;
            }

            buffer.Prepare(metadata);

            // The level is taken only once the buffer is ready, so a failure to prepare it leaves the pool as it was.
            Depth = depth + 1;
            return buffer;
        }
    }
}
