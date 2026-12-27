// ---------------------------------------------------------------------------------------------------------------
// <copyright file="NestedMap.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A dictionary of its own type, equal to another that holds equal entries in the same order.
/// </summary>
public sealed class NestedMap
    : Dictionary<string, NestedMap>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NestedMap" /> class that is empty.
    /// </summary>
    public NestedMap()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NestedMap" /> class.
    /// </summary>
    /// <param name="entries">The entries it holds.</param>
    public NestedMap(IEnumerable<KeyValuePair<string, NestedMap>> entries)
        : base(entries)
    {
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) =>
        obj is NestedMap other && this.SequenceEqual(other);

    /// <inheritdoc />
    public override int GetHashCode() =>
        Count;
}
