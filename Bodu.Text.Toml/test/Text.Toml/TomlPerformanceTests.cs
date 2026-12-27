// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlPerformanceTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using Bodu.Test;
using Bodu.Test.Kat;
using Bodu.Test.Performance;
using Bodu.Test.Serialization;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Holds the time the TOML operations take, against <see cref="System.Text.Json" /> doing the same over the same model, and
/// the bytes they allocate, to a budget, so that a change that makes one of them slower fails a test.
/// </summary>
[TestClass]
public sealed class TomlPerformanceTests
{
    /// <summary>The number of services of the catalog the operations read and write, some 25 KB of text.</summary>
    private const int ServiceCount = 50;

    /// <summary>
    /// Gets the operations and their limits.
    /// </summary>
    /// <value>The rows.</value>
    public static IEnumerable<object[]> Budgets
    {
        get
        {
            PerformanceCatalog catalog = PerformanceCatalog.Create(ServiceCount);
            var json = new JsonReference<PerformanceCatalog>(catalog);
            var output = new ArrayBufferWriter<byte>(1 << 20);
            TomlSerializer.Serialize(output, catalog);
            byte[] toml = output.WrittenSpan.ToArray();
            TomlDocument document = TomlDocument.Parse(toml);
            TomlNode node = TomlNode.Parse(toml)!;

            // JSON has no comments, so a document with one at the end of every line is timed against the same document
            // without them.
            byte[] commented = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(toml).Replace("\n", " # a note\n", StringComparison.Ordinal));
            var keepComments = new TomlNodeOptions { PreserveComments = true };
            TomlNode commentedNode = TomlNode.Parse(commented, keepComments)!;

            yield return [new PerformanceBudget("read tokens", () => ReadTokens(toml), json.ReadTokens, 1.8, 0)];
            yield return [new PerformanceBudget("parse a document", () => ParseDocument(toml), json.ParseDocument, 1.7, 100)];
            yield return [new PerformanceBudget("parse a node tree", () => _ = TomlNode.Parse(toml)!, json.ParseNode, 1.2, 135_000)];
            yield return [new PerformanceBudget("parse a node tree with its comments", () => _ = TomlNode.Parse(commented, keepComments)!, json.ParseNode, 2.4, 315_000)];
            yield return [new PerformanceBudget("deserialize", () => _ = TomlSerializer.Deserialize<PerformanceCatalog>(toml), json.Deserialize, 1.6, 54_000)];
            yield return [new PerformanceBudget("write a document", () => document.RootElement.WriteTo(NewWriter(output)), json.WriteDocument, 2.4, 5_600)];
            yield return [new PerformanceBudget("write a node tree", () => node.WriteTo(NewWriter(output)), json.WriteNode, 1.8, 5_600)];
            yield return [new PerformanceBudget("write a node tree with its comments", () => commentedNode.WriteTo(NewWriter(output)), json.WriteNode, 4.8, 25_600)];
            yield return [new PerformanceBudget("serialize", () => Serialize(output, catalog), json.Serialize, 1.4, 0)];

            // JSON is written once and this text twice, first without the layout and then in it.
            var options = new TomlSerializerOptions { Layout = new TomlLayout { IndentSize = 2, MaxArrayWidth = 80, MaxInlineTableWidth = 80, LiteralStrings = true, MultiLineStrings = true } };
            yield return [new PerformanceBudget("serialize in a layout", () => Serialize(output, catalog, options), json.Serialize, 3.0, 0)];

            // Each styled member is written and then rewritten in its form.
            var styled = new StyledRows();
            for (int i = 0; i < 200; i++)
                styled.Rows.Add(new StyledRow { Flags = i * 1_000_003, Path = @"C:\data\service", Origin = new StyledPoint { X = i, Y = -i } });
            var jsonStyled = new JsonReference<StyledRows>(styled);
            yield return [new PerformanceBudget("serialize members in forms of their own", () => Serialize(output, styled), jsonStyled.Serialize, 3.7, 0)];

            // The array is wrapped, not copied: a copy would take another 8,000 bytes.
            var numbers = new MemberOf<ImmutableArray<int>> { Value = [.. Enumerable.Range(0, 2_000)] };
            var jsonNumbers = new JsonReference<MemberOf<ImmutableArray<int>>>(numbers);
            Serialize(output, numbers);
            byte[] numbersData = output.WrittenSpan.ToArray();
            yield return [new PerformanceBudget("deserialize an immutable array", () => _ = TomlSerializer.Deserialize<MemberOf<ImmutableArray<int>>>(numbersData), jsonNumbers.Deserialize, 2.0, 8_200)];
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

        PerformanceMeasurement measurement = PerformanceAssert.IsWithinBudget(budget, typeof(TomlSerializer).Assembly);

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
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(500, DeserializeSmallCatalog, typeof(TomlSerializer).Assembly);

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
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(490, SerializeSmallCatalog, typeof(TomlSerializer).Assembly);

        TestContext.WriteLine($"first serialize: {compiled} methods compiled");
    }

