// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CatalogVerifier.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Checks that the mappers under comparison do the same work: each must read the values the others read, and write a
/// document that reads back as the catalog it was given.
/// </summary>
/// <remarks>
/// The JSON of a catalog, written by <see cref="JsonSerializer" />, stands for its values, so that no TOML library
/// judges another.
/// </remarks>
internal static class CatalogVerifier
{
    /// <summary>
    /// Verifies that every mapper reads the same catalog from a document.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <exception cref="InvalidOperationException">A mapper reads a different catalog.</exception>
    public static void VerifyReaders(byte[] utf8)
    {
        string expected = JsonSerializer.Serialize(CatalogMappers.ReadBodu(utf8));
        Require(expected, CatalogMappers.ReadTomlyn(utf8), "Tomlyn reads");
        Require(expected, CatalogMappers.ReadTomlynGenerated(utf8), "Tomlyn (generated) reads");
        Require(expected, CatalogMappers.ReadNett(utf8), "Nett reads");
        Require(expected, CatalogMappers.ReadTomlet(utf8), "Tomlet reads");
        Require(expected, CatalogMappers.ReadCsToml(utf8), "CsToml reads");
    }

    /// <summary>
    /// Verifies that every mapper writes a document that reads back as the catalog it was given.
    /// </summary>
    /// <param name="catalog">The catalog to write.</param>
    /// <exception cref="InvalidOperationException">A mapper's document reads back differently.</exception>
    public static void VerifyWriters(ServiceCatalog catalog)
    {
        string expected = JsonSerializer.Serialize(catalog);
        RequireRoundTrip(expected, catalog, CatalogMappers.WriteBodu, "Bodu writes");
        RequireRoundTrip(expected, catalog, CatalogMappers.WriteTomlyn, "Tomlyn writes");
        RequireRoundTrip(expected, catalog, CatalogMappers.WriteTomlynGenerated, "Tomlyn (generated) writes");
        RequireRoundTrip(expected, catalog, CatalogMappers.WriteNett, "Nett writes");
        RequireRoundTrip(expected, catalog, CatalogMappers.WriteTomlet, "Tomlet writes");
        RequireRoundTrip(expected, catalog, CatalogMappers.WriteCsToml, "CsToml writes");
    }

    /// <summary>
    /// Requires a mapper's document to read back as the expected catalog.
    /// </summary>
    /// <param name="expected">The JSON of the expected catalog.</param>
    /// <param name="catalog">The catalog to write.</param>
    /// <param name="write">The mapper's writer.</param>
    /// <param name="what">The operation, named in the exception.</param>
    /// <exception cref="InvalidOperationException">The document reads back differently.</exception>
    private static void RequireRoundTrip(string expected, ServiceCatalog catalog, Action<ArrayBufferWriter<byte>, ServiceCatalog> write, string what)
    {
        var buffer = new ArrayBufferWriter<byte>();
        write(buffer, catalog);
        Require(expected, CatalogMappers.ReadBodu(buffer.WrittenSpan.ToArray()), what);
    }

    /// <summary>
    /// Requires a catalog to hold the expected values.
    /// </summary>
    /// <param name="expected">The JSON of the expected catalog.</param>
    /// <param name="actual">The catalog a mapper produced.</param>
    /// <param name="what">The operation, named in the exception.</param>
    /// <exception cref="InvalidOperationException">The catalogs differ.</exception>
    private static void Require(string expected, ServiceCatalog actual, string what)
    {
        string json = JsonSerializer.Serialize(actual);
        if (!string.Equals(expected, json, StringComparison.Ordinal))
            throw new InvalidOperationException($"{what} a different catalog:\n{json[..Math.Min(600, json.Length)]}\nexpected:\n{expected[..Math.Min(600, expected.Length)]}");
    }
}
