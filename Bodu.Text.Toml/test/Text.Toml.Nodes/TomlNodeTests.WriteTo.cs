// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.WriteTo.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlNode.WriteTo" />, which renders a document as it goes when it starts one, against
/// <see cref="WriteThroughPublicCalls" />, which writes the same tree through the writer's public methods and so
/// buffers it: the same bytes, byte counts and exceptions, and the same writer afterwards.
/// </summary>
public partial class TomlNodeTests
{
    /// <summary>
    /// The number of seeded random trees written in the default tier.
    /// </summary>
    private const int RandomTreeCount = 300;

    /// <summary>
    /// The number of further seeded random trees written in the Regression tier.
    /// </summary>
    private const int RegressionRandomTreeCount = 20_000;

    /// <summary>
    /// Gets documents whose layout depends on where their tables and arrays sit, each with the text it is written as.
    /// </summary>
    /// <value>The rows.</value>
    public static IEnumerable<object[]> WrittenLayoutRows
    {
        get
        {
            yield return [new ValidKat<string, string>("array of tables", "a = [{ x = 1 }, { x = 2 }]", "[[a]]\nx = 1\n\n[[a]]\nx = 2\n")];
            yield return [new ValidKat<string, string>("nested arrays of tables", "[[a]]\nx = 1\n[[a.b]]\ny = 2\n[[a.b]]\n[[a]]\n", "[[a]]\nx = 1\n\n[[a.b]]\ny = 2\n\n[[a.b]]\n\n[[a]]\n")];
            yield return [new ValidKat<string, string>("table first, then a scalar", "a = [{ x = 1 }, 2]", "a = [{ x = 1 }, 2]\n")];
            yield return [new ValidKat<string, string>("scalar first, then a table", "a = [2, { x = 1 }]", "a = [2, { x = 1 }]\n")];
            yield return [new ValidKat<string, string>("tables in an inline array", "a = [[{ x = 1 }], [{}]]", "a = [[{ x = 1 }], [{}]]\n")];
            yield return [new ValidKat<string, string>("array of tables in an inline table", "a = [1, { b = [{ c = 1 }] }]", "a = [1, { b = [{ c = 1 }] }]\n")];
            yield return [new ValidKat<string, string>("empty array", "a = []\nb = 1", "a = []\nb = 1\n")];
            yield return [new ValidKat<string, string>("scalar after a sub-table and an array of tables", "t = { x = 1 }\nl = [{ y = 2 }]\nz = 3", "z = 3\n\n[t]\nx = 1\n\n[[l]]\ny = 2\n")];
            yield return [new ValidKat<string, string>("quoted keys", "\"a b\" = [{ \"\" = 1 }]", "[[\"a b\"]]\n\"\" = 1\n")];
        }
    }

