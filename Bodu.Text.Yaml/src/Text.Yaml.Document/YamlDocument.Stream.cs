// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocument.Stream.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml.Document;

/// <summary>
/// Multi-document stream parsing for <see cref="YamlDocument" />.
/// </summary>
public sealed partial class YamlDocument
{
    /// <summary>
    /// Parses every document in a multi-document YAML stream from UTF-8 source.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML stream.</param>
    /// <returns>The parsed documents, in stream order.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static IReadOnlyList<YamlDocument> ParseAllDocuments(ReadOnlySpan<byte> utf8Yaml) =>
        ParseAllDocuments(utf8Yaml, default);

    /// <summary>
    /// Parses every document in a multi-document YAML stream from UTF-8 source using the specified options.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML stream.</param>
    /// <param name="options">The parsing options.</param>
    /// <returns>The parsed documents, in stream order.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static IReadOnlyList<YamlDocument> ParseAllDocuments(ReadOnlySpan<byte> utf8Yaml, YamlDocumentOptions options) =>
        ParseAllDocumentsOwned(utf8Yaml.ToArray(), options);

    /// <summary>
    /// Parses every document in a multi-document YAML stream from a string.
    /// </summary>
    /// <param name="yaml">The YAML stream text.</param>
    /// <returns>The parsed documents, in stream order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static IReadOnlyList<YamlDocument> ParseAllDocuments(string yaml) =>
        ParseAllDocuments(yaml, default);

    /// <summary>
    /// Parses every document in a multi-document YAML stream from a string using the specified options.
    /// </summary>
    /// <param name="yaml">The YAML stream text.</param>
    /// <param name="options">The parsing options.</param>
    /// <returns>The parsed documents, in stream order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static IReadOnlyList<YamlDocument> ParseAllDocuments(string yaml, YamlDocumentOptions options)
    {
        Bodu.ThrowHelper.ThrowIfNull(yaml);

        // The encoded bytes are a fresh array the parser can own, so they are not copied a second time.
        return ParseAllDocumentsOwned(Encoding.UTF8.GetBytes(yaml), options);
    }

    /// <summary>
    /// Parses every document in a multi-document YAML stream from a UTF-8 buffer the parser may keep as its source.
    /// </summary>
    /// <param name="buffer">The UTF-8 encoded YAML stream, owned by the parse from here on.</param>
    /// <param name="options">The parsing options.</param>
    /// <returns>The parsed documents, in stream order.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <remarks>
    /// The documents share the source buffer and the text decoded from it, which are not pooled, so each document can
    /// be disposed, or left undisposed, independently of the others.
    /// </remarks>
    private static List<YamlDocument> ParseAllDocumentsOwned(byte[] buffer, YamlDocumentOptions options)
    {
        var store = new YamlReaderStore(pooled: false);
        store.SetSource(buffer, buffer.Length);
        List<YamlReaderStore> documents = YamlParser.ParseStream(store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

        var result = new List<YamlDocument>(documents.Count);
        foreach (YamlReaderStore document in documents)
            result.Add(new YamlDocument(document, ownsStore: true));

        return result;
    }
}
