// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FirstCallBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures the first <see cref="ServiceCatalog" /> read in a fresh process, which is what a program that loads its
/// settings once at startup waits through.
/// </summary>
/// <remarks>
/// Each launch is a new process that reads once, so the measurement includes loading the library's assembly, compiling
/// its methods and building its metadata. <see cref="DeserializeBenchmarks" /> measures the reads that follow.
/// </remarks>
[MemoryDiagnoser]
[SimpleJob(RunStrategy.ColdStart, launchCount: 20, warmupCount: 0, iterationCount: 1, invocationCount: 1)]
public class FirstCallBenchmarks
{
    private byte[] _utf8 = [];

    /// <summary>
    /// Builds the document, without touching any library.
    /// </summary>
    [GlobalSetup]
    public void Setup() =>
        _utf8 = BenchmarkDocuments.Create(DocumentKind.Small);

    /// <summary>
    /// Reads the process's first catalog with Bodu.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark(Baseline = true)]
    public ServiceCatalog Bodu() =>
        CatalogMappers.ReadBodu(_utf8);

    /// <summary>
    /// Reads the process's first catalog with Tomlyn's reflection-based mapper.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Tomlyn() =>
        CatalogMappers.ReadTomlyn(_utf8);

    /// <summary>
    /// Reads the process's first catalog with Tomlyn's source-generated mapper.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Tomlyn_Generated() =>
        CatalogMappers.ReadTomlynGenerated(_utf8);

    /// <summary>
    /// Reads the process's first catalog with Nett.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Nett() =>
        CatalogMappers.ReadNett(_utf8);

    /// <summary>
    /// Reads the process's first catalog with Tomlet.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog Tomlet() =>
        CatalogMappers.ReadTomlet(_utf8);

    /// <summary>
    /// Reads the process's first catalog with CsToml's source-generated mapper.
    /// </summary>
    /// <returns>The catalog.</returns>
    [Benchmark]
    public ServiceCatalog CsToml_Generated() =>
        CatalogMappers.ReadCsToml(_utf8);
}