    /// <summary>
    /// Reads a small catalog, with nothing prepared beforehand.
    /// </summary>
    private static void DeserializeSmallCatalog() =>
        _ = TomlSerializer.Deserialize<PerformanceCatalog>(
            """
            Title = "Service catalog"
            Generated = 2026-05-27T07:32:00-08:00
            Ports = [8000, 8001]

            [[Services]]
            Name = "service-0"
            Host = "10.0.0.0"
            Port = 8000
            Enabled = true
            Weight = 0.5
            Tags = ["web", "public"]

            [[Services.Endpoints]]
            Name = "endpoint-0"
            Url = "https://service-0.example.com/v1"
            TimeoutMilliseconds = 1000
            """);

    /// <summary>
    /// Writes a small catalog, with nothing prepared beforehand.
    /// </summary>
    private static void SerializeSmallCatalog() =>
        _ = TomlSerializer.Serialize(PerformanceCatalog.Create(1));

    /// <summary>
    /// Reads every token of a document.
    /// </summary>
    /// <param name="toml">The document.</param>
    private static void ReadTokens(byte[] toml)
    {
        var reader = new Utf8TomlReader(toml);
        while (reader.Read())
        {
        }
    }

    /// <summary>
    /// Parses a read-only document and disposes it.
    /// </summary>
    /// <param name="toml">The document.</param>
    private static void ParseDocument(byte[] toml)
    {
        using TomlDocument document = TomlDocument.Parse(toml);
        _ = document.RootElement.ValueKind;
    }

    /// <summary>
    /// Creates a writer over an emptied destination.
    /// </summary>
    /// <param name="output">The destination.</param>
    /// <returns>The writer.</returns>
    private static Utf8TomlWriter NewWriter(ArrayBufferWriter<byte> output)
    {
        output.ResetWrittenCount();
        return new Utf8TomlWriter(output);
    }

    /// <summary>
    /// Serializes a model to an emptied destination.
    /// </summary>
    /// <typeparam name="T">The type of the model.</typeparam>
    /// <param name="output">The destination.</param>
    /// <param name="model">The model.</param>
    /// <param name="options">The options, or <see langword="null" /> for the default ones.</param>
    private static void Serialize<T>(ArrayBufferWriter<byte> output, T model, TomlSerializerOptions? options = null)
    {
        output.ResetWrittenCount();
        TomlSerializer.Serialize(output, model, options);
    }

    /// <summary>
    /// A document of rows whose members have styles.
    /// </summary>
    private sealed class StyledRows
    {
        /// <summary>
        /// Gets or sets the rows.
        /// </summary>
        /// <value>The rows.</value>
        public List<StyledRow> Rows { get; set; } = [];
    }

    /// <summary>
    /// A row with a member in each kind of style.
    /// </summary>
    private sealed class StyledRow
    {
        /// <summary>
        /// Gets or sets an integer written in hexadecimal.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public int Flags { get; set; }

        /// <summary>
        /// Gets or sets a string written as a literal one.
        /// </summary>
        /// <value>The string.</value>
        [TomlStyle(StringStyle = TomlStringStyle.Literal)]
        public string? Path { get; set; }

        /// <summary>
        /// Gets or sets an object written on one line.
        /// </summary>
        /// <value>The object.</value>
        [TomlStyle(Inline = true)]
        public StyledPoint? Origin { get; set; }
    }

    /// <summary>
    /// A small object.
    /// </summary>
    private sealed class StyledPoint
    {
        /// <summary>
        /// Gets or sets the first coordinate.
        /// </summary>
        /// <value>The coordinate.</value>
        public int X { get; set; }

        /// <summary>
        /// Gets or sets the second coordinate.
        /// </summary>
        /// <value>The coordinate.</value>
        public int Y { get; set; }
    }
}
