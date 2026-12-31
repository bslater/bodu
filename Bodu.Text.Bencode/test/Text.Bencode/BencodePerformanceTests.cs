// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodePerformanceTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;
using Bodu.Test;
using Bodu.Test.Kat;
using Bodu.Test.Performance;
using Bodu.Test.Serialization;
using Bodu.Text.Bencode.Document;
using Bodu.Text.Bencode.Nodes;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Holds the time the Bencode operations take, against <see cref="System.Text.Json" /> doing the same over the same model,
/// and the bytes they allocate, to a budget, so that a change that makes one of them slower fails a test.
/// </summary>
[TestClass]
public sealed partial class BencodePerformanceTests
{
    /// <summary>The number of files of the set the operations read and write, some 25 KB of data.</summary>
    private const int FileCount = 150;

    /// <summary>
    /// Gets the operations and their limits.
    /// </summary>
    /// <value>The rows.</value>
    public static IEnumerable<object[]> Budgets
    {
        get
        {
            FileSet files = FileSet.Create(FileCount);
            var json = new JsonReference<FileSet>(files);
            var output = new ArrayBufferWriter<byte>(1 << 20);
            byte[] bencode = BencodeSerializer.Serialize(files);
            BencodeDocument document = BencodeDocument.Parse(bencode);
            BencodeNode node = BencodeNode.Parse(bencode)!;

            yield return [new PerformanceBudget("read tokens", () => ReadTokens(bencode), json.ReadTokens, 1.2, 0)];
            yield return [new PerformanceBudget("parse a document", () => ParseDocument(bencode), json.ParseDocument, 1.6, 61_000)];
            yield return [new PerformanceBudget("parse a node tree", () => _ = BencodeNode.Parse(bencode)!, json.ParseNode, 1.0, 266_000)];
            yield return [new PerformanceBudget("deserialize", () => _ = BencodeSerializer.Deserialize<FileSet>(bencode), json.Deserialize, 1.0, 86_000)];
            // An element is written as a copy of the bytes it was parsed from.
            yield return [new PerformanceBudget("write a document", () => document.WriteTo(NewWriter(output)), json.WriteDocument, 0.1, 800)];
            yield return [new PerformanceBudget("write a node tree", () => node.WriteTo(NewWriter(output)), json.WriteNode, 1.8, 10_800)];
            yield return [new PerformanceBudget("serialize", () => Serialize(output, files), json.Serialize, 1.6, 0)];

            // The array is wrapped, not copied: a copy would take another 8,000 bytes.
            var numbers = new MemberOf<ImmutableArray<int>> { Value = [.. Enumerable.Range(0, 2_000)] };
            var jsonNumbers = new JsonReference<MemberOf<ImmutableArray<int>>>(numbers);
            Serialize(output, numbers);
            byte[] numbersData = output.WrittenSpan.ToArray();
            yield return [new PerformanceBudget("deserialize an immutable array", () => _ = BencodeSerializer.Deserialize<MemberOf<ImmutableArray<int>>>(numbersData), jsonNumbers.Deserialize, 1.0, 24_900)];
            yield return [new PerformanceBudget("serialize an immutable array", () => Serialize(output, numbers), jsonNumbers.Serialize, 1.7, 0)];
        }
    }

    /// <summary>
    /// Gets or sets the context of the running test, whose output records each measurement.
    /// </summary>
    /// <value>The context MSTest supplies.</value>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// Verifies that an operation takes no longer, against the same operation of <see cref="System.Text.Json" />, and
    /// allocates no more, than its budget allows.
    /// </summary>
    /// <param name="budget">The operation and its limits.</param>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    [DynamicData(nameof(Budgets), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Operation_WhenTimedAgainstJson_ShouldStayWithinItsBudget(PerformanceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);

        PerformanceMeasurement measurement = PerformanceAssert.IsWithinBudget(budget, typeof(BencodeSerializer).Assembly);

        TestContext.WriteLine($"{budget.Name}: {measurement}");
    }

    /// <summary>
    /// Verifies that the first read of a model in a process compiles no more methods than its budget allows.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    public void Deserialize_WhenCalledFirst_ShouldCompileNoMoreMethodsThanItsBudget()
    {
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(300, DeserializeSmallSet, typeof(BencodeSerializer).Assembly);

        TestContext.WriteLine($"first deserialize: {compiled} methods compiled");
    }

    /// <summary>
    /// Verifies that the first write of a model in a process compiles no more methods than its budget allows.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    public void Serialize_WhenCalledFirst_ShouldCompileNoMoreMethodsThanItsBudget()
    {
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(440, SerializeSmallSet, typeof(BencodeSerializer).Assembly);

        TestContext.WriteLine($"first serialize: {compiled} methods compiled");
    }

    /// <summary>
    /// Reads a small set, with nothing prepared beforehand.
    /// </summary>
    private static void DeserializeSmallSet() =>
        _ = BencodeSerializer.Deserialize<FileSet>(
            "d7:Createdi1779867120e5:Filesld6:Blocksli0ei1ee6:Lengthi1048576e9:MediaType24:application/octet-stream8:Modifiedi1779867120e4:Pathl7:archive10:file-0.bineee4:Name14:A set of files5:Peersd10:file-0.bini3ee8:Trackersll36:https://backup.example.com/announce/eee"u8);

    /// <summary>
    /// Writes a small set, with nothing prepared beforehand.
    /// </summary>
    private static void SerializeSmallSet() =>
        _ = BencodeSerializer.Serialize(FileSet.Create(1));

    /// <summary>
    /// Reads every token of a document.
    /// </summary>
    /// <param name="bencode">The document.</param>
    private static void ReadTokens(byte[] bencode)
    {
        var reader = new Utf8BencodeReader(bencode);
        while (reader.Read())
        {
        }
    }

    /// <summary>
    /// Parses a read-only document and disposes it.
    /// </summary>
    /// <param name="bencode">The document.</param>
    private static void ParseDocument(byte[] bencode)
    {
        using BencodeDocument document = BencodeDocument.Parse(bencode);
        _ = document.RootElement.ValueKind;
    }

    /// <summary>
    /// Creates a writer over an emptied destination.
    /// </summary>
    /// <param name="output">The destination.</param>
    /// <returns>The writer.</returns>
    private static Utf8BencodeWriter NewWriter(ArrayBufferWriter<byte> output)
    {
        output.ResetWrittenCount();
        return new Utf8BencodeWriter(output);
    }

    /// <summary>
    /// Serializes a model to an emptied destination.
    /// </summary>
    /// <typeparam name="T">The type of the model.</typeparam>
    /// <param name="output">The destination.</param>
    /// <param name="model">The model.</param>
    private static void Serialize<T>(ArrayBufferWriter<byte> output, T model)
    {
        output.ResetWrittenCount();
        BencodeSerializer.Serialize(output, model);
    }
}