    /// <summary>
    /// Verifies that a document is written with the expected layout by <see cref="TomlNode.ToUtf8Bytes" />, by
    /// <see cref="TomlNode.WriteTo" /> and by the serializer.
    /// </summary>
    /// <param name="kat">The document and the text it is written as.</param>
    [TestMethod]
    [DynamicData(nameof(WrittenLayoutRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteTo_WhenLayoutDependsOnPosition_ShouldWriteTheExpectedText(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        TomlNode node = TomlNode.Parse(Encoding.UTF8.GetBytes(kat.Input))!;
        var output = new ArrayBufferWriter<byte>();
        node.WriteTo(new Utf8TomlWriter(output));

        Assert.AreEqual(kat.Expected, Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.AreEqual(kat.Expected, Encoding.UTF8.GetString(node.ToUtf8Bytes()));
        Assert.AreEqual(kat.Expected, TomlSerializer.Serialize(node));
    }

    /// <summary>
    /// Verifies that seeded random trees, some of which hold a <see langword="null" /> entry or text that has no UTF-8
    /// encoding, are written as the writer's public methods write them, and leave the writer as those leave it, however
    /// the write ends.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenRandomTreesAreWritten_ShouldMatchTheWritersPublicMethods() =>
        AssertRandomTreesMatch(0, RandomTreeCount);

    /// <summary>
    /// Verifies the same as <see cref="WriteTo_WhenRandomTreesAreWritten_ShouldMatchTheWritersPublicMethods" /> over
    /// many more seeded random trees.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteTo_WhenManyRandomTreesAreWritten_ShouldMatchTheWritersPublicMethods() =>
        AssertRandomTreesMatch(RandomTreeCount, RegressionRandomTreeCount);

    /// <summary>
    /// Verifies that every valid v1.0.0 document of the toml-test corpus is written as the writer's public methods
    /// write it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteTo_WhenCorpusDocumentsAreWritten_ShouldMatchTheWritersPublicMethods()
    {
        string corpus = Path.Combine(AppContext.BaseDirectory, "TomlTestCorpus");
        int documents = 0;
        foreach (string line in File.ReadLines(Path.Combine(corpus, "files-toml-1.0.0")))
        {
            if (!line.StartsWith("valid/", StringComparison.Ordinal) || !line.EndsWith(".toml", StringComparison.Ordinal))
                continue;

            AssertWritesMatch(line, TomlNode.Parse(File.ReadAllBytes(Path.Combine(corpus, line)))!);
            documents++;
        }

        Assert.IsGreaterThan(200, documents, "The corpus was not found where the test reads it.");
    }

    /// <summary>
    /// Verifies that a write that fails part-way, after an array of tables has been written, puts nothing in the
    /// destination and counts no bytes, and that the writer writes a whole document once it has been reset.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTheWriteFails_ShouldLeaveTheDestinationUntouched()
    {
        var node = new TomlObject
        {
            ["rows"] = new TomlArray(new TomlObject { ["x"] = 1 }, new TomlObject { ["x"] = 2 }),
            ["last"] = null,
        };
        var output = new ArrayBufferWriter<byte>();
        output.Write("before"u8);
        var writer = new Utf8TomlWriter(output);

        Assert.AreEqual(nameof(TomlSerializationException), WriteOutcome(ref writer, node, buffered: false).Split(':')[0]);
        Assert.AreEqual("before", Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.AreEqual(0, writer.BytesCommitted);

        node["last"] = 3;
        writer.Reset();
        node.WriteTo(writer);

        Assert.AreEqual("beforelast = 3\n\n[[rows]]\nx = 1\n\n[[rows]]\nx = 2\n", Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.AreEqual(output.WrittenCount - "before".Length, writer.BytesCommitted);
    }

    /// <summary>
    /// Verifies that writing a second document to a writer that has completed one throws
    /// <see cref="InvalidOperationException" /> and leaves the first document as it was written.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTheWriterHasCompletedADocument_ShouldThrowInvalidOperationException()
    {
        var node = new TomlObject { ["a"] = 1 };
        var output = new ArrayBufferWriter<byte>();
        node.WriteTo(new Utf8TomlWriter(output));

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var writer = new Utf8TomlWriter(output);
            writer.WriteStartTable();
            writer.WriteEndTable();
            node.WriteTo(writer);
        });
        InvalidOperationException again = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            node.WriteTo(writer);
            node.WriteTo(writer);
        });

        Assert.AreEqual(TomlResourceStrings.Op_Invalid_WriterDocumentComplete, ex.Message);
        Assert.AreEqual(TomlResourceStrings.Op_Invalid_WriterDocumentComplete, again.Message);
        Assert.AreEqual("a = 1\n", Encoding.UTF8.GetString(output.WrittenSpan));
    }

    /// <summary>
    /// Verifies that a document written to a writer over a stream awaits a flush, and is counted as pending until then.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTheDestinationIsAStream_ShouldAwaitTheFlush()
    {
        var node = new TomlObject { ["rows"] = new TomlArray(new TomlObject { ["x"] = 1 }) };
        using var stream = new MemoryStream();
        var writer = new Utf8TomlWriter(stream);

        node.WriteTo(writer);

        Assert.AreEqual(0, stream.Length);
        Assert.AreEqual(0, writer.BytesCommitted);
        Assert.AreEqual(15, writer.BytesPending);

        writer.Flush();

        Assert.AreEqual("[[rows]]\nx = 1\n", Encoding.UTF8.GetString(stream.ToArray()));
        Assert.AreEqual(15, writer.BytesCommitted);
        Assert.AreEqual(0, writer.BytesPending);
    }

    /// <summary>
    /// Verifies that a tree written, and another encoded, while a writer on the same thread has a document open leave
    /// that document as it was, and are whole themselves.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenAnotherWriterIsOpen_ShouldKeepTheDocumentsApart()
    {
        var node = new TomlObject { ["rows"] = new TomlArray(new TomlObject { ["x"] = 1 }) };
        var outer = new ArrayBufferWriter<byte>();
        var inner = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(outer);
        writer.WriteStartTable();
        writer.WriteInteger("before", 1);

        node.WriteTo(new Utf8TomlWriter(inner));
        byte[] encoded = node.ToUtf8Bytes();
        writer.WritePropertyName("node");
        node.WriteTo(writer);
        writer.WriteInteger("after", 2);
        writer.WriteEndTable();

        Assert.AreEqual("[[rows]]\nx = 1\n", Encoding.UTF8.GetString(inner.WrittenSpan));
        Assert.AreEqual("[[rows]]\nx = 1\n", Encoding.UTF8.GetString(encoded));
        Assert.AreEqual("before = 1\nafter = 2\n\n[node]\n\n[[node.rows]]\nx = 1\n", Encoding.UTF8.GetString(outer.WrittenSpan));
    }

    /// <summary>
    /// Writes a tree through the writer's public methods, as <see cref="TomlNode.WriteTo" /> is documented to, so that
    /// a new writer buffers the document.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="node">The tree to write.</param>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the tree holds a <see langword="null" /> entry.
    /// </exception>
    private static void WriteThroughPublicCalls(Utf8TomlWriter writer, TomlNode node)
    {
        switch (node)
        {
            case TomlObject table:
                writer.WriteStartTable();
                foreach (KeyValuePair<string, TomlNode?> member in table)
                {
                    if (member.Value is null)
                        throw new TomlSerializationException(TomlResourceStrings.Op_NotSupported_NullNode);

                    writer.WritePropertyName(member.Key);
                    WriteThroughPublicCalls(writer, member.Value);
                }

                writer.WriteEndTable();
                break;

            case TomlArray array:
                writer.WriteStartArray();
                foreach (TomlNode? item in array)
                {
                    if (item is null)
                        throw new TomlSerializationException(TomlResourceStrings.Op_NotSupported_NullNode);

                    WriteThroughPublicCalls(writer, item);
                }

                writer.WriteEndArray();
                break;

            default:
                node.WriteTo(writer);
                break;
        }
    }

    /// <summary>
    /// Writes a tree and describes how the write ended.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="node">The tree to write.</param>
    /// <param name="buffered">Whether to write through the writer's public methods.</param>
    /// <returns>The type and message of the exception thrown, or "written".</returns>
    private static string WriteOutcome(ref Utf8TomlWriter writer, TomlNode node, bool buffered)
    {
        try
        {
            if (buffered)
                WriteThroughPublicCalls(writer, node);
            else
                node.WriteTo(writer);

            return "written";
        }
        catch (Exception ex) when (ex is TomlSerializationException or ArgumentException or InvalidOperationException)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    /// <summary>
    /// Writes a tree to a new writer, then uses the writer as a caller might afterwards, and describes every step: the
    /// write, the same write again, closing whatever is open, and the write once more after a reset.
    /// </summary>
    /// <param name="node">The tree to write.</param>
    /// <param name="buffered">Whether to write through the writer's public methods.</param>
    /// <returns>The outcome of each step, with the bytes written and counted after it.</returns>
    private static string DescribeWrites(TomlNode node, bool buffered)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(output);
        var description = new StringBuilder();

        Describe(WriteOutcome(ref writer, node, buffered), ref writer);
        Describe(WriteOutcome(ref writer, node, buffered), ref writer);
        while (writer.Depth > 0)
        {
            try
            {
                writer.WriteEndTable();
                Describe("closed a table", ref writer);
            }
            catch (InvalidOperationException ex)
            {
                Describe(ex.Message, ref writer);
                try
                {
                    writer.WriteEndArray();
                }
                catch (InvalidOperationException)
                {
                    // A key is pending, which only its value clears.
                    writer.WriteInteger(0);
                }
            }
        }

        writer.Reset();
        Describe(WriteOutcome(ref writer, node, buffered), ref writer);
        return description.ToString();

        void Describe(string step, ref Utf8TomlWriter writer) =>
            description.AppendLine(step).AppendLine($"{writer.Depth} open, {writer.BytesCommitted} committed, {writer.BytesPending} pending").AppendLine(Encoding.UTF8.GetString(output.WrittenSpan));
    }

    /// <summary>
    /// Asserts that a tree is written as the writer's public methods write it, by every way of writing it, and leaves
    /// the writer as those leave it.
    /// </summary>
    /// <param name="name">The name of the tree, for a failure message.</param>
    /// <param name="node">The tree to write.</param>
    private static void AssertWritesMatch(string name, TomlNode node)
    {
        Assert.AreEqual(DescribeWrites(node, buffered: true), DescribeWrites(node, buffered: false), name);

        var output = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(output);
        string expected = WriteOutcome(ref writer, node, buffered: true);
        if (expected == "written")
        {
            string text = Encoding.UTF8.GetString(output.WrittenSpan);
            Assert.AreEqual(text, Encoding.UTF8.GetString(node.ToUtf8Bytes()), name);
            Assert.AreEqual(text, TomlSerializer.Serialize(node), name);
        }
    }

    /// <summary>
    /// Asserts that seeded random trees are written as the writer's public methods write them.
    /// </summary>
    /// <param name="start">The seed of the first tree.</param>
    /// <param name="count">The number of trees.</param>
    private static void AssertRandomTreesMatch(int start, int count)
    {
        for (int seed = start; seed < start + count; seed++)
        {
            var random = new Random(seed);
            AssertWritesMatch($"seed {seed}", BuildRandomTable(random, depth: 0, faulty: seed % 4 == 0));
        }
    }

    /// <summary>
    /// Builds a random table.
    /// </summary>
    /// <param name="random">The source of random numbers.</param>
    /// <param name="depth">The number of containers around the table.</param>
    /// <param name="faulty">Whether the tree may hold an entry that cannot be written.</param>
    /// <returns>The table.</returns>
    private static TomlObject BuildRandomTable(Random random, int depth, bool faulty)
    {
        var table = new TomlObject();
        int count = random.Next(depth == 0 ? 24 : 5);
        for (int i = 0; i < count; i++)
        {
            string key = random.Next(6) switch
            {
                0 => $"key {i}",
                1 => $"\u00e9{i}",
                2 when faulty && random.Next(20) == 0 => $"\uD800{i}",
                _ => $"k{i}",
            };
            table[key] = BuildRandomNode(random, depth + 1, faulty);
        }

        return table;
    }

    /// <summary>
    /// Builds a random node: a scalar, a table, or an array of scalars, of tables, or of both.
    /// </summary>
    /// <param name="random">The source of random numbers.</param>
    /// <param name="depth">The number of containers around the node.</param>
    /// <param name="faulty">Whether the tree may hold an entry that cannot be written.</param>
    /// <returns>The node, or <see langword="null" />, which cannot be written.</returns>
    private static TomlNode? BuildRandomNode(Random random, int depth, bool faulty)
    {
        if (faulty && random.Next(30) == 0)
            return random.Next(2) == 0 ? null : TomlValue.Create("\uDC00");

        int kind = random.Next(depth > 5 ? 3 : 7);
        switch (kind)
        {
            case 0:
                return TomlValue.Create(random.Next(-1000, 1000) / 8.0);

            case 1:
                return TomlValue.Create("line\n\"" + random.Next(100));

            case 2:
                return TomlValue.Create((long)random.Next());

            case 3:
                return BuildRandomTable(random, depth, faulty);

            default:
                var array = new TomlArray();
                int count = random.Next(5);
                for (int i = 0; i < count; i++)
                {
                    // Kind 4 holds tables, or an entry that cannot be written; 5 and 6 hold anything.
                    bool table = kind == 4 && !(faulty && random.Next(10) == 0);
                    array.Add(table ? BuildRandomTable(random, depth + 1, faulty) : BuildRandomNode(random, depth + 1, faulty));
                }

                return array;
        }
    }
}
