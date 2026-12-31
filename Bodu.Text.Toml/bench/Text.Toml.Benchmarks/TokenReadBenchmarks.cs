// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TokenReadBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using BenchmarkDotNet.Attributes;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures the forward-only readers: every token or event of the document is read, and no value is decoded.
/// </summary>
/// <remarks>
/// Bodu and Tomlyn are the only libraries in the comparison with a public forward-only reader.
/// </remarks>
[MemoryDiagnoser]
public class TokenReadBenchmarks
{
    private byte[] _utf8 = [];
    private string _text = string.Empty;

    /// <summary>
    /// Gets or sets the document each iteration reads.
    /// </summary>
    [Params(DocumentKind.Small, DocumentKind.Medium, DocumentKind.LockFile)]
    public DocumentKind Document { get; set; }

    /// <summary>
    /// Builds the document.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _utf8 = BenchmarkDocuments.Create(Document);
        _text = Encoding.UTF8.GetString(_utf8);
    }

    /// <summary>
    /// Reads Bodu's tokens over UTF-8 bytes.
    /// </summary>
    /// <returns>The number of tokens.</returns>
    [Benchmark(Baseline = true)]
    public int Bodu_Utf8TomlReader()
    {
        var reader = new Utf8TomlReader(_utf8);
        int count = 0;
        while (reader.Read())
            count++;

        return count;
    }

    /// <summary>
    /// Reads Tomlyn's events over text that is already decoded.
    /// </summary>
    /// <returns>The number of events.</returns>
    [Benchmark]
    public int Tomlyn_TomlParser()
    {
        Tomlyn.Parsing.TomlParser parser = Tomlyn.Parsing.TomlParser.Create(_text);
        int count = 0;
        while (parser.MoveNext())
            count++;

        return count;
    }
}
