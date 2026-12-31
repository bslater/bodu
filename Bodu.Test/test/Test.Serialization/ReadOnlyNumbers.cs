// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ReadOnlyNumbers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace Bodu.Test.Serialization;

/// <summary>
/// A collection derived from one of the framework's that cannot be created without its elements.
/// </summary>
public sealed class ReadOnlyNumbers
    : ReadOnlyCollection<int>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyNumbers" /> class.
    /// </summary>
    /// <param name="items">The elements.</param>
    public ReadOnlyNumbers(IEnumerable<int> items)
        : base([.. items])
    {
    }
}
