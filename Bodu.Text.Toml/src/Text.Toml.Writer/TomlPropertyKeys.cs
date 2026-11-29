// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlPropertyKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Holds the keys an object converter writes to the tables it opens, in the order it writes them, each encoded once as
/// the writer writes it: bare when it matches the bare-key grammar, basic-quoted and escaped otherwise.
/// </summary>
/// <remarks>
/// <para>
/// The converter hands the keys to the writer through <see cref="Utf8TomlWriter.UsePropertyKeys" /> when it opens a
/// table. A key then written to that table that is one of these instances, at or after the last one written, is written
/// from its encoding, with no check for an unpaired surrogate and, while every key of the table came from here, no
/// check for a duplicate: the keys are the distinct wire names of the type's members.
/// </para>
/// <para>
/// The instance is immutable once constructed and is shared by every write of the converter's type under one options
/// instance, on any thread.
/// </para>
/// </remarks>
internal sealed class TomlPropertyKeys
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TomlPropertyKeys" /> class, encoding each key.
    /// </summary>
    /// <param name="names">The key texts, distinct and in the order the converter writes them.</param>
    internal TomlPropertyKeys(string[] names)
    {
        Names = names;
        Encoded = new byte[]?[names.Length];
        for (int i = 0; i < names.Length; i++)
            Encoded[i] = TomlTextEncoder.EncodeKey(names[i]);
    }

    /// <summary>
    /// Gets the key texts, the instances the converter writes.
    /// </summary>
    /// <value>The key texts.</value>
    internal string[] Names { get; }

    /// <summary>
    /// Gets the encoding of each key, or <see langword="null" /> for a key holding an unpaired surrogate, which the
    /// writer checks and rejects as it would any other.
    /// </summary>
    /// <value>The encoded keys, in the order of <see cref="Names" />.</value>
    internal byte[]?[] Encoded { get; }
}
