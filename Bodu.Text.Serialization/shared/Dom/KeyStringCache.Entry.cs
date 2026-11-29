// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCache.Entry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

// A slot of the key cache that one parse of a TOML or YAML document keeps; see KeyStringCache.cs.
#if TOML || YAML
#if TOML
namespace Bodu.Text.Toml.Reader;
#else
namespace Bodu.Text.Yaml.Reader;
#endif

internal sealed partial class KeyStringCache
{
    /// <summary>
    /// A slot of the table of kept keys: a decoded key, the hash of its bytes, and where its bytes lie in the key
    /// store.
    /// </summary>
    private readonly struct Entry
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Entry" /> struct.
        /// </summary>
        /// <param name="value">The string the key decodes to.</param>
        /// <param name="hash">The hash of the key's bytes.</param>
        /// <param name="start">The offset in the key store at which the key's bytes begin.</param>
        /// <param name="length">The number of bytes in the key.</param>
        public Entry(string value, int hash, int start, int length)
        {
            Value = value;
            Hash = hash;
            Start = start;
            Length = length;
        }

        /// <summary>
        /// Gets the string the key decodes to.
        /// </summary>
        /// <value>The decoded key, or <see langword="null" /> for a free slot.</value>
        public string? Value { get; }

        /// <summary>
        /// Gets the hash of the key's bytes.
        /// </summary>
        /// <value>The hash, compared before the bytes so that most slots a lookup passes are rejected at once.</value>
        public int Hash { get; }

        /// <summary>
        /// Gets the offset in the key store at which the key's bytes begin.
        /// </summary>
        /// <value>The start of the key's UTF-8 text in the key store.</value>
        public int Start { get; }

        /// <summary>
        /// Gets the number of bytes in the key.
        /// </summary>
        /// <value>The length of the key's UTF-8 text.</value>
        public int Length { get; }
    }
}
#endif
