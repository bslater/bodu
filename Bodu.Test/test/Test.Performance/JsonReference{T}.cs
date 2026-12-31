// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonReference{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bodu.Test.Performance;

/// <summary>
/// Provides the operations of <see cref="System.Text.Json" /> over one model, as the references a text format's own
/// operations over the same model are timed against.
/// </summary>
/// <typeparam name="T">The type of the model.</typeparam>
/// <remarks>
/// <see cref="System.Text.Json" /> ships with the runtime, so no change to a Bodu library makes it faster or slower, and
/// it does what the Bodu formats shaped after it do: it reads UTF-8 into a document, a node tree or an object, and
/// writes each of them.
/// </remarks>
public sealed class JsonReference<T>
    : IDisposable
{
    /// <summary>The destination of every writing operation, reused so that none of them grows a buffer.</summary>
    private readonly ArrayBufferWriter<byte> _output;

    /// <summary>The writer of the document and node operations, reset for each write.</summary>
    private readonly Utf8JsonWriter _writer;

    /// <summary>The model the operations read into and write from.</summary>
    private readonly T _model;

    /// <summary>The model as UTF-8 JSON.</summary>
    private readonly byte[] _utf8Json;

    /// <summary>The model as a read-only document.</summary>
    private readonly JsonDocument _document;

    /// <summary>The model as a node tree.</summary>
    private readonly JsonNode _node;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonReference{T}" /> class.
    /// </summary>
    /// <param name="model">The model.</param>
    public JsonReference(T model)
    {
        _model = model;
        _utf8Json = JsonSerializer.SerializeToUtf8Bytes(model);
        _document = JsonDocument.Parse(_utf8Json);
        _node = JsonNode.Parse(_utf8Json)!;
        _output = new ArrayBufferWriter<byte>(_utf8Json.Length * 2);
        _writer = new Utf8JsonWriter(_output);
    }

    /// <summary>
    /// Gets the model as UTF-8 JSON.
    /// </summary>
    /// <value>The bytes every operation reads or writes.</value>
    public ReadOnlySpan<byte> Utf8Json =>
        _utf8Json;

    /// <summary>
    /// Gets the bytes the last writing operation wrote.
    /// </summary>
    /// <value>The bytes, valid until the next writing operation.</value>
    public ReadOnlySpan<byte> Written =>
        _output.WrittenSpan;

    /// <summary>
    /// Releases the document and the writer. No operation may run afterwards.
    /// </summary>
    public void Dispose()
    {
        _document.Dispose();
        _writer.Dispose();
    }

    /// <summary>
    /// Reads every token of the JSON.
    /// </summary>
    public void ReadTokens()
    {
        var reader = new Utf8JsonReader(_utf8Json);
        while (reader.Read())
        {
        }
    }

    /// <summary>
    /// Parses the JSON into a read-only document.
    /// </summary>
    public void ParseDocument()
    {
        using JsonDocument document = JsonDocument.Parse(_utf8Json);
        _ = document.RootElement.ValueKind;
    }

    /// <summary>
    /// Parses the JSON into a node tree, and visits every node, since the parse itself builds none of them.
    /// </summary>
    public void ParseNode() =>
        Visit(JsonNode.Parse(_utf8Json));

    /// <summary>
    /// Reads the JSON into an object.
    /// </summary>
    public void Deserialize() =>
        _ = JsonSerializer.Deserialize<T>(_utf8Json);

    /// <summary>
    /// Writes the read-only document.
    /// </summary>
    public void WriteDocument()
    {
        Reset();
        _document.WriteTo(_writer);
        _writer.Flush();
    }

    /// <summary>
    /// Writes the node tree.
    /// </summary>
    public void WriteNode()
    {
        Reset();
        _node.WriteTo(_writer);
        _writer.Flush();
    }

    /// <summary>
    /// Writes the object.
    /// </summary>
    public void Serialize()
    {
        Reset();
        JsonSerializer.Serialize(_writer, _model);
        _writer.Flush();
    }

    /// <summary>
    /// Visits a node and every node beneath it, which makes a parsed tree build them.
    /// </summary>
    /// <param name="node">The node.</param>
    private static void Visit(JsonNode? node)
    {
        if (node is JsonObject members)
        {
            foreach (KeyValuePair<string, JsonNode?> member in members)
                Visit(member.Value);
        }
        else if (node is JsonArray items)
        {
            foreach (JsonNode? item in items)
                Visit(item);
        }
    }

    /// <summary>
    /// Empties the destination and prepares the writer for another document.
    /// </summary>
    private void Reset()
    {
        _output.ResetWrittenCount();
        _writer.Reset();
    }
}
