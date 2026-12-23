// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceEndpoint.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Performance;

/// <summary>
/// Represents an endpoint of a <see cref="PerformanceService" />.
/// </summary>
public sealed class PerformanceEndpoint
{
    /// <summary>
    /// Gets or sets the endpoint's name.
    /// </summary>
    /// <value>The name.</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address the endpoint answers.
    /// </summary>
    /// <value>The address, as text.</value>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time after which a request is abandoned.
    /// </summary>
    /// <value>The time, in milliseconds.</value>
    public int TimeoutMilliseconds { get; set; }
}
