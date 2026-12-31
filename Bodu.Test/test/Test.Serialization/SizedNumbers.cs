// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SizedNumbers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A list that cannot be created without its elements, and whose only member that can be set is one it inherits, its
/// capacity.
/// </summary>
public sealed class SizedNumbers
    : List<int>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SizedNumbers" /> class.
    /// </summary>
    /// <param name="items">The elements.</param>
    public SizedNumbers(IEnumerable<int> items)
        : base(items)
    {
    }
}
