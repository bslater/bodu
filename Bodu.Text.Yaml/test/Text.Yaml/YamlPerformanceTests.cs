// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlPerformanceTests.cs" company="Bodu Pty. Ltd.">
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
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Nodes;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Holds the time the YAML operations take, against <see cref="System.Text.Json" /> doing the same over the same model, and
/// the bytes they allocate, to a budget, so that a change that makes one of them slower fails a test.
/// </summary>
[TestClass]
public sealed class YamlPerformanceTests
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
            YamlSerializer.Serialize(output, catalog);
            byte[] yaml = output.WrittenSpan.ToArray();
            string text = Encoding.UTF8.GetString(yaml);
            YamlDocument document = YamlDocument.Parse(yaml);
            YamlNode node = YamlNode.Parse(text)!;

            yield return [new PerformanceBudget("read tokens", () => ReadTokens(yaml), json.ReadTokens, 3.4, 76_000)];
            yield return [new PerformanceBudget("parse a document", () => ParseDocument(yaml), json.ParseDocument, 1.3, 140)];
            yield return [new PerformanceBudget("parse a node tree", () => _ = YamlNode.Parse(text)!, json.ParseNode, 1.0, 120_000)];
            yield return [new PerformanceBudget("deserialize", () => _ = YamlSerializer.Deserialize<PerformanceCatalog>(yaml), json.Deserialize, 1.4, 54_000)];
            yield return [new PerformanceBudget("write a document", () => document.RootElement.WriteTo(NewWriter(output)), json.WriteDocument, 2.9, 400)];
            yield return [new PerformanceBudget("write a node tree", () => node.WriteTo(NewWriter(output)), json.WriteNode, 2.8, 300)];
            yield return [new PerformanceBudget("serialize", () => Serialize(output, catalog), json.Serialize, 1.8, 0)];

            // A dotted text is no number once it holds a second point, and is written without being parsed as one.
            string[] addresses = [.. Enumerable.Range(0, 2_000).Select(i => $"10.0.{i / 256}.{i % 256}")];
            var jsonAddresses = new JsonReference<string[]>(addresses);
            yield return [new PerformanceBudget("serialize dotted texts", () => Serialize(output, addresses), jsonAddresses.Serialize, 3.0, 0)];

            // The array is wrapped, not copied: a copy would take another 8,000 bytes.
            var numbers = new MemberOf<ImmutableArray<int>> { Value = [.. Enumerable.Range(0, 2_000)] };
            var jsonNumbers = new JsonReference<MemberOf<ImmutableArray<int>>>(numbers);
            Serialize(output, numbers);
            byte[] numbersData = output.WrittenSpan.ToArray();
            yield return [new PerformanceBudget("deserialize an immutable array", () => _ = YamlSerializer.Deserialize<MemberOf<ImmutableArray<int>>>(numbersData), jsonNumbers.Deserialize, 1.7, 8_200)];
            yield return [new PerformanceBudget("serialize an immutable array", () => Serialize(output, numbers), jsonNumbers.Serialize, 3.3, 0)];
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

        PerformanceMeasurement measurement = PerformanceAssert.IsWithinBudget(budget, typeof(YamlSerializer).Assembly);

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
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(520, DeserializeSmallCatalog, typeof(YamlSerializer).Assembly);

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
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(470, SerializeSmallCatalog, typeof(YamlSerializer).Assembly);

        TestContext.WriteLine($"first serialize: {compiled} methods compiled");
    }

    /// <summary>
    /// Reads a small catalog, with nothing prepared beforehand.
    /// </summary>
    private static void DeserializeSmallCatalog() =>
        _ = YamlSerializer.Deserialize<PerformanceCatalog>(
            """
            Title: Service catalog
            Generated: 2026-05-27T07:32:00-08:00
            Ports: [8000, 8001]
            Services:
              - Name: service-0
                Host: 10.0.0.0
                Port: 8000
                Enabled: true
                Weight: 0.5
                Tags: [web, public]
                Endpoints:
                  - Name: endpoint-0
                    Url: https://service-0.example.com/v1
                    TimeoutMilliseconds: 1000
            """);

    /// <summary>
    /// Writes a small catalog, with nothing prepared beforehand.
    /// </summary>
    private static void SerializeSmallCatalog() =>
        _ = YamlSerializer.Serialize(PerformanceCatalog.Create(1));

    /// <summary>
    /// Reads every token of a document.
    /// </summary>
    /// <param name="yaml">The document.</param>
    private static void ReadTokens(byte[] yaml)
    {
        var reader = new Utf8YamlReader(yaml);
        while (reader.Read())
        {
        }
    }

    /// <summary>
    /// Parses a read-only document and disposes it.
    /// </summary>
    /// <param name="yaml">The document.</param>
    private static void ParseDocument(byte[] yaml)
    {
        using YamlDocument document = YamlDocument.Parse(yaml);
        _ = document.RootElement.ValueKind;
    }

    /// <summary>
    /// Creates a writer over an emptied destination.
    /// </summary>
    /// <param name="output">The destination.</param>
    /// <returns>The writer.</returns>
    private static Utf8YamlWriter NewWriter(ArrayBufferWriter<byte> output)
    {
        output.ResetWrittenCount();
        return new Utf8YamlWriter(output);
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
        YamlSerializer.Serialize(output, model);
    }
}
