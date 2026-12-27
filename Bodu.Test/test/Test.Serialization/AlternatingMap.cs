// ---------------------------------------------------------------------------------------------------------------
// <copyright file="AlternatingMap.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A dictionary of lists that hold dictionaries of this type, equal to another that holds equal entries in the same
/// order.
/// </summary>
public sealed class AlternatingMap
    : Dictionary<string, AlternatingList>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AlternatingMap" /> class that is empty.
    /// </summary>
    public AlternatingMap()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AlternatingMap" /> class.
    /// </summary>
    /// <param name="entries">The entries it holds.</param>
    public AlternatingMap(IEnumerable<KeyValuePair<string, AlternatingList>> entries)
        : base(entries)
    {
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) =>
        obj is AlternatingMap other && this.SequenceEqual(other);

    /// <inheritdoc />
    public override int GetHashCode() =>
        Count;
}
