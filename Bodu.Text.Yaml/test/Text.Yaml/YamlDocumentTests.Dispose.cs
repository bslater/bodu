// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.Dispose.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Document;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="YamlDocument.Dispose" />: a parsed document returns its rented buffers once, its elements fail
/// afterwards, and the documents that reuse its buffers read their own text.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>
    /// Verifies that disposing a document twice leaves it disposed, its elements throwing
    /// <see cref="ObjectDisposedException" />, while documents parsed afterwards, which reuse the buffers it returned,
    /// read their own scalars and keys.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenCalledTwice_ShouldLeaveLaterDocumentsIntact()
    {
        var first = YamlDocument.Parse("name: first\n\"k\\x65y\": [\"a\\tb\", 'c''d']\n");
        YamlElement root = first.RootElement;
        first.Dispose();
        first.Dispose();

        using var second = YamlDocument.Parse("name: second\n\"k\\x65y\": [\"x\\ty\", 'z''w']\n");
        using var third = YamlDocument.Parse("name: third\n");

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = root.ValueKind;
        });
        Assert.AreEqual("second", second.RootElement.GetProperty("name").GetString());
        Assert.AreEqual("x\ty", second.RootElement.GetProperty("key")[0].GetString());
        Assert.AreEqual("z'w", second.RootElement.GetProperty("key")[1].GetString());
        Assert.AreEqual("third", third.RootElement.GetProperty("name").GetString());
    }

    /// <summary>
    /// Verifies that every read of an element of a disposed document throws <see cref="ObjectDisposedException" />,
    /// whatever the element and the read.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenElementsAreReadAfterwards_ShouldThrowObjectDisposedException()
    {
        var document = YamlDocument.Parse("map: {a: 1}\nseq: [x, y]\nstr: \"t\\tu\"\n");
        YamlElement map = document.RootElement.GetProperty("map");
        YamlElement seq = document.RootElement.GetProperty("seq");
        YamlElement str = document.RootElement.GetProperty("str");
        document.Dispose();

        var reads = new Action[]
        {
            () => _ = map.ValueKind,
            () => _ = map.TryGetProperty("a", out _),
            () => _ = map.GetProperty("a"),
            () => _ = map.EnumerateMapping(),
            () => _ = seq.GetSequenceLength(),
            () => _ = seq[0],
            () => _ = seq.EnumerateSequence(),
            () => _ = str.GetString(),
            () => _ = str.ScalarStyle,
            () => _ = str.ToString(),
            () => _ = document.RootElement.ValueKind,
        };

        foreach (Action read in reads)
        {
            _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
            {
                read();
            });
        }
    }

    /// <summary>
    /// Verifies that a property taken from a mapping before its document is disposed keeps its name afterwards, since
    /// the name is decoded when the property is read.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenPropertiesWereReadBeforehand_ShouldKeepTheirNames()
    {
        var document = YamlDocument.Parse("plain: 1\n\"esc\\u00e9\": 2\n? folded\n  key\n: 3\n");
        List<YamlProperty> properties = [.. document.RootElement.EnumerateMapping()];
        document.Dispose();

        CollectionAssert.AreEqual(new[] { "plain", "escé", "folded key" }, properties.Select(p => p.Name).ToArray());
    }

    /// <summary>
    /// Verifies that disposing one document of a stream leaves the others, which share its source and decoded text,
    /// readable.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenOneDocumentOfAStreamIsDisposed_ShouldLeaveTheOthersReadable()
    {
        IReadOnlyList<YamlDocument> documents = YamlDocument.ParseAllDocuments("a: \"one\\tx\"\n---\nb: \"two\\ty\"\n---\nc: 'th''ree'\n");
        documents[1].Dispose();

        Assert.AreEqual("one\tx", documents[0].RootElement.GetProperty("a").GetString());
        Assert.AreEqual("th'ree", documents[2].RootElement.GetProperty("c").GetString());
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = documents[1].RootElement.ValueKind;
        });
    }
}
