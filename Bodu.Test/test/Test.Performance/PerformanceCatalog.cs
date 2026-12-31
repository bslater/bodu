// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceCatalog.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Performance;

/// <summary>
/// Represents a service catalog, the model a text format's performance tests write in that format and in JSON: a few
/// members, a nested table, and rows that hold every common kind of value and rows of their own.
/// </summary>
public sealed class PerformanceCatalog
{
    /// <summary>The number of endpoints each service has.</summary>
    public const int EndpointsPerService = 3;

    /// <summary>
    /// Gets or sets the catalog's title.
    /// </summary>
    /// <value>The title.</value>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the instant the catalog was generated.
    /// </summary>
    /// <value>The instant, with its offset.</value>
    public DateTimeOffset Generated { get; set; }

    /// <summary>
    /// Gets or sets the ports the catalog's server listens on.
    /// </summary>
    /// <value>The ports.</value>
    public int[] Ports { get; set; } = [];

    /// <summary>
    /// Gets or sets the services.
    /// </summary>
    /// <value>The services, in order.</value>
    public List<PerformanceService> Services { get; set; } = [];

    /// <summary>
    /// Creates a catalog, the same one whenever it is called with the same number.
    /// </summary>
    /// <param name="serviceCount">The number of services.</param>
    /// <returns>The catalog, about 500 bytes of JSON for each service.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="serviceCount" /> is negative.</exception>
    public static PerformanceCatalog Create(int serviceCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(serviceCount);

        var catalog = new PerformanceCatalog
        {
            Title = "Service catalog",
            Generated = new DateTimeOffset(2026, 5, 27, 7, 32, 0, TimeSpan.FromHours(-8)),
            Ports = [8000, 8001, 8002],
        };
        for (int i = 0; i < serviceCount; i++)
        {
            var service = new PerformanceService
            {
                Name = $"service-{i}",
                Host = $"10.0.{i / 256}.{i % 256}",
                Port = 8000 + (i % 1000),
                Enabled = i % 3 != 0,
                Weight = 0.5 + (i % 7 * 0.25),
                Tags = ["web", "public", "tier-1"],
            };
            for (int j = 0; j < EndpointsPerService; j++)
            {
                service.Endpoints.Add(new PerformanceEndpoint
                {
                    Name = $"endpoint-{j}",
                    Url = $"https://service-{i}.example.com/v1/resources/{j}",
                    TimeoutMilliseconds = 1000 * (j + 1),
                });
            }

            catalog.Services.Add(service);
        }

        return catalog;
    }
}
