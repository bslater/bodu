// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BenchmarkDocuments.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Builds the TOML documents the benchmarks read, as text composed by hand so that no library's writer shapes them.
/// </summary>
internal static class BenchmarkDocuments
{
    /// <summary>The number of endpoints each generated service has.</summary>
    private const int EndpointsPerService = 3;

    /// <summary>
    /// Creates the UTF-8 bytes of a document, as they are read from a file.
    /// </summary>
    /// <param name="kind">The document to create.</param>
    /// <returns>The document's UTF-8 bytes, without a byte-order mark.</returns>
    public static byte[] Create(DocumentKind kind) =>
        Encoding.UTF8.GetBytes(kind switch
        {
            DocumentKind.Small => CreateCatalog(2),
            DocumentKind.Medium => CreateCatalog(100),
            DocumentKind.Large => CreateCatalog(2_000),
            _ => CreateLockFile(300),
        });

    /// <summary>
    /// Creates a document of tables that hold nothing but basic strings, the one shape Carbon.Toml reads correctly.
    /// </summary>
    /// <param name="tableCount">The number of tables.</param>
    /// <returns>The document's UTF-8 bytes.</returns>
    public static byte[] CreateStringTables(int tableCount)
    {
        var text = new StringBuilder();
        for (int i = 0; i < tableCount; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"[section{i}]\n");
            text.Append(CultureInfo.InvariantCulture, $"name = \"section number {i}\"\n");
            text.Append("path = \"/var/lib/application/data\"\n");
            text.Append("description = \"A plain string value of ordinary length\"\n");
            text.Append("tags = [ \"alpha\", \"beta\", \"gamma\" ]\n\n");
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    /// <summary>
    /// Creates a service catalog.
    /// </summary>
    /// <param name="serviceCount">The number of services.</param>
    /// <returns>The document's text.</returns>
    private static string CreateCatalog(int serviceCount)
    {
        var text = new StringBuilder();
        text.Append("# The service catalog, regenerated nightly.\n");
        text.Append("Title = \"Service catalog\"\n");
        text.Append("Generated = 2026-05-27T07:32:00-08:00\n\n");
        text.Append("[Database]\n");
        text.Append("Server = \"192.168.1.1\"\n");
        text.Append("Ports = [ 8000, 8001, 8002 ]\n");
        text.Append("ConnectionLimit = 5000 # per node\n");
        text.Append("Enabled = true\n");

        for (int i = 0; i < serviceCount; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n# Service {i}\n[[Services]]\n");
            text.Append(CultureInfo.InvariantCulture, $"Name = \"service-{i}\"\n");
            text.Append(CultureInfo.InvariantCulture, $"Host = \"10.0.{i / 256}.{i % 256}\"\n");
            text.Append(CultureInfo.InvariantCulture, $"Port = {8000 + (i % 1000)}\n");
            text.Append(CultureInfo.InvariantCulture, $"Enabled = {(i % 3 == 0 ? "false" : "true")}\n");
            text.Append(CultureInfo.InvariantCulture, $"Weight = {0.5 + (i % 7 * 0.25):0.00}\n");
            text.Append("Tags = [ \"web\", \"public\", \"tier-1\" ]\n");

            for (int j = 0; j < EndpointsPerService; j++)
            {
                text.Append("\n[[Services.Endpoints]]\n");
                text.Append(CultureInfo.InvariantCulture, $"Name = \"endpoint-{j}\"\n");
                text.Append(CultureInfo.InvariantCulture, $"Url = \"https://service-{i}.example.com/v1/resources/{j}\"\n");
                text.Append(CultureInfo.InvariantCulture, $"TimeoutMilliseconds = {1000 * (j + 1)}\n");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Creates a lock file.
    /// </summary>
    /// <param name="packageCount">The number of packages.</param>
    /// <returns>The document's text.</returns>
    private static string CreateLockFile(int packageCount)
    {
        var random = new Random(20260527);
        var text = new StringBuilder();
        Span<byte> hash = stackalloc byte[32];
        text.Append("# This file is generated. It is not intended for manual editing.\nversion = 4\n");

        for (int i = 0; i < packageCount; i++)
        {
            random.NextBytes(hash);
            text.Append("\n[[package]]\n");
            text.Append(CultureInfo.InvariantCulture, $"name = \"package-{i}\"\n");
            text.Append(CultureInfo.InvariantCulture, $"version = \"{i % 9}.{i % 23}.{i % 5}\"\n");
            text.Append("source = \"registry+https://github.com/example/package-index\"\n");
            text.Append(CultureInfo.InvariantCulture, $"checksum = \"{Convert.ToHexString(hash).ToLowerInvariant()}\"\n");
            text.Append("dependencies = [\n");
            for (int j = 0; j < i % 6; j++)
                text.Append(CultureInfo.InvariantCulture, $" \"package-{(i + (j * 7)) % packageCount}\",\n");

            text.Append("]\n");
        }

        return text.ToString();
    }
}
