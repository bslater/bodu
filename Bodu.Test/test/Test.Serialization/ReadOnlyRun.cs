// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ReadOnlyRun.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Test.Serialization;

/// <summary>
/// A collection that is a value type, and none of whose members can be set.
/// </summary>
public readonly struct ReadOnlyRun
    : IReadOnlyCollection<int>
{
    /// <summary>The first element.</summary>
    private readonly int _start;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyRun" /> struct.
    /// </summary>
    /// <param name="start">The first element.</param>
    /// <param name="length">The number of elements.</param>
    public ReadOnlyRun(int start, int length)
    {
        _start = start;
        Count = length;
    }

    /// <inheritdoc />
    public int Count { get; }

    /// <inheritdoc />
    public IEnumerator<int> GetEnumerator() =>
        Enumerable.Range(_start, Count).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
