// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceService.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Performance;

/// <summary>
/// Represents a service of a <see cref="PerformanceCatalog" />.
/// </summary>
public sealed class PerformanceService
{
    /// <summary>
    /// Gets or sets the service's name.
    /// </summary>
    /// <value>The name.</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of the host the service runs on.
    /// </summary>
    /// <value>The address, as text.</value>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the port the service listens on.
    /// </summary>
    /// <value>The port.</value>
    public int Port { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the service takes requests.
    /// </summary>
    /// <value><see langword="true" /> when it does.</value>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the service's share of the requests.
    /// </summary>
    /// <value>The share.</value>
    public double Weight { get; set; }

    /// <summary>
    /// Gets or sets the service's tags.
    /// </summary>
    /// <value>The tags.</value>
    public string[] Tags { get; set; } = [];

    /// <summary>
    /// Gets or sets the service's endpoints.
    /// </summary>
    /// <value>The endpoints, in order.</value>
    public List<PerformanceEndpoint> Endpoints { get; set; } = [];
}
