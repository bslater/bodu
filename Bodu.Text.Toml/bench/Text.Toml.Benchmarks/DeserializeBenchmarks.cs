// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DeserializeBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using BenchmarkDotNet.Attributes;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures reading a file's UTF-8 bytes into a <see cref="ServiceCatalog" />, after each library's metadata is cached.
/// </summary>
/// <remarks>
/// Bodu, Tomlyn's default, Nett and Tomlet map through reflection or code made at run time; the methods named
/// <c>Generated</c> map through code a source generator wrote at build time.
/// </remarks>
[MemoryDiagnoser]
public class DeserializeBenchmarks
{
    private byte[] _utf8 = [];

    /// <summary>
    /// Gets or sets the document each iteration reads.
    /// </summary>
    [Params(DocumentKind.Small, DocumentKind.Medium, DocumentKind.Large)]
    public DocumentKind Document { get; set; }

    /// <summary>
    /// Builds the document and checks that every library reads the same catalog from it.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _utf8 = BenchmarkDocuments.Create(Document);
        CatalogVerifier.VerifyReaders(_utf8);
    }

    /// <summary>
    /// Reads the catalog with Bodu.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark(Baseline = true)]
    public ServiceCatalog Bodu() =>
        CatalogMappers.ReadBodu(_utf8);

    /// <summary>
    /// Reads the catalog with Tomlyn's reflection-based mapper.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Tomlyn() =>
        CatalogMappers.ReadTomlyn(_utf8);

    /// <summary>
    /// Reads the catalog with Tomlyn's source-generated mapper.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Tomlyn_Generated() =>
        CatalogMappers.ReadTomlynGenerated(_utf8);

    /// <summary>
    /// Reads the catalog with Nett.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Nett() =>
        CatalogMappers.ReadNett(_utf8);

    /// <summary>
    /// Reads the catalog with Tomlet.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Tomlet() =>
        CatalogMappers.ReadTomlet(_utf8);

    /// <summary>
    /// Reads the catalog with CsToml's source-generated mapper.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog CsToml_Generated() =>
        CatalogMappers.ReadCsToml(_utf8);
}
