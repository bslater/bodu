// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SerializeBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using BenchmarkDotNet.Attributes;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures writing a <see cref="ServiceCatalog" /> as UTF-8 bytes into a reused buffer, after each library's metadata
/// is cached.
/// </summary>
/// <remarks>
/// A library that writes only text has its text encoded into the buffer, as writing the file would.
/// </remarks>
[MemoryDiagnoser]
public class SerializeBenchmarks
{
    private readonly ArrayBufferWriter<byte> _buffer = new(4 * 1024 * 1024);
    private ServiceCatalog _catalog = new();

    /// <summary>
    /// Gets or sets the document whose catalog each iteration writes.
    /// </summary>
    [Params(DocumentKind.Small, DocumentKind.Medium, DocumentKind.Large)]
    public DocumentKind Document { get; set; }

    /// <summary>
    /// Builds the catalog and checks that every library's document reads back as it.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _catalog = CatalogMappers.ReadBodu(BenchmarkDocuments.Create(Document));
        CatalogVerifier.VerifyWriters(_catalog);
    }

    /// <summary>
    /// Writes the catalog with Bodu.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark(Baseline = true)]
    public int Bodu()
    {
        _buffer.ResetWrittenCount();
        CatalogMappers.WriteBodu(_buffer, _catalog);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes the catalog with Tomlyn's reflection-based mapper.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Tomlyn()
    {
        _buffer.ResetWrittenCount();
        CatalogMappers.WriteTomlyn(_buffer, _catalog);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes the catalog with Tomlyn's source-generated mapper.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Tomlyn_Generated()
    {
        _buffer.ResetWrittenCount();
        CatalogMappers.WriteTomlynGenerated(_buffer, _catalog);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes the catalog with Nett.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Nett()
    {
        _buffer.ResetWrittenCount();
        CatalogMappers.WriteNett(_buffer, _catalog);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes the catalog with Tomlet.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Tomlet()
    {
        _buffer.ResetWrittenCount();
        CatalogMappers.WriteTomlet(_buffer, _catalog);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes the catalog with CsToml's source-generated mapper.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int CsToml_Generated()
    {
        _buffer.ResetWrittenCount();
        CatalogMappers.WriteCsToml(_buffer, _catalog);
        return _buffer.WrittenCount;
    }
}
