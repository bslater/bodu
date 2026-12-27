// ---------------------------------------------------------------------------------------------------------------
// <copyright file="AlternatingList.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A list of dictionaries that hold lists of this type, equal to another that holds equal dictionaries in the same
/// order.
/// </summary>
public sealed class AlternatingList
    : List<AlternatingMap>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AlternatingList" /> class that is empty.
    /// </summary>
    public AlternatingList()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AlternatingList" /> class.
    /// </summary>
    /// <param name="items">The dictionaries it holds.</param>
    public AlternatingList(IEnumerable<AlternatingMap> items)
        : base(items)
    {
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) =>
        obj is AlternatingList other && this.SequenceEqual(other);

    /// <inheritdoc />
    public override int GetHashCode() =>
        Count;
}
