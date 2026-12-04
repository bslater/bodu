// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.Reuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Document;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the reuse contract of the parse: each thread reuses one parser and the shared pools' buffers, so a parse
/// that fails leaves nothing to the next one, parses on many threads at once do not meet, and the rows and the decoded
/// text read correctly on either side of the sizes at which their buffers grow.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>
    /// Verifies that a parse that fails part-way, after it has recorded anchors, a flow collection, a mapping too large
    /// to scan, a block scalar or decoded text, leaves nothing that changes the parse that follows it on the same
    /// thread.
    /// </summary>
    /// <param name="failing">A document that fails part-way.</param>
    /// <param name="next">The document parsed after it.</param>
    /// <param name="expected">The tree <paramref name="next" /> parses to, as JSON.</param>
    [TestMethod]
    [DataRow("a: &x 1\nb: &x 2\n", "c: &x 3\nd: *x\n", "{\"c\":3,\"d\":3}", DisplayName = "an anchor the failure defined")]
    [DataRow("a:\n  - [1, 2\n", "b: [1, 2]\nc: d\n", "{\"b\":[1,2],\"c\":\"d\"}", DisplayName = "a flow collection the failure left open")]
    [DataRow("k0: 0\nk1: 1\nk2: 2\nk3: 3\nk4: 4\nk5: 5\nk6: 6\nk7: 7\nk8: 8\nk9: 9\nk10: 10\nk11: 11\nk12: 12\nk13: 13\nk0: dup\n", "k0: 0\nk1: 1\nk2: 2\nk3: 3\nk4: 4\nk5: 5\nk6: 6\nk7: 7\nk8: 8\nk9: 9\nk10: 10\nk11: 11\nk12: 12\nk13: 13\n", "{\"k0\":0,\"k1\":1,\"k2\":2,\"k3\":3,\"k4\":4,\"k5\":5,\"k6\":6,\"k7\":7,\"k8\":8,\"k9\":9,\"k10\":10,\"k11\":11,\"k12\":12,\"k13\":13}", DisplayName = "the key index of a large mapping")]
    [DataRow("a: |\n  line one\n  line two\n b: x\n", "c: |\n  only\n", "{\"c\":\"only\\n\"}", DisplayName = "the lines of a block scalar")]
    [DataRow("a: \"one\\ttwo\\q\"\n", "b: \"three\\tfour\"\n", "{\"b\":\"three\\tfour\"}", DisplayName = "decoded text the failure began")]
    public void Parse_WhenAPreviousParseFailedPartWay_ShouldParseAsIfFirst(string failing, string next, string expected)
    {
        _ = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(failing);
        });

        using var parsed = YamlDocument.Parse(next);
        Assert.AreEqual(expected, ToJson(parsed.RootElement));
    }

    /// <summary>
    /// Verifies that a tag handle declared by a document whose parse failed part-way is undefined in the document parsed
    /// after it, which therefore rejects a tag written with the handle.
    /// </summary>
    [TestMethod]
    public void Parse_WhenAPreviousParseDeclaredATagHandleAndFailed_ShouldNotResolveTheHandle()
    {
        _ = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("%TAG !e! tag:yaml.org,2002:\n---\na: !e!int 1\nb: [1\n");
        });

        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("a: !e!int 1\n");
        });

        Assert.AreEqual(YamlResourceStrings.Format_Invalid_YamlInvalidTag, ex.Message);
    }

    /// <summary>
    /// Verifies that documents parsed on many threads at once, each with its own escaped and folded text, keys and
    /// anchors, each read their own content.
    /// </summary>
    [TestMethod]
    public void Parse_WhenManyThreadsParseAtOnce_ShouldGiveEachDocumentItsOwnContent()
    {
        const int Documents = 64;
        var failures = new ConcurrentBag<string>();
        Parallel.For(0, Documents, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            for (int round = 0; round < 20; round++)
            {
                using var document = YamlDocument.Parse(BuildNumberedDocument(i, round));
                string json = ToJson(document.RootElement);
                if (json != ExpectedNumberedJson(i, round))
                    failures.Add($"document {i} round {round}: {json}");
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>
    /// Verifies that a document of more rows than its length suggests, whose rows outgrow the first row buffer, reads
    /// every row, as does a document that fills that buffer exactly, one that leaves it a row short, and a document of
    /// one long scalar, which uses a fraction of it.
    /// </summary>
    /// <param name="items">The number of one-digit items in the document's flow sequence.</param>
    /// <param name="scalarLength">The length of the scalar that follows the sequence.</param>
    [TestMethod]
    [DataRow(1, 4_000)]
    [DataRow(12, 1)]
    [DataRow(13, 1)]
    [DataRow(14, 1)]
    [DataRow(5_000, 1)]
    [DataRow(5_000, 4_000)]
    public void Parse_WhenTheRowsOutgrowTheFirstRowBuffer_ShouldReadEveryRow(int items, int scalarLength)
    {
        var yaml = new StringBuilder("seq: [");
        for (int i = 0; i < items; i++)
            yaml.Append(i == 0 ? string.Empty : ",").Append(i % 10);

        yaml.Append("]\nlong: ").Append('x', scalarLength).Append('\n');

        using var document = YamlDocument.Parse(yaml.ToString());
        YamlElement sequence = document.RootElement.GetProperty("seq");

        Assert.AreEqual(items, sequence.GetSequenceLength());
        Assert.AreEqual((long)((items - 1) % 10), sequence[items - 1].GetInt64());
        Assert.AreEqual(scalarLength, document.RootElement.GetProperty("long").GetString().Length);
    }

    /// <summary>
    /// Verifies that scalars and keys decoded into the decoded-text buffer read correctly when there are enough of them
    /// to outgrow its first buffer, interleaved with scalars read from the source as written.
    /// </summary>
    [TestMethod]
    public void Parse_WhenDecodedTextOutgrowsItsFirstBuffer_ShouldDecodeEveryScalar()
    {
        const int Entries = 300;
        var yaml = new StringBuilder();
        for (int i = 0; i < Entries; i++)
            yaml.Append("\"k\\x41").Append(i).Append("\": [\"v\\t").Append(i).Append("\", plain").Append(i).Append(", 'q''").Append(i).Append("']\n");

        using var document = YamlDocument.Parse(yaml.ToString());
        var actual = new StringBuilder();
        var expected = new StringBuilder();
        int count = 0;
        foreach (YamlProperty property in document.RootElement.EnumerateMapping())
        {
            string n = count.ToString(CultureInfo.InvariantCulture);
            expected.Append("kA").Append(n).Append("|v\t").Append(n).Append("|plain").Append(n).Append("|q'").Append(n).Append('\n');
            actual.Append(property.Name).Append('|').Append(property.Value[0].GetString()).Append('|')
                .Append(property.Value[1].GetString()).Append('|').Append(property.Value[2].GetString()).Append('\n');
            count++;
        }

        Assert.AreEqual(Entries, count);
        Assert.AreEqual(expected.ToString(), actual.ToString());
    }

    /// <summary>
    /// Builds a document whose keys, scalars and anchors carry a document number and a round, so that a document read
    /// with another's text is told apart.
    /// </summary>
    /// <param name="number">The document number.</param>
    /// <param name="round">The round.</param>
    /// <returns>The YAML text.</returns>
    private static string BuildNumberedDocument(int number, int round) =>
        string.Create(CultureInfo.InvariantCulture, $"\"key\\t{number}\": &a{number} \"value\\n{round}\"\nfolded:\n  word {number}\n  word {round}\nalias: *a{number}\nblock: |\n  {number}-{round}\n");

    /// <summary>
    /// Gives the JSON a document <see cref="BuildNumberedDocument" /> builds parses to.
    /// </summary>
    /// <param name="number">The document number.</param>
    /// <param name="round">The round.</param>
    /// <returns>The expected JSON.</returns>
    private static string ExpectedNumberedJson(int number, int round) =>
        string.Create(CultureInfo.InvariantCulture, $"{{\"key\\t{number}\":\"value\\n{round}\",\"folded\":\"word {number} word {round}\",\"alias\":\"value\\n{round}\",\"block\":\"{number}-{round}\\n\"}}");
}
