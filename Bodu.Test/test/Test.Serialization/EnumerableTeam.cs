// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumerableTeam.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Test.Serialization;

/// <summary>
/// A model that enumerates one of its members, all of which can be set.
/// </summary>
public sealed class EnumerableTeam
    : IEnumerable<string>
{
    /// <summary>
    /// Gets or sets the name of the team.
    /// </summary>
    /// <value>The name.</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the people of the team.
    /// </summary>
    /// <value>The names of the people.</value>
    public List<string> People { get; set; } = [];

    /// <inheritdoc />
    public IEnumerator<string> GetEnumerator() =>
        People.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
