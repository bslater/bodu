// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ServiceSettings.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using CsToml;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// One entry of a <see cref="ServiceCatalog" />'s array of tables.
/// </summary>
[TomlSerializedObject]
public sealed partial class ServiceSettings
{
    /// <summary>Gets or sets the service's name.</summary>
    [TomlValueOnSerialized]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the host the service runs on.</summary>
    [TomlValueOnSerialized]
    public string Host { get; set; } = string.Empty;

    /// <summary>Gets or sets the port the service listens on.</summary>
    [TomlValueOnSerialized]
    public int Port { get; set; }

    /// <summary>Gets or sets a value indicating whether the service is enabled.</summary>
    [TomlValueOnSerialized]
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the service's share of the traffic.</summary>
    [TomlValueOnSerialized]
    public double Weight { get; set; }

    /// <summary>Gets or sets the service's tags.</summary>
    [TomlValueOnSerialized]
    public List<string> Tags { get; set; } = [];

    /// <summary>Gets or sets the endpoints, written as a nested array of tables.</summary>
    [TomlValueOnSerialized]
    public List<EndpointSettings> Endpoints { get; set; } = [];
}
