// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DocumentParseBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using BenchmarkDotNet.Attributes;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Nodes;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures reading a file's UTF-8 bytes into each library's document model.
/// </summary>
/// <remarks>
/// A library that reads only text decodes the bytes first, as reading the file would. Carbon.Toml is absent: it fails
/// on an integer array and on an array of tables, so <see cref="StringTableParseBenchmarks" /> measures it instead.
/// </remarks>
[MemoryDiagnoser]
public class DocumentParseBenchmarks
{
    private static readonly TomlNodeOptions s_preserveComments = new() { PreserveComments = true };

    private byte[] _utf8 = [];

    /// <summary>
    /// Gets or sets the document each iteration reads.
    /// </summary>
    [Params(DocumentKind.Small, DocumentKind.Medium, DocumentKind.Large, DocumentKind.LockFile)]
    public DocumentKind Document { get; set; }

    /// <summary>
    /// Builds the document.
    /// </summary>
    [GlobalSetup]
    public void Setup() =>
        _utf8 = BenchmarkDocuments.Create(Document);

    /// <summary>
    /// Reads Bodu's mutable document model, the counterpart of the other libraries' models.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark(Baseline = true)]
    public TomlNode? Bodu_TomlNode() =>
        TomlNode.Parse(_utf8);

    /// <summary>
    /// Reads Bodu's mutable document model with the document's comments.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public TomlNode? Bodu_TomlNode_Comments() =>
        TomlNode.Parse(_utf8, s_preserveComments);

    /// <summary>
    /// Reads Bodu's read-only document model, which decodes a string only when it is asked for.
    /// </summary>
    /// <returns>The document's root value kind.</returns>
    [Benchmark]
    public TomlValueKind Bodu_TomlDocument()
    {
        using TomlDocument document = TomlDocument.Parse(_utf8);
        return document.RootElement.ValueKind;
    }

    /// <summary>
    /// Reads Tomlyn's document model.
    /// </summary>
    /// <returns>The document's root.</returns>
    [Benchmark]
    public Tomlyn.Model.TomlTable? Tomlyn_TomlTable() =>
        Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(Encoding.UTF8.GetString(_utf8));

    /// <summary>
    /// Reads Tomlyn's syntax tree, which keeps every comment and space of the source.
    /// </summary>
    /// <returns>The syntax tree.</returns>
    [Benchmark]
    public Tomlyn.Syntax.DocumentSyntax Tomlyn_SyntaxTree() =>
        Tomlyn.Parsing.SyntaxParser.Parse(Encoding.UTF8.GetString(_utf8));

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
    /// Reads CsToml's document model, which decodes a string only when it is asked for.
    /// </summary>
    /// <returns>The document.</returns>
    [Benchmark]
    public CsToml.TomlDocument CsToml_TomlDocument() =>
        CsToml.CsTomlSerializer.Deserialize<CsToml.TomlDocument>(_utf8);
}
