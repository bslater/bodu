// ---------------------------------------------------------------------------------------------------------------
// <copyright file="StringTableParseBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using BenchmarkDotNet.Attributes;
using Bodu.Text.Toml.Nodes;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures reading a document of nothing but tables, basic strings and string arrays, the one shape that all seven
/// libraries read correctly.
/// </summary>
[MemoryDiagnoser]
public class StringTableParseBenchmarks
{
    private byte[] _utf8 = [];

    /// <summary>
    /// Builds a document of one hundred tables.
    /// </summary>
    [GlobalSetup]
    public void Setup() =>
        _utf8 = BenchmarkDocuments.CreateStringTables(100);

    /// <summary>
    /// Reads Bodu's mutable document model.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark(Baseline = true)]
    public TomlNode? Bodu_TomlNode() =>
        TomlNode.Parse(_utf8);

    /// <summary>
    /// Reads Tomlyn's document model.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public Tomlyn.Model.TomlTable? Tomlyn_TomlTable() =>
        Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(Encoding.UTF8.GetString(_utf8));

    /// <summary>
    /// Reads Nett's document model.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public Nett.TomlTable Nett_TomlTable() =>
        Nett.Toml.ReadString(Encoding.UTF8.GetString(_utf8));

    /// <summary>
    /// Reads Tomlet's document model.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public Tomlet.Models.TomlDocument Tomlet_TomlDocument() =>
        new Tomlet.TomlParser().Parse(Encoding.UTF8.GetString(_utf8));

    /// <summary>
    /// Reads Tommy's document model.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public Tommy.TomlTable Tommy_TomlTable()
    {
        using var reader = new StringReader(Encoding.UTF8.GetString(_utf8));
        return Tommy.TOML.Parse(reader);
    }

    /// <summary>
    /// Reads Carbon.Toml's model, a JSON object whose values are all strings.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public Carbon.Json.JsonObject Carbon_JsonObject() =>
        Carbon.Toml.Toml.Parse(Encoding.UTF8.GetString(_utf8));

    /// <summary>
    /// Reads CsToml's document model.
    /// </summary>
    /// <returns>The document.</returns>
    [Benchmark]
    public CsToml.TomlDocument CsToml_TomlDocument() =>
        CsToml.CsTomlSerializer.Deserialize<CsToml.TomlDocument>(_utf8);
}
