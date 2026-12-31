// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ValueHolder{T}.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Holds one member, so that a probe can ask a mapper to write and read a given type.
/// </summary>
/// <typeparam name="T">The member's type.</typeparam>
[CsToml.TomlSerializedObject]
public sealed partial class ValueHolder<T>
{
    /// <summary>
    /// Gets or sets the member.
    /// </summary>
    [CsToml.TomlValueOnSerialized]
    public T? Value { get; set; }
}
