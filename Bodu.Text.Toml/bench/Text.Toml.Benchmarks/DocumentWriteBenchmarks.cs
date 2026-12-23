// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DocumentWriteBenchmarks.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using BenchmarkDotNet.Attributes;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Measures writing each library's document model as UTF-8 bytes into a reused buffer.
/// </summary>
/// <remarks>
/// A library that writes only text has its text encoded into the buffer, as writing the file would. Carbon.Toml has no
/// writer.
/// </remarks>
[MemoryDiagnoser]
public class DocumentWriteBenchmarks
{
    private readonly ArrayBufferWriter<byte> _buffer = new(4 * 1024 * 1024);
    private TomlNode _bodu = null!;
    private TomlNode _boduWithComments = null!;
    private TomlDocument _boduDocument = null!;
    private Tomlyn.Model.TomlTable _tomlyn = null!;
    private Nett.TomlTable _nett = null!;
    private Tomlet.Models.TomlDocument _tomlet = null!;
    private Tommy.TomlTable _tommy = null!;
    private CsToml.TomlDocument _csToml = null!;

    /// <summary>
    /// Gets or sets the document each iteration writes.
    /// </summary>
    [Params(DocumentKind.Small, DocumentKind.Medium, DocumentKind.LockFile)]
    public DocumentKind Document { get; set; }

    /// <summary>
    /// Reads the document into every library's model, and checks that what each one writes holds the same values.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        byte[] utf8 = BenchmarkDocuments.Create(Document);
        string text = Encoding.UTF8.GetString(utf8);
        _bodu = TomlNode.Parse(utf8)!;
        _boduWithComments = TomlNode.Parse(utf8, new TomlNodeOptions { PreserveComments = true })!;
        _boduDocument = TomlDocument.Parse(utf8);
        _tomlyn = Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(text)!;
        _nett = Nett.Toml.ReadString(text);
        _tomlet = new Tomlet.TomlParser().Parse(text);
        _tommy = Tommy.TOML.Parse(new StringReader(text));
        _csToml = CsToml.CsTomlSerializer.Deserialize<CsToml.TomlDocument>(utf8);

        // Tommy is left out: it writes a float with no fraction as an integer, so 1.00 reads back as 1.
        foreach (Func<int> write in (Func<int>[])[Bodu_TomlNode, Bodu_TomlNode_Serializer, Bodu_TomlNode_Comments, Bodu_TomlDocument, Tomlyn_TomlTable, Nett_TomlTable, Tomlet_TomlDocument, CsToml_TomlDocument])
        {
            _ = write();
            if (!TomlNode.DeepEquals(_bodu, TomlNode.Parse(_buffer.WrittenSpan)))
                throw new InvalidOperationException($"{write.Method.Name} writes a different document.");
        }
    }

    /// <summary>
    /// Writes Bodu's mutable document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark(Baseline = true)]
    public int Bodu_TomlNode()
    {
        _buffer.ResetWrittenCount();
        _bodu.WriteTo(new Utf8TomlWriter(_buffer));
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Bodu's mutable document model through the serializer.
    /// </summary>
    /// <remarks>
    /// Both ways render each value as it is written. The serializer also reuses the state of its writer from one write
    /// to the next, where <see cref="Bodu_TomlNode" /> constructs a writer, and so a state, for each.
    /// </remarks>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Bodu_TomlNode_Serializer()
    {
        _buffer.ResetWrittenCount();
        TomlSerializer.Serialize(_buffer, _bodu);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Bodu's mutable document model with the comments it preserved.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Bodu_TomlNode_Comments()
    {
        _buffer.ResetWrittenCount();
        _boduWithComments.WriteTo(new Utf8TomlWriter(_buffer));
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Bodu's read-only document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Bodu_TomlDocument()
    {
        _buffer.ResetWrittenCount();
        _boduDocument.RootElement.WriteTo(new Utf8TomlWriter(_buffer));
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Tomlyn's document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Tomlyn_TomlTable()
    {
        _buffer.ResetWrittenCount();
        Encoding.UTF8.GetBytes(Tomlyn.TomlSerializer.Serialize(_tomlyn), _buffer);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Nett's document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Nett_TomlTable()
    {
        _buffer.ResetWrittenCount();
        Encoding.UTF8.GetBytes(Nett.Toml.WriteString(_nett), _buffer);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Tomlet's document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Tomlet_TomlDocument()
    {
        _buffer.ResetWrittenCount();
        Encoding.UTF8.GetBytes(_tomlet.SerializedValue, _buffer);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes Tommy's document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Tommy_TomlTable()
    {
        _buffer.ResetWrittenCount();
        using var writer = new StringWriter();
        _tommy.WriteTo(writer);
        Encoding.UTF8.GetBytes(writer.ToString(), _buffer);
        return _buffer.WrittenCount;
    }

    /// <summary>
    /// Writes CsToml's document model.
    /// </summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int CsToml_TomlDocument()
    {
        _buffer.ResetWrittenCount();
        ArrayBufferWriter<byte> buffer = _buffer;
        CsToml.CsTomlSerializer.Serialize(ref buffer, _csToml);
        return _buffer.WrittenCount;
    }
}
