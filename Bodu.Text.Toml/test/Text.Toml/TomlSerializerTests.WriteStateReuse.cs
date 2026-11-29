// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.WriteStateReuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that the write state the serializer reuses on each thread, the writer's rendered document and the write
/// stack, carries nothing from one write to the next: repeated writes, a write nested in another, a write after one
/// that failed midway, and writes on many threads at once each produce the document the converters write through a
/// writer that buffers it, and a failed write neither touches the destination nor keeps its graph alive.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// The number of seeded random graphs the build verification run compares.
    /// </summary>
    private const int RandomGraphCount = 150;

    /// <summary>
    /// The number of seeded random graphs the regression run compares.
    /// </summary>
    private const int RegressionRandomGraphCount = 4000;

    /// <summary>
    /// The option sets the random graphs are written under.
    /// </summary>
    private static readonly TomlSerializerOptions[] s_reuseOptions =
    [
        new(),
        new() { PropertyNamingPolicy = NamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = IgnoreCondition.WhenWritingDefault },
        new() { PropertyNamingPolicy = NamingPolicy.KebabCaseUpper, IncludeFields = true },
    ];

    /// <summary>
    /// Gets the ways a write can fail midway: a recorded cycle, a graph deeper than the limit, an exception from a
    /// getter, and an exception from the writer.
    /// </summary>
    /// <value>One row per kind of failure.</value>
    public static IEnumerable<object[]> FailureKinds => [["cycle"], ["depth"], ["getter"], ["writer"]];

    /// <summary>
    /// Verifies that writing the same graph repeatedly, interleaved with writes of another graph, writes the same
    /// document every time.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCalledRepeatedly_ShouldWriteTheSameDocument()
    {
        ReuseNode graph = BuildReuseGraph(new Random(1), 0);
        ReuseNode other = BuildReuseGraph(new Random(2), 0);
        string first = TomlSerializer.Serialize(graph);

        for (int i = 0; i < 5; i++)
        {
            _ = TomlSerializer.Serialize(other);
            Assert.AreEqual(first, TomlSerializer.Serialize(graph), $"Write {i} differs from the first.");
        }
    }

    /// <summary>
    /// Verifies that a converter that serializes another value while the write is in progress gets that value's
    /// document, and the outer write's document is the one a buffering writer gives.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAConverterSerializesDuringTheWrite_ShouldWriteBothDocuments()
    {
        var model = new NestingModel
        {
            Before = "before",
            Nested = BuildReuseGraph(new Random(3), 1),
            Section = new ReuseNode { S = "section", N = 7 },
            After = "after",
        };
        string inner = TomlSerializer.Serialize(model.Nested);

        string written = TomlSerializer.Serialize(model);

        Assert.AreEqual(WriteThroughBufferedWriter(model, new TomlSerializerOptions()), written);
        NestingModel read = TomlSerializer.Deserialize<NestingModel>(written);
        Assert.AreEqual(inner, read.Nested?.S);
    }

    /// <summary>
    /// Verifies that after a write fails midway, in any of the ways it can, the next write on the thread writes the
    /// document a buffering writer gives.
    /// </summary>
    /// <param name="failure">The kind of failure.</param>
    [TestMethod]
    [DynamicData(nameof(FailureKinds))]
    public void Serialize_WhenAWriteFailsMidway_ShouldNotAffectTheNextWrite(string failure)
    {
        ReuseNode graph = BuildReuseGraph(new Random(4), 0);
        string expected = WriteThroughBufferedWriter(graph, new TomlSerializerOptions());

        _ = FailWrite(failure, new ArrayBufferWriter<byte>());

        Assert.AreEqual(expected, TomlSerializer.Serialize(graph));
    }

    /// <summary>
    /// Verifies that a write that fails midway, in any of the ways it can, leaves the bytes already in the destination
    /// as they were and adds none.
    /// </summary>
    /// <param name="failure">The kind of failure.</param>
    [TestMethod]
    [DynamicData(nameof(FailureKinds))]
    public void Serialize_WhenAWriteFails_ShouldLeaveTheDestinationUntouched(string failure)
    {
        var destination = new ArrayBufferWriter<byte>();
        destination.Write("kept\n"u8);

        _ = FailWrite(failure, destination);

        Assert.AreEqual("kept\n", Encoding.UTF8.GetString(destination.WrittenSpan));
    }

    /// <summary>
    /// Verifies that the graph of a write that failed midway, and its destination, are collectible once the write has
    /// ended, so the reused write state keeps none of it alive.
    /// </summary>
    /// <param name="failure">The kind of failure.</param>
    [TestMethod]
    [DynamicData(nameof(FailureKinds))]
    public void Serialize_WhenAWriteFails_ShouldNotKeepTheGraphAlive(string failure)
    {
        WeakReference[] tracked = FailWriteAndTrack(failure);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        for (int i = 0; i < tracked.Length; i++)
            Assert.IsFalse(tracked[i].IsAlive, $"Object {i} of the failed write is still reachable.");
    }

    /// <summary>
    /// Verifies that writes of different graphs on many threads at once each write the document one thread alone
    /// writes.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenManyThreadsSerialize_ShouldWriteEachDocumentAsOneThreadDoes()
    {
        const int Graphs = 200;
        ReuseNode[] graphs = new ReuseNode[Graphs];
        string[] expected = new string[Graphs];
        for (int i = 0; i < Graphs; i++)
        {
            graphs[i] = BuildReuseGraph(new Random(1000 + i), 0);
            expected[i] = TomlSerializer.Serialize(graphs[i]);
        }

        var written = new ConcurrentDictionary<int, string>();
        Parallel.For(0, Graphs * 4, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            // Every other write fails first, so the threads also reuse state a failure left behind.
            if (i % 2 == 0)
                _ = FailWrite("cycle", new ArrayBufferWriter<byte>());

            written[i] = TomlSerializer.Serialize(graphs[i % Graphs]);
        });

        for (int i = 0; i < Graphs * 4; i++)
            Assert.AreEqual(expected[i % Graphs], written[i], $"Write {i} differs when written on many threads.");
    }

    /// <summary>
    /// Verifies that seeded random graphs, holding sections written before scalar members, arrays of tables, inline
    /// arrays, dictionaries, runtime-typed values and arrays whose first element is a table, are written as the same
    /// converters write them through a writer that buffers its document, under several option sets.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenGraphsAreRandom_ShouldWriteWhatTheBufferedWriterWrites() =>
        AssertRandomGraphsMatch(0, RandomGraphCount);

    /// <summary>
    /// Verifies, over many more seeded random graphs, that each is written as the same converters write it through a
    /// writer that buffers its document.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Serialize_WhenManyGraphsAreRandom_ShouldWriteWhatTheBufferedWriterWrites() =>
        AssertRandomGraphsMatch(RandomGraphCount, RegressionRandomGraphCount);

    /// <summary>
    /// Verifies that a chain of objects closed into a cycle at every depth, either side of the number of references in
    /// progress the write stack compares one by one, fails with the cycle reported at the path where it closes.
    /// </summary>
    /// <param name="length">The number of objects in the chain.</param>
    [TestMethod]
    [DataRow(2)]
    [DataRow(TomlWriteStack.ReferenceScanLimit - 1)]
    [DataRow(TomlWriteStack.ReferenceScanLimit)]
    [DataRow(TomlWriteStack.ReferenceScanLimit + 1)]
    [DataRow(TomlWriteStack.ReferenceScanLimit + 2)]
    [DataRow(40)]
    public void Serialize_WhenAChainClosesIntoACycle_ShouldReportItWhereItCloses(int length)
    {
        for (int target = 0; target < length; target++)
        {
            ReuseNode[] chain = [.. Enumerable.Range(0, length).Select(i => new ReuseNode { N = i })];
            for (int i = 0; i + 1 < length; i++)
                chain[i].First = chain[i + 1];

            chain[^1].First = chain[target];

            TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
            {
                _ = TomlSerializer.Serialize(chain[0]);
            });

            Assert.AreEqual(string.Join('.', Enumerable.Repeat(nameof(ReuseNode.First), length)), ex.Path, $"Chain of {length} closed at {target}.");
        }
    }

    /// <summary>
    /// Asserts that a run of seeded random graphs is written by the serializer as the converters write it through a
    /// buffering writer, under every option set.
    /// </summary>
    /// <param name="firstSeed">The first seed.</param>
    /// <param name="count">The number of graphs.</param>
    private static void AssertRandomGraphsMatch(int firstSeed, int count)
    {
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            ReuseNode graph = BuildReuseGraph(new Random(seed), 0);
            foreach (TomlSerializerOptions options in s_reuseOptions)
                Assert.AreEqual(WriteThroughBufferedWriter(graph, options), TomlSerializer.Serialize(graph, options), $"Seed {seed}.");
        }
    }

    /// <summary>
    /// Writes a value through the converter the serializer resolves for it, driving a writer that buffers its document,
    /// as the serializer drove its writer before it rendered documents as they were written.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">The value, whose graph has no cycle and nests within the default depth.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The document text.</returns>
    private static string WriteThroughBufferedWriter<T>(T value, TomlSerializerOptions options)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(buffer, new TomlWriterOptions { MaxDepth = options.MaxDepth });
        options.GetConverter(typeof(T)).WriteAsObject(writer, value, options);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Writes a graph that fails midway, in the specified way, to a destination.
    /// </summary>
    /// <param name="failure">The kind of failure.</param>
    /// <param name="destination">The destination.</param>
    /// <returns>The exception the write threw.</returns>
    private static Exception FailWrite(string failure, IBufferWriter<byte> destination)
    {
        ReuseNode graph = BuildFailingGraph(failure);
        return failure switch
        {
            "getter" => Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                TomlSerializer.Serialize(destination, graph);
            }),
            "writer" => Assert.ThrowsExactly<ArgumentException>(() =>
            {
                TomlSerializer.Serialize(destination, graph);
            }),
            _ => Assert.ThrowsExactly<TomlSerializationException>(() =>
            {
                TomlSerializer.Serialize(destination, graph);
            }),
        };
    }

    /// <summary>
    /// Writes a graph that fails midway, in the specified way, and returns weak references to its objects and the
    /// destination.
    /// </summary>
    /// <param name="failure">The kind of failure.</param>
    /// <returns>The weak references.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] FailWriteAndTrack(string failure)
    {
        ReuseNode graph = BuildFailingGraph(failure);
        var destination = new ArrayBufferWriter<byte>();
        try
        {
            TomlSerializer.Serialize(destination, graph);
        }
        catch (Exception exception) when (exception is TomlSerializationException or InvalidOperationException or ArgumentException)
        {
        }

        return [new WeakReference(graph), new WeakReference(graph.First), new WeakReference(graph.S), new WeakReference(destination)];
    }

    /// <summary>
    /// Builds a graph whose write fails midway, after sections, late lines and an array of tables have been written.
    /// </summary>
    /// <param name="failure">
    /// <c>cycle</c>, <c>depth</c>, <c>getter</c> (a member whose getter throws) or <c>writer</c> (a string the writer
    /// rejects).
    /// </param>
    /// <returns>The graph.</returns>
    private static ReuseNode BuildFailingGraph(string failure)
    {
        var graph = new ReuseNode
        {
            First = new ReuseNode { S = new string('f', 9), Items = [new ReuseNode { N = 1 }, new ReuseNode { N = 2 }] },
            S = new string('g', 9),
            Items = [new ReuseNode { S = "item" }],
            Map = new Dictionary<string, ReuseNode> { ["m"] = new ReuseNode { N = 3 } },
        };

        ReuseNode last = graph.Map["m"];
        switch (failure)
        {
            case "cycle":
                last.First = graph;
                break;
            case "depth":
                for (int i = 0; i < TomlSerializerOptions.DefaultMaxDepth + 2; i++)
                {
                    last.First = new ReuseNode { N = i };
                    last = last.First;
                }

                break;
            case "getter":
                last.Mixed = [1L, new ExplodingValue()];
                break;
            default:
                last.Late = "bad\ud800";
                break;
        }

        return graph;
    }

    /// <summary>
    /// Builds a seeded random graph.
    /// </summary>
    /// <param name="random">The source of randomness.</param>
    /// <param name="depth">The depth of the node built.</param>
    /// <returns>The node.</returns>
    private static ReuseNode BuildReuseGraph(Random random, int depth)
    {
        bool deeper = depth < 3;
        var node = new ReuseNode
        {
            S = random.Next(4) == 0 ? null : "s" + random.Next(100).ToString(CultureInfo.InvariantCulture),
            N = random.Next(3) == 0 ? 0 : random.NextInt64(long.MinValue, long.MaxValue),
        };

        if (deeper && random.Next(3) == 0)
            node.First = BuildReuseGraph(random, depth + 1);

        if (deeper && random.Next(3) == 0)
            node.Items = [.. Enumerable.Range(0, random.Next(0, 4)).Select(_ => BuildReuseGraph(random, depth + 1))];

        if (random.Next(2) == 0)
            node.Values = [.. Enumerable.Range(0, random.Next(0, 4)).Select(_ => random.NextInt64(-100, 100))];

        if (deeper && random.Next(4) == 0)
            node.Map = Enumerable.Range(0, random.Next(0, 4)).ToDictionary(i => "m" + i.ToString(CultureInfo.InvariantCulture), _ => BuildReuseGraph(random, depth + 1));

        if (random.Next(4) == 0)
            node.Counts = Enumerable.Range(0, random.Next(0, 20)).ToDictionary(i => i % 5 == 0 ? "key " + i.ToString(CultureInfo.InvariantCulture) : "k" + i.ToString(CultureInfo.InvariantCulture), i => (long)i);

        if (random.Next(4) == 0)
            node.Any = random.Next(3) switch
            {
                0 => (object)random.NextInt64(),
                1 => new ReuseNode { S = "any" },
                _ => new List<object> { new ReuseNode { N = 5 }, "mixed" },
            };

        if (deeper && random.Next(4) == 0)
            node.Mixed = random.Next(2) == 0 ? [BuildReuseGraph(random, depth + 1), BuildReuseGraph(random, depth + 1)] : ["text", BuildReuseGraph(random, depth + 1)];

        if (random.Next(2) == 0)
            node.Late = random.Next(3) == 0 ? "late\t\"quoted\"" : "late";

        if (random.Next(4) == 0)
            node.Grid = [.. Enumerable.Range(0, random.Next(0, 3)).Select(_ => Enumerable.Range(0, random.Next(0, 3)).Select(i => (long)i).ToList())];

        if (random.Next(5) == 0)
            node.Quoted = "é";

        node.Field = random.Next(3);
        return node;
    }

    /// <summary>
    /// A node of the random graphs: a sub-table declared before the scalar members, and every kind of member TOML lays
    /// out differently.
    /// </summary>
    private sealed class ReuseNode
    {
        /// <summary>
        /// A field, written only when the options include fields.
        /// </summary>
        public int Field;

        /// <summary>
        /// Gets or sets a sub-table, declared first so the scalar members after it are written after a section.
        /// </summary>
        /// <value>The sub-table, or <see langword="null" />.</value>
        public ReuseNode? First { get; set; }

        /// <summary>
        /// Gets or sets a string.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? S { get; set; }

        /// <summary>
        /// Gets or sets an integer.
        /// </summary>
        /// <value>The integer.</value>
        public long N { get; set; }

        /// <summary>
        /// Gets or sets an array of tables.
        /// </summary>
        /// <value>The nodes, or <see langword="null" />.</value>
        public List<ReuseNode>? Items { get; set; }

        /// <summary>
        /// Gets or sets an inline array of integers.
        /// </summary>
        /// <value>The integers, or <see langword="null" />.</value>
        public List<long>? Values { get; set; }

        /// <summary>
        /// Gets or sets a dictionary of sub-tables.
        /// </summary>
        /// <value>The nodes by key, or <see langword="null" />.</value>
        public Dictionary<string, ReuseNode>? Map { get; set; }

        /// <summary>
        /// Gets or sets a dictionary of integers, with bare and quoted keys, sometimes more than 16 of them.
        /// </summary>
        /// <value>The integers by key, or <see langword="null" />.</value>
        public Dictionary<string, long>? Counts { get; set; }

        /// <summary>
        /// Gets or sets a value written as its runtime type.
        /// </summary>
        /// <value>The value, or <see langword="null" />.</value>
        public object? Any { get; set; }

        /// <summary>
        /// Gets or sets an array of runtime-typed values, whose first element may be a table.
        /// </summary>
        /// <value>The values, or <see langword="null" />.</value>
        public List<object>? Mixed { get; set; }

        /// <summary>
        /// Gets or sets a string declared after the sub-tables.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? Late { get; set; }

        /// <summary>
        /// Gets or sets an inline array of inline arrays.
        /// </summary>
        /// <value>The rows, or <see langword="null" />.</value>
        public List<List<long>>? Grid { get; set; }

        /// <summary>
        /// Gets or sets a string written under a quoted key.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        [PropertyName("quoted key")]
        public string? Quoted { get; set; }
    }

    /// <summary>
    /// A model whose member is written, by its converter, as the document another serializer call writes for it.
    /// </summary>
    private sealed class NestingModel
    {
        /// <summary>
        /// Gets or sets a string written before the nested document.
        /// </summary>
        /// <value>The string.</value>
        public string? Before { get; set; }

        /// <summary>
        /// Gets or sets the node whose document the converter writes as a string.
        /// </summary>
        /// <value>The node.</value>
        [Converter(typeof(NestedDocumentConverter))]
        public ReuseNode? Nested { get; set; }

        /// <summary>
        /// Gets or sets a sub-table written after the nested document.
        /// </summary>
        /// <value>The sub-table.</value>
        public ReuseNode? Section { get; set; }

        /// <summary>
        /// Gets or sets a string written after the sub-table.
        /// </summary>
        /// <value>The string.</value>
        public string? After { get; set; }
    }

    /// <summary>
    /// Writes a node as the document the serializer writes for it, by serializing it while the outer write is in
    /// progress, and reads the text back as the node's string.
    /// </summary>
    private sealed class NestedDocumentConverter
        : TomlConverter<ReuseNode>
    {
        /// <inheritdoc />
        public override ReuseNode Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            new() { S = reader.GetString() };

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, ReuseNode value, TomlSerializerOptions options) =>
            writer.WriteString(TomlSerializer.Serialize(value, options));
    }

    /// <summary>
    /// A value whose member's getter throws, failing the write midway.
    /// </summary>
    private sealed class ExplodingValue
    {
        /// <summary>
        /// Gets nothing: the getter always throws.
        /// </summary>
        /// <value>Never returned.</value>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        public string Value => throw new InvalidOperationException("The getter failed.");
    }
}
