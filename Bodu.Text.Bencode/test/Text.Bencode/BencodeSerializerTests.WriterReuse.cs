// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeSerializerTests.WriterReuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Serialization;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that the writer state and write state a serializer call takes from its thread's cache, and returns when
/// the call ends, carry nothing from one call into another: across calls, in a call nested in another, after a call
/// that failed part-way, and on many threads at once.
/// </summary>
public partial class BencodeSerializerTests
{
    /// <summary>
    /// Verifies that serializing the same value repeatedly writes the same bytes every time.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCalledRepeatedly_ShouldWriteSameBytes()
    {
        ReuseModel model = CreateReuseModel(3);
        byte[] first = BencodeSerializer.Serialize(model);

        for (int call = 0; call < 5; call++)
            CollectionAssert.AreEqual(first, BencodeSerializer.Serialize(model), $"call {call}");
    }

    /// <summary>
    /// Verifies that a converter that serializes another value while its own value is being written, and so nests a
    /// serializer call inside one in progress, leaves both documents as they are written on their own.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenConverterSerializesWhileWriting_ShouldWriteBothDocuments()
    {
        var options = new BencodeSerializerOptions { Converters = { new NestingConverter() } };
        ReuseModel inner = CreateReuseModel(2);
        var outer = new NestingHolder { Before = 1, Nested = new NestingModel { Inner = inner }, After = 2 };

        byte[] written = BencodeSerializer.Serialize(outer, options);

        byte[] innerBytes = BencodeSerializer.Serialize(inner, options);
        string expected = $"d5:Afteri2e6:Beforei1e6:Nested{innerBytes.Length}:{Encoding.Latin1.GetString(innerBytes)}e";
        Assert.AreEqual(expected, Encoding.Latin1.GetString(written));
    }

