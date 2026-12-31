// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EndpointSettings.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using CsToml;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// One endpoint of a <see cref="ServiceSettings" />.
/// </summary>
[TomlSerializedObject]
public sealed partial class EndpointSettings
{
    /// <summary>Gets or sets the endpoint's name.</summary>
    [TomlValueOnSerialized]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the endpoint's address.</summary>
    [TomlValueOnSerialized]
    public string Url { get; set; } = string.Empty;

    /// <summary>Gets or sets the endpoint's timeout, in milliseconds.</summary>
    [TomlValueOnSerialized]
    public int TimeoutMilliseconds { get; set; }
}
