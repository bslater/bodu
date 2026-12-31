// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberOf{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A model with one member, for a test of how a serializer maps the type of a member.
/// </summary>
/// <typeparam name="T">The type of the member.</typeparam>
public sealed class MemberOf<T>
{
    /// <summary>
    /// Gets or sets the member.
    /// </summary>
    /// <value>The value under test.</value>
    public T Value { get; set; } = default!;
}
