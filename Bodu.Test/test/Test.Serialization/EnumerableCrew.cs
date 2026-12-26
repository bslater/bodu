// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumerableCrew.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Test.Serialization;

/// <summary>
/// A model that enumerates one of its members, all of which only its constructor sets.
/// </summary>
public sealed class EnumerableCrew
    : IEnumerable<string>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EnumerableCrew" /> class.
    /// </summary>
    /// <param name="name">The name of the crew.</param>
    /// <param name="people">The names of its people.</param>
    public EnumerableCrew(string name, List<string> people)
    {
        Name = name;
        People = people;
    }

    /// <summary>
    /// Gets the name of the crew.
    /// </summary>
    /// <value>The name.</value>
    public string Name { get; }

    /// <summary>
    /// Gets the people of the crew.
    /// </summary>
    /// <value>The names of the people.</value>
    public List<string> People { get; }

    /// <inheritdoc />
    public IEnumerator<string> GetEnumerator() =>
        People.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
