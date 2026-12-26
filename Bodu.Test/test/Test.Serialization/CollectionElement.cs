// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionElement.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// An element that a serializer writes as an object, for a test of a collection of them.
/// </summary>
public sealed record CollectionElement
{
    /// <summary>
    /// Gets or sets the name of the element.
    /// </summary>
    /// <value>The name.</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the number of the element.
    /// </summary>
    /// <value>The number.</value>
    public int Number { get; set; }
}
