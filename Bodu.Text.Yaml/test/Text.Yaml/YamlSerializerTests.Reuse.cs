// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.Reuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the reuse contract of deserialization: each thread reuses one parse store, rented for a deserialization
/// and returned when it ends, so a deserialization that fails leaves nothing to the next one, a deserialization nested
/// in a converter gets a store of its own, many threads deserialize at once without meeting, and a document or element
/// a result holds keeps its store.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>
    /// Verifies that deserializations that follow one another on a thread, of documents of different sizes and decoded
    /// text, each read their own document.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCalledRepeatedly_ShouldReadEachDocument()
    {
        string[] documents =
        [
            "Name: \"Ada\\tL\"\nAge: 36\nActive: true\n",
            "Name: plain\nAge: 1\n",
            "Name: 'it''s'\nAge: 99\nActive: false\n",
        ];

        var read = new StringBuilder();
        for (int round = 0; round < 3; round++)
        {
            foreach (string document in documents)
            {
                Person person = YamlSerializer.Deserialize<Person>(document)!;
                read.Append(person.Name).Append('|').Append(person.Age).Append('|').Append(person.Active).Append('\n');
            }
        }

        string once = "Ada\tL|36|True\nplain|1|False\nit's|99|False\n";
        Assert.AreEqual(once + once + once, read.ToString());
    }

    /// <summary>
    /// Verifies that a deserialization whose parse fails part-way, after it has rented its store and begun decoding,
    /// leaves the store fit for the next deserialization on the thread.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAPreviousParseFailedPartWay_ShouldReadTheNextDocument()
    {
        _ = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            _ = YamlSerializer.Deserialize<Person>("Name: \"Ad\\ta\nAge: [1, 2\n");
        });

        Person person = YamlSerializer.Deserialize<Person>("Name: \"Gr\\tace\"\nAge: 85\n")!;

        Assert.AreEqual("Gr\tace", person.Name);
        Assert.AreEqual(85, person.Age);
    }

    /// <summary>
    /// Verifies that a deserialization whose binding fails part-way leaves the store fit for the next deserialization on
    /// the thread.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAPreviousBindingFailedPartWay_ShouldReadTheNextDocument()
    {
        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<Person>("Name: \"x\\ty\"\nAge: [not, a, number]\n");
        });

        Person person = YamlSerializer.Deserialize<Person>("Name: \"Al\\tan\"\nAge: 41\n")!;

        Assert.AreEqual("Al\tan", person.Name);
        Assert.AreEqual(41, person.Age);
    }

    /// <summary>
    /// Verifies that documents and elements a result holds, which view the deserialization's store, read their own
    /// content after later deserializations on the thread, which would reuse a store returned to them.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTheResultHoldsDocumentsAndElements_ShouldKeepThemReadable()
    {
        YamlDocument document = YamlSerializer.Deserialize<YamlDocument>("a: \"first\\tdoc\"\nb: [1, 2]\n")!;
        ElementHost host = YamlSerializer.Deserialize<ElementHost>("Name: host\nPayload:\n  k: \"elem\\tent\"\n")!;
        List<YamlElement> items = YamlSerializer.Deserialize<List<YamlElement>>("- \"one\\t1\"\n- {two: 2}\n")!;

        // Later deserializations of larger documents rent stores, and would overwrite one returned too early.
        for (int i = 0; i < 4; i++)
        {
            var filler = new StringBuilder();
            for (int j = 0; j < 200; j++)
                filler.Append('k').Append(j).Append(": \"filler\\t").Append(i).Append("\"\n");

            _ = YamlSerializer.Deserialize<Dictionary<string, string>>(filler.ToString());
        }

        Assert.AreEqual("first\tdoc", document.RootElement.GetProperty("a").GetString());
        Assert.AreEqual(2L, document.RootElement.GetProperty("b")[1].GetInt64());
        Assert.AreEqual("elem\tent", host.Payload.GetProperty("k").GetString());
        Assert.AreEqual("one\t1", items[0].GetString());
        Assert.AreEqual(2L, items[1].GetProperty("two").GetInt64());
    }

    /// <summary>
    /// Verifies that a deserialization nested in a converter of another, on the same thread, reads its own document
    /// while the outer one holds its store, and that the outer one reads on afterwards.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNestedInAConverter_ShouldReadBothDocuments()
    {
        var options = new YamlSerializerOptions();
        options.Converters.Add(new NestedYamlConverter());

        NestedHost host = YamlSerializer.Deserialize<NestedHost>("Before: \"b\\tefore\"\nInner: \"x: 1\\ny: \\\"two\\\\t2\\\"\\n\"\nAfter: \"a\\tfter\"\n", options)!;

        Assert.AreEqual("b\tefore", host.Before);
        Assert.AreEqual(1, host.Inner!.Values["x"]);
        Assert.AreEqual("two\t2", host.Inner.Text);
        Assert.AreEqual("a\tfter", host.After);
    }

    /// <summary>
    /// Verifies that deserializations on many threads at once each read their own document.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenManyThreadsDeserializeAtOnce_ShouldReadEachThreadsDocument()
    {
        var failures = new ConcurrentBag<string>();
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            for (int round = 0; round < 20; round++)
            {
                string name = string.Create(CultureInfo.InvariantCulture, $"p{i}\t{round}");
                string yaml = string.Create(CultureInfo.InvariantCulture, $"Name: \"p{i}\\t{round}\"\nAge: {i * 100 + round}\nActive: {(round % 2 == 0 ? "true" : "false")}\n");
                Person person = YamlSerializer.Deserialize<Person>(Encoding.UTF8.GetBytes(yaml))!;
                if (person.Name != name || person.Age != (i * 100) + round || person.Active != (round % 2 == 0))
                    failures.Add($"{i}/{round}: {person.Name}|{person.Age}|{person.Active}");
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>
    /// Verifies that a stream's contents deserialize as the same bytes do, the parse reading the stream's buffer.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenReadingAStreamAfterOtherDeserializations_ShouldReadItsContents()
    {
        _ = YamlSerializer.Deserialize<Person>("Name: \"warm\\tup\"\nAge: 1\n");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Name: \"st\\tream\"\nAge: 7\n"));

        Person person = YamlSerializer.Deserialize<Person>(stream)!;

        Assert.AreEqual("st\tream", person.Name);
        Assert.AreEqual(7, person.Age);
    }

    /// <summary>
    /// Verifies that the anchors and tags a deserialization's nodes carried are not carried into the next
    /// deserialization on the thread, whose nodes carry other anchors, or none, at the same places.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAPreviousDocumentCarriedTags_ShouldGiveTheNextDocumentsNodesOnlyTheirOwn()
    {
        List<string>? tagged = YamlSerializer.Deserialize<List<string>>("- !!str 1\n- &x !!str 2\n- *x\n");
        List<long>? anchored = YamlSerializer.Deserialize<List<long>>("- &y 3\n- &x 4\n- *x\n- *y\n");
        List<long>? plain = YamlSerializer.Deserialize<List<long>>("- 5\n- 6\n");

        CollectionAssert.AreEqual(new[] { "1", "2", "2" }, tagged);
        CollectionAssert.AreEqual(new long[] { 3, 4, 4, 3 }, anchored);
        CollectionAssert.AreEqual(new long[] { 5, 6 }, plain);
    }

    /// <summary>A POCO whose middle member is read by <see cref="NestedYamlConverter" />, which deserializes a second document.</summary>
    private sealed class NestedHost
    {
        public string? Before { get; set; }

        public NestedValue? Inner { get; set; }

        public string? After { get; set; }
    }

    /// <summary>The value <see cref="NestedYamlConverter" /> reads from a document held in a string scalar.</summary>
    private sealed class NestedValue
    {
        public Dictionary<string, int> Values { get; } = [];

        public string? Text { get; set; }
    }

    /// <summary>
    /// Reads a <see cref="NestedValue" /> by deserializing the YAML document the current string scalar holds, on the
    /// thread of the deserialization that calls it.
    /// </summary>
    private sealed class NestedYamlConverter
        : YamlConverter<NestedValue>
    {
        /// <inheritdoc />
        public override NestedValue Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
        {
            Dictionary<string, object?> inner = YamlSerializer.Deserialize<Dictionary<string, object?>>(reader.GetString())!;
            var value = new NestedValue { Text = (string?)inner["y"] };
            value.Values["x"] = Convert.ToInt32(inner["x"], CultureInfo.InvariantCulture);
            return value;
        }

        /// <inheritdoc />
        public override void Write(Bodu.Text.Yaml.Writer.Utf8YamlWriter writer, NestedValue value, YamlSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
