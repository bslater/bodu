// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.WriterReuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that the writer state a serializer call takes from its thread's cache, and returns when the call ends,
/// carries nothing from one call into another: across calls, in a call nested in another, after a call that failed
/// part-way, and on many threads at once.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>
    /// The text <see cref="CreateReuseModel(int)" /> with seed one is written as.
    /// </summary>
    private const string ReuseModelOneText =
        "Name: model 1\n" +
        "Note: \"a: b\"\n" +
        "Count: 1\n" +
        "Ratio: 1.5\n" +
        "Labels:\n" +
        "  - b\n" +
        "  - a\n" +
        "  - \"1\"\n" +
        "Map:\n" +
        "  z: 1\n" +
        "  a: 2\n" +
        "  m: 3\n" +
        "Extra:\n" +
        "  Inner: null\n" +
        "Children:\n" +
        "  -\n" +
        "    Name: child 0\n" +
        "    Note: null\n" +
        "    Count: 1\n" +
        "    Ratio: 0.0\n" +
        "    Labels:\n" +
        "      - c\n" +
        "    Map: null\n" +
        "    Extra: null\n" +
        "    Children: null\n" +
        "  -\n" +
        "    Name: child 1\n" +
        "    Note: null\n" +
        "    Count: 2\n" +
        "    Ratio: 0.0\n" +
        "    Labels:\n" +
        "      - c\n" +
        "    Map: null\n" +
        "    Extra: null\n" +
        "    Children: null\n" +
        "  -\n" +
        "    Name: child 2\n" +
        "    Note: null\n" +
        "    Count: 3\n" +
        "    Ratio: 0.0\n" +
        "    Labels:\n" +
        "      - c\n" +
        "    Map: null\n" +
        "    Extra: null\n" +
        "    Children: null\n";

    /// <summary>
    /// Verifies that serializing the same value repeatedly writes the same text every time, the text the value is
    /// written as.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCalledRepeatedly_ShouldWriteSameText()
    {
        ReuseModel model = CreateReuseModel(1);
        string first = YamlSerializer.Serialize(model);

        for (int call = 0; call < 5; call++)
            Assert.AreEqual(first, YamlSerializer.Serialize(model), $"call {call}");

        Assert.AreEqual(ReuseModelOneText, first);
    }

    /// <summary>
    /// Verifies that a converter that serializes another value while its own value is being written, and so nests a
    /// serializer call inside one in progress, leaves both documents as they are written on their own.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenConverterSerializesWhileWriting_ShouldWriteBothDocuments()
    {
        var options = new YamlSerializerOptions { Converters = { new NestingConverter() } };
        ReuseModel inner = CreateReuseModel(2);
        var outer = new NestingHolder { Before = 1, Nested = new NestingModel { Inner = inner }, After = 2 };

        string written = YamlSerializer.Serialize(outer, options);

        string innerText = YamlSerializer.Serialize(inner, options);
        Assert.AreEqual("Before: 1\nNested: " + YamlScalarReference.Format(innerText) + "\nAfter: 2\n", written);
    }

    /// <summary>
    /// Verifies that a call that failed part-way - by a reference cycle recorded inside nested mappings, by an
    /// exception a converter throws inside them, by the nesting limit, and by a string the writer rejects - leaves
    /// nothing behind for the next call, which writes its value as it is written on its own, and writes a graph nested
    /// to exactly the nesting limit.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenPreviousCallFailedPartWay_ShouldWriteNextValueCorrectly()
    {
        ReuseModel model = CreateReuseModel(3);
        string expected = YamlSerializer.Serialize(model);
        var limited = new YamlSerializerOptions { MaxDepth = 4 };
        string deepest = YamlSerializer.Serialize(CreateChain(4), limited);

        var cycle = new CycleNode { Id = 1 };
        cycle.Next = new CycleNode { Id = 2, Next = cycle };
        ReuseModel throwing = CreateReuseModel(3);
        throwing.Children![1].Extra = new ThrowingValue();
        ReuseModel rejected = CreateReuseModel(3);
        rejected.Children![2].Labels!.Add("\uD800");

        Action[] failures =
        [
            () => _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
            {
                _ = YamlSerializer.Serialize(new Dictionary<string, CycleNode> { ["root"] = cycle });
            }),
            () => _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                _ = YamlSerializer.Serialize(throwing, new YamlSerializerOptions { Converters = { new ThrowingConverter() } });
            }),
            () => _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
            {
                _ = YamlSerializer.Serialize(CreateChain(5), limited);
            }),
            () => _ = Assert.ThrowsExactly<ArgumentException>(() =>
            {
                _ = YamlSerializer.Serialize(rejected);
            }),
        ];

        for (int i = 0; i < failures.Length; i++)
        {
            failures[i]();

            Assert.AreEqual(deepest, YamlSerializer.Serialize(CreateChain(4), limited), $"failure {i}, chain");
            Assert.AreEqual(expected, YamlSerializer.Serialize(model), $"failure {i}, model");
        }
    }

    /// <summary>
    /// Verifies that serializing different values on many threads at once writes each value as it is written on its
    /// own.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCalledFromManyThreads_ShouldWriteEachValueCorrectly()
    {
        var options = new YamlSerializerOptions();
        ReuseModel[] models = Enumerable.Range(0, 64).Select(CreateReuseModel).ToArray();
        string[] expected = models.Select(model => YamlSerializer.Serialize(model, options)).ToArray();
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 2_000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int index = i % models.Length;
            string written = YamlSerializer.Serialize(models[index], options);
            if (!string.Equals(written, expected[index], StringComparison.Ordinal))
                failures.Add($"iteration {i}, model {index}");
        });

        Assert.IsEmpty(failures, string.Join(", ", failures.Take(5)));
    }

    /// <summary>
    /// Verifies that the writer state is cached per thread, so that two threads never take the same state from the
    /// cache at once.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenWriterStateIsCached_ShouldCacheItForEachThreadApart()
    {
        FieldInfo? cache = typeof(Utf8YamlWriter.WriterState).GetField("s_threadCache", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.IsNotNull(cache);
        Assert.IsTrue(cache.IsDefined(typeof(ThreadStaticAttribute), inherit: false));
    }

    /// <summary>
    /// Verifies that the state a call returns to its thread's cache keeps no reference to the call's destination,
    /// after a call that succeeded and after one whose reference cycle was recorded inside nested mappings.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallHasEnded_ShouldNotKeepDestinationAlive()
    {
        WeakReference written = SerializeToUnreferencedDestination(CreateReuseModel(1));
        WeakReference failed = SerializeCycleToUnreferencedDestination();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(written.IsAlive);
        Assert.IsFalse(failed.IsAlive);
    }

    /// <summary>
    /// Verifies that the state a call returns to its thread's cache keeps no reference to a key of a mapping the call
    /// left open when it recorded a reference cycle.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallRecordedFailureInsideOpenMappings_ShouldNotKeepKeysAlive()
    {
        WeakReference key = SerializeCycleUnderUnreferencedKey();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(key.IsAlive);
    }

    /// <summary>
    /// Verifies that the state a call returns to its thread's cache keeps no reference to a key of a mapping the call
    /// opened and closed, nested two and three deep, whether the call then succeeded or recorded a reference cycle at a
    /// shallower depth.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallClosedNestedMappings_ShouldNotKeepTheirKeysAlive()
    {
        (WeakReference Outer, WeakReference Inner) written = SerializeNestedUnderUnreferencedKeys(failAfter: false);
        (WeakReference Outer, WeakReference Inner) failed = SerializeNestedUnderUnreferencedKeys(failAfter: true);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(written.Outer.IsAlive);
        Assert.IsFalse(written.Inner.IsAlive);
        Assert.IsFalse(failed.Outer.IsAlive);
        Assert.IsFalse(failed.Inner.IsAlive);
    }

    /// <summary>
    /// Verifies that a writer created directly, which takes its state from the thread's cache and never returns it,
    /// does not disturb a serializer call made while it is in use or after it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDirectWriterInUse_ShouldWriteBothCorrectly()
    {
        ReuseModel model = CreateReuseModel(2);
        string expected = YamlSerializer.Serialize(model);

        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8YamlWriter(buffer);
        writer.WriteStartMapping();
        writer.WritePropertyName("b");
        writer.WriteStartSequence();
        writer.WriteInteger(1);

        Assert.AreEqual(expected, YamlSerializer.Serialize(model));

        writer.WriteEndSequence();
        writer.WritePropertyName("a");
        writer.WriteInteger(2);
        writer.WriteEndMapping();
        Assert.AreEqual("b:\n  - 1\na: 2\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.AreEqual(expected, YamlSerializer.Serialize(model));
    }

    /// <summary>
    /// Serializes a value into a destination this method alone references.
    /// </summary>
    /// <param name="model">The value.</param>
    /// <returns>A weak reference to the destination.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SerializeToUnreferencedDestination(ReuseModel model)
    {
        var buffer = new ArrayBufferWriter<byte>();
        YamlSerializer.Serialize(buffer, model);
        return new WeakReference(buffer);
    }

    /// <summary>
    /// Serializes a reference cycle, which fails, into a destination this method alone references.
    /// </summary>
    /// <returns>A weak reference to the destination.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SerializeCycleToUnreferencedDestination()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var cycle = new CycleNode { Id = 1 };
        cycle.Next = cycle;
        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            YamlSerializer.Serialize(buffer, new Dictionary<string, CycleNode> { ["root"] = cycle });
        });

        return new WeakReference(buffer);
    }

    /// <summary>
    /// Serializes a reference cycle, which fails inside the mapping its key opens, under a key this method alone
    /// references.
    /// </summary>
    /// <returns>A weak reference to the key.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SerializeCycleUnderUnreferencedKey()
    {
        string key = new('k', 3);
        var cycle = new CycleNode { Id = 1 };
        cycle.Next = cycle;
        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Serialize(new Dictionary<string, CycleNode> { [key] = cycle });
        });

        return new WeakReference(key);
    }

    /// <summary>
    /// Serializes mappings nested two and three deep under keys this method alone references, then, when asked to, a
    /// reference cycle at a shallower depth, which fails.
    /// </summary>
    /// <param name="failAfter">Whether a reference cycle is written after the nested mappings.</param>
    /// <returns>Weak references to the keys of the two nested mappings.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Outer, WeakReference Inner) SerializeNestedUnderUnreferencedKeys(bool failAfter)
    {
        string outer = new('o', 3);
        string inner = new('i', 3);
        var nested = new Dictionary<string, Dictionary<string, int>> { [outer] = new() { [inner] = 1 } };
        var root = new Dictionary<string, object> { ["first"] = nested };
        if (failAfter)
        {
            var cycle = new CycleNode { Id = 1 };
            cycle.Next = cycle;
            root["second"] = cycle;
            _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
            {
                _ = YamlSerializer.Serialize(root);
            });
        }
        else
        {
            Assert.AreEqual("first:\n  ooo:\n    iii: 1\n", YamlSerializer.Serialize(root));
        }

        return (new WeakReference(outer), new WeakReference(inner));
    }

    /// <summary>
    /// Creates a chain of nested values, each a mapping holding the next, the innermost holding none.
    /// </summary>
    /// <param name="depth">The number of mappings in the chain.</param>
    /// <returns>The outermost value.</returns>
    private static CycleNode CreateChain(int depth)
    {
        var node = new CycleNode { Id = depth };
        for (int i = depth - 1; i > 0; i--)
            node = new CycleNode { Id = i, Next = node };

        return node;
    }

    /// <summary>
    /// Creates a model with nested mappings, sequences and objects, its values derived from a seed.
    /// </summary>
    /// <param name="seed">The seed.</param>
    /// <returns>The model.</returns>
    private static ReuseModel CreateReuseModel(int seed) =>
        new()
        {
            Name = "model " + seed.ToString(CultureInfo.InvariantCulture),
            Note = seed % 2 == 0 ? "yes" : "a: b",
            Count = seed,
            Ratio = seed + 0.5,
            Labels = ["b", "a", seed.ToString(CultureInfo.InvariantCulture)],
            Map = new Dictionary<string, int>(StringComparer.Ordinal) { ["z"] = seed, ["a"] = seed + 1, ["m"] = seed + 2 },
            Extra = new NestingModel(),
            Children = Enumerable.Range(0, 3).Select(i => new ReuseModel { Name = "child " + i.ToString(CultureInfo.InvariantCulture), Count = i + seed, Labels = ["c"] }).ToList(),
        };

    /// <summary>
    /// A model with nested mappings, sequences and objects, one of them written through its runtime type.
    /// </summary>
    private sealed class ReuseModel
    {
        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets a note written quoted.
        /// </summary>
        /// <value>The note.</value>
        public string? Note { get; set; }

        /// <summary>
        /// Gets or sets the count.
        /// </summary>
        /// <value>The count.</value>
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets the ratio.
        /// </summary>
        /// <value>The ratio.</value>
        public double Ratio { get; set; }

        /// <summary>
        /// Gets or sets the labels.
        /// </summary>
        /// <value>The labels.</value>
        public List<string>? Labels { get; set; }

        /// <summary>
        /// Gets or sets the map.
        /// </summary>
        /// <value>The map.</value>
        public Dictionary<string, int>? Map { get; set; }

        /// <summary>
        /// Gets or sets a value written through its runtime type.
        /// </summary>
        /// <value>The value.</value>
        public object? Extra { get; set; }

        /// <summary>
        /// Gets or sets the children.
        /// </summary>
        /// <value>The children.</value>
        public List<ReuseModel>? Children { get; set; }
    }

    /// <summary>
    /// A model whose middle member is written by <see cref="NestingConverter" />.
    /// </summary>
    private sealed class NestingHolder
    {
        /// <summary>
        /// Gets or sets the member written before the nested one.
        /// </summary>
        /// <value>The integer.</value>
        public int Before { get; set; }

        /// <summary>
        /// Gets or sets the member written by a nested serializer call.
        /// </summary>
        /// <value>The nested value.</value>
        public NestingModel? Nested { get; set; }

        /// <summary>
        /// Gets or sets the member written after the nested one.
        /// </summary>
        /// <value>The integer.</value>
        public int After { get; set; }
    }

    /// <summary>
    /// A value written as the text of a nested serializer call.
    /// </summary>
    private sealed class NestingModel
    {
        /// <summary>
        /// Gets or sets the value the nested call serializes.
        /// </summary>
        /// <value>The inner value.</value>
        public ReuseModel? Inner { get; set; }
    }

    /// <summary>
    /// A value whose converter throws while it is written.
    /// </summary>
    private sealed class ThrowingValue
    {
    }

    /// <summary>
    /// Writes a <see cref="NestingModel" /> as a string holding a nested serializer call's text.
    /// </summary>
    private sealed class NestingConverter
        : YamlConverter<NestingModel>
    {
        /// <inheritdoc />
        public override NestingModel Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, NestingModel value, YamlSerializerOptions options) =>
            writer.WriteString(YamlSerializer.Serialize(value.Inner, options));
    }

    /// <summary>
    /// Begins a <see cref="ThrowingValue" /> as a mapping and throws before it ends.
    /// </summary>
    private sealed class ThrowingConverter
        : YamlConverter<ThrowingValue>
    {
        /// <inheritdoc />
        public override ThrowingValue Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, ThrowingValue value, YamlSerializerOptions options)
        {
            writer.WriteStartMapping();
            writer.WritePropertyName("partial");
            writer.WriteStartSequence();
            writer.WriteInteger(1);
            throw new InvalidOperationException("The value cannot be written.");
        }
    }
}
