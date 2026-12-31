// ---------------------------------------------------------------------------------------------------------------
// <copyright file="NestedList.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A list of its own type, equal to another that holds equal lists in the same order.
/// </summary>
public sealed class NestedList
    : List<NestedList>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NestedList" /> class that is empty.
    /// </summary>
    public NestedList()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NestedList" /> class.
    /// </summary>
    /// <param name="items">The lists it holds.</param>
    public NestedList(IEnumerable<NestedList> items)
        : base(items)
    {
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) =>
        obj is NestedList other && this.SequenceEqual(other);

    /// <inheritdoc />
    public override int GetHashCode() =>
        Count;
}