    /// <summary>
    /// Verifies that a call that failed part-way - inside nested dictionaries, by an exception, and by a recorded
    /// depth failure - leaves nothing behind for the next call, which writes its value as it is written on its own,
    /// and writes a graph nested to exactly the nesting limit.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenPreviousCallFailedPartWay_ShouldWriteNextValueCorrectly()
    {
        ReuseModel model = CreateReuseModel(3);
        byte[] expected = BencodeSerializer.Serialize(model);
        var limited = new BencodeSerializerOptions { MaxDepth = 4 };
        byte[] deepest = BencodeSerializer.Serialize(CreateReuseChain(4), limited);

        ReuseModel failing = CreateReuseModel(3);
        failing.Children![1].Labels = ["x", null];
        _ = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            BencodeSerializer.Serialize(new ArrayBufferWriter<byte>(), failing);
        });

        CollectionAssert.AreEqual(deepest, BencodeSerializer.Serialize(CreateReuseChain(4), limited));
        CollectionAssert.AreEqual(expected, BencodeSerializer.Serialize(model));

        _ = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            BencodeSerializer.Serialize(new ArrayBufferWriter<byte>(), CreateReuseModel(3), new BencodeSerializerOptions { MaxDepth = 2 });
        });

        CollectionAssert.AreEqual(deepest, BencodeSerializer.Serialize(CreateReuseChain(4), limited));
        CollectionAssert.AreEqual(expected, BencodeSerializer.Serialize(model));
    }

    /// <summary>
    /// Verifies that the writer state and the write state are cached per thread, so that two threads never take the
    /// same state from a cache at once.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenStatesAreCached_ShouldCacheThemForEachThreadApart()
    {
        FieldInfo? writerCache = typeof(Utf8BencodeWriter.WriterState).GetField("s_threadCache", BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo? writeStackCache = typeof(BencodeWriteStack).GetNestedType("Core", BindingFlags.NonPublic)?.GetField("s_threadCache", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.IsNotNull(writerCache);
        Assert.IsNotNull(writeStackCache);
        Assert.IsTrue(writerCache.IsDefined(typeof(ThreadStaticAttribute), inherit: false));
        Assert.IsTrue(writeStackCache.IsDefined(typeof(ThreadStaticAttribute), inherit: false));
    }

    /// <summary>
    /// Verifies that serializing different values on many threads at once writes each value as it is written on its
    /// own.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCalledFromManyThreads_ShouldWriteEachValueCorrectly()
    {
        var options = new BencodeSerializerOptions();
        ReuseModel[] models = Enumerable.Range(0, 64).Select(CreateReuseModel).ToArray();
        byte[][] expected = models.Select(model => BencodeSerializer.Serialize(model, options)).ToArray();
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 2_000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int index = i % models.Length;
            byte[] written = BencodeSerializer.Serialize(models[index], options);
            if (!written.AsSpan().SequenceEqual(expected[index]))
                failures.Add($"iteration {i}, model {index}");
        });

        Assert.IsEmpty(failures, string.Join(", ", failures.Take(5)));
    }

    /// <summary>
    /// Verifies that the state a call returns to its thread's cache keeps no reference to the call's destination.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallHasEnded_ShouldNotKeepDestinationAlive()
    {
        WeakReference destination = SerializeToUnreferencedDestination(CreateReuseModel(1));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(destination.IsAlive);
    }

    /// <summary>
    /// Verifies that a writer created directly, which takes its state from the thread's cache and never returns it,
    /// does not disturb a serializer call made while it is in use or after it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDirectWriterInUse_ShouldWriteBothCorrectly()
    {
        ReuseModel model = CreateReuseModel(2);
        byte[] expected = BencodeSerializer.Serialize(model);

        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);
        writer.WriteStartDictionary();
        writer.WriteInteger("b", 1);

        CollectionAssert.AreEqual(expected, BencodeSerializer.Serialize(model));

        writer.WriteInteger("a", 2);
        writer.WriteEndDictionary();
        Assert.AreEqual("d1:ai2e1:bi1ee", Encoding.Latin1.GetString(buffer.WrittenSpan));
        CollectionAssert.AreEqual(expected, BencodeSerializer.Serialize(model));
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
        BencodeSerializer.Serialize(buffer, model);
        return new WeakReference(buffer);
    }

    /// <summary>
    /// Creates a chain of nested values, each a dictionary holding the next, the innermost holding none.
    /// </summary>
    /// <param name="depth">The number of dictionaries in the chain.</param>
    /// <returns>The outermost value.</returns>
    private static ReuseChain CreateReuseChain(int depth)
    {
        var node = new ReuseChain { Id = depth };
        for (int i = depth - 1; i > 0; i--)
            node = new ReuseChain { Id = i, Next = node };

        return node;
    }

    /// <summary>
    /// Creates a model with nested dictionaries, lists and objects, its values derived from a seed.
    /// </summary>
    /// <param name="seed">The seed.</param>
    /// <returns>The model.</returns>
    private static ReuseModel CreateReuseModel(int seed) =>
        new()
        {
            Name = "model " + seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Count = seed,
            Labels = ["b", "a", seed.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            Map = new Dictionary<string, int>(StringComparer.Ordinal) { ["z"] = seed, ["a"] = seed + 1, ["m"] = seed + 2 },
            Children = Enumerable.Range(0, 3).Select(i => new ReuseModel { Name = "child " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), Count = i + seed, Labels = ["c"] }).ToList(),
        };

    /// <summary>
    /// A model with nested dictionaries, lists and objects, declared out of key order.
    /// </summary>
    private sealed class ReuseModel
    {
        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the count.
        /// </summary>
        /// <value>The count.</value>
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets the labels.
        /// </summary>
        /// <value>The labels.</value>
        public List<string?>? Labels { get; set; }

        /// <summary>
        /// Gets or sets the map.
        /// </summary>
        /// <value>The map.</value>
        public Dictionary<string, int>? Map { get; set; }

        /// <summary>
        /// Gets or sets the children.
        /// </summary>
        /// <value>The children.</value>
        public List<ReuseModel>? Children { get; set; }
    }

    /// <summary>
    /// A link of a chain of nested dictionaries.
    /// </summary>
    private sealed class ReuseChain
    {
        /// <summary>
        /// Gets or sets the identifier.
        /// </summary>
        /// <value>The identifier.</value>
        public int Id { get; set; }

        /// <summary>
        /// Gets or sets the next link, or <see langword="null" /> for the innermost one.
        /// </summary>
        /// <value>The next link.</value>
        public ReuseChain? Next { get; set; }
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
    /// A value written as the bytes of a nested serializer call.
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
    /// Writes a <see cref="NestingModel" /> as a byte string holding a nested serializer call's bytes.
    /// </summary>
    private sealed class NestingConverter
        : BencodeConverter<NestingModel>
    {
        /// <inheritdoc />
        public override NestingModel Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8BencodeWriter writer, NestingModel value, BencodeSerializerOptions options) =>
            writer.WriteByteString(BencodeSerializer.Serialize(value.Inner, options));
    }

    /// <summary>
    /// Verifies that values whose documents range from a few bytes to many kilobytes, written one after another on one
    /// thread in an order that alternates small and large, are each written as a thread that writes only that value
    /// writes it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDocumentSizesAlternate_ShouldWriteEachAsAThreadOfItsOwnDoes()
    {
        int[] sizes = [0, 40, 1, 200, 2, 3000, 0, 12, 600, 5];
        byte[][] expected = sizes.Select(size => SerializeOnNewThread(CreateSizedReuseModel(size))).ToArray();

        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < sizes.Length; i++)
                CollectionAssert.AreEqual(expected[i], BencodeSerializer.Serialize(CreateSizedReuseModel(sizes[i])), $"round {round}, size {sizes[i]}");
        }
    }

    /// <summary>
    /// Verifies that dictionaries whose bytes come to each length either side of the dictionary buffer the writer keeps
    /// between documents, two kilobytes, written in turn on one thread as they grow and shrink, so that each starts in
    /// the buffer kept or in one rented and some outgrow it, are each written as a thread of their own writes them.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryBytesCrossTheKeptBufferLength_ShouldWriteEachAsAThreadOfItsOwnDoes()
    {
        // The dictionary d1:a<n>:<n bytes>e takes ten bytes more than n, as n has four digits here.
        int[] lengths = [.. Enumerable.Range(2030, 40), .. Enumerable.Range(2030, 40).Reverse(), 1100, 2048, 5000, 2047, 1010, 2049, 2048];
        Dictionary<string, string>[] values = [.. lengths.Select(length => new Dictionary<string, string>(StringComparer.Ordinal) { ["a"] = new string('x', length - 10) })];
        byte[][] expected = [.. values.Select(SerializeOnNewThread)];

        for (int i = 0; i < values.Length; i++)
        {
            byte[] written = BencodeSerializer.Serialize(values[i]);

            Assert.AreEqual(lengths[i], written.Length, $"value {i}");
            CollectionAssert.AreEqual(expected[i], written, $"value {i}, {lengths[i]} bytes");
        }
    }

    /// <summary>
    /// Verifies that the arrays the shared pool hands out after a thread's writes, of every length a dictionary buffer
    /// takes, are not written by the writes that follow, so no buffer a write keeps is one it gave back to the pool.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenArraysAreRentedBetweenWrites_ShouldNotWriteIntoThem()
    {
        ReuseModel small = CreateSizedReuseModel(1);
        ReuseModel large = CreateSizedReuseModel(200);
        byte[] smallExpected = SerializeOnNewThread(small);
        byte[] largeExpected = SerializeOnNewThread(large);
        int[] lengths = [512, 1024, 2048, 4096, 8192, 16384, 32768];

        foreach (ReuseModel model in (ReuseModel[])[small, large, small, small, large, large, small])
        {
            _ = BencodeSerializer.Serialize(model);

            byte[][] rented = [.. lengths.Select(length => ArrayPool<byte>.Shared.Rent(length))];
            try
            {
                foreach (byte[] array in rented)
                    array.AsSpan().Fill(0xA5);

                CollectionAssert.AreEqual(smallExpected, BencodeSerializer.Serialize(small));
                CollectionAssert.AreEqual(largeExpected, BencodeSerializer.Serialize(large));

                for (int i = 0; i < rented.Length; i++)
                    Assert.AreEqual(-1, rented[i].AsSpan().IndexOfAnyExcept((byte)0xA5), $"The array rented at {lengths[i]} bytes was written.");
            }
            finally
            {
                foreach (byte[] array in rented)
                    ArrayPool<byte>.Shared.Return(array);
            }
        }
    }

    /// <summary>
    /// Verifies that a large value whose write fails part-way, after its dictionaries have grown past a few kilobytes,
    /// leaves nothing behind for the small and large values written after it on the thread.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenALargeWriteFailedPartWay_ShouldWriteTheNextValuesAsAThreadOfTheirOwnDoes()
    {
        ReuseModel small = CreateSizedReuseModel(1);
        ReuseModel large = CreateSizedReuseModel(400);
        byte[] smallExpected = SerializeOnNewThread(small);
        byte[] largeExpected = SerializeOnNewThread(large);

        ReuseModel failing = CreateSizedReuseModel(400);
        failing.Children![350].Labels = ["x", null];
        var destination = new ArrayBufferWriter<byte>();
        _ = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            BencodeSerializer.Serialize(destination, failing);
        });

        Assert.AreEqual(0, destination.WrittenCount);
        CollectionAssert.AreEqual(smallExpected, BencodeSerializer.Serialize(small));
        CollectionAssert.AreEqual(largeExpected, BencodeSerializer.Serialize(large));
        CollectionAssert.AreEqual(smallExpected, BencodeSerializer.Serialize(small));
    }

    /// <summary>
    /// Serializes a value on a thread created for it, whose cache holds no state from an earlier write.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The bytes written.</returns>
    private static byte[] SerializeOnNewThread<T>(T value)
    {
        byte[]? written = null;
        var thread = new Thread(() => written = BencodeSerializer.Serialize(value));
        thread.Start();
        thread.Join();
        return written!;
    }

    /// <summary>
    /// Creates a model with the specified number of children, whose document grows with that number.
    /// </summary>
    /// <param name="children">The number of children.</param>
    /// <returns>The model.</returns>
    private static ReuseModel CreateSizedReuseModel(int children) =>
        new()
        {
            Name = "sized " + children.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Count = children,
            Map = new Dictionary<string, int>(StringComparer.Ordinal) { ["z"] = children, ["a"] = 1 },
            Children = Enumerable.Range(0, children).Select(i => new ReuseModel
            {
                Name = "child " + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Count = i,
                Labels = ["c", i.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            }).ToList(),
        };
}
