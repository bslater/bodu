// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.Parse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies that <see cref="TomlNode.Parse(ReadOnlySpan{byte})" /> materializes the correct node kinds from TOML
/// documents, rejects malformed input with <see cref="TomlFormatException" />, and round-trips canonical documents
/// byte-for-byte through <see cref="TomlNode.ToUtf8Bytes" />.
/// </summary>
public partial class TomlNodeTests
{
    /// <summary>
    /// Yields malformed TOML documents that <see cref="TomlNode.Parse(ReadOnlySpan{byte})" /> must reject with
    /// <see cref="TomlFormatException" />.
    /// </summary>
    /// <returns>One <c>[DynamicData]</c> row per malformed-input scenario.</returns>
    public static IEnumerable<object[]> MalformedDocuments()
    {
        static object[] Row(string name, string toml) => [new InvalidKat<string>(name, toml, typeof(TomlFormatException))];

        yield return Row("key without equals", "a 1\n");
        yield return Row("key without value", "a =\n");
        yield return Row("duplicate key", "a = 1\na = 2\n");
        yield return Row("unterminated basic string", "a = \"abc\n");
        yield return Row("invalid escape", "a = \"\\q\"\n");
        yield return Row("integer leading zero", "a = 01\n");
        yield return Row("integer overflow", "a = 9223372036854775808\n");
        yield return Row("float bad exponent", "a = 1e\n");
        yield return Row("month out of range", "a = 2020-13-01\n");
        yield return Row("capitalized true", "a = True\n");
        yield return Row("unterminated table header", "[a\n");
        yield return Row("duplicate table", "[a]\n[a]\n");
        yield return Row("table over value", "a = 1\n[a]\n");
        yield return Row("unterminated array", "a = [1, 2\n");
        yield return Row("array missing comma", "a = [1 2]\n");
        yield return Row("unterminated inline table", "a = {x = 1\n");
        yield return Row("trailing content after value", "a = 1 2\n");
    }

    /// <summary>
    /// Verifies that each malformed TOML document is rejected by <see cref="TomlNode.Parse(ReadOnlySpan{byte})" />
    /// with <see cref="TomlFormatException" />.
    /// </summary>
    /// <param name="kat">The malformed-input scenario under test.</param>
    [TestMethod]
    [DynamicData(nameof(MalformedDocuments), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    [TestCategory("Regression")]
    public void Parse_WhenInputMalformed_ShouldThrowTomlFormatException(InvalidKat<string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);
        byte[] bytes = Encoding.UTF8.GetBytes(kat.Input);

        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(bytes);
        });
    }

    /// <summary>
    /// Verifies that parsing an empty document yields an empty <see cref="TomlObject" /> root, because the TOML root
    /// is always a table.
    /// </summary>
    [TestMethod]
    public void Parse_WhenInputEmpty_ShouldReturnEmptyObjectRoot()
    {
        var node = TomlNode.Parse(ReadOnlySpan<byte>.Empty);

        TomlObject root = node!.AsObject();
        Assert.AreEqual(0, root.Count);
    }

    /// <summary>
    /// Verifies that parsing materializes each TOML scalar kind as a <see cref="TomlValue" /> of the matching
    /// <see cref="TomlValueKind" />.
    /// </summary>
    /// <param name="toml">The single-member TOML document.</param>
    /// <param name="expectedKind">The expected kind of the member node.</param>
    [TestMethod]
    [DataRow("a = \"x\"\n", TomlValueKind.String)]
    [DataRow("a = 42\n", TomlValueKind.Integer)]
    [DataRow("a = 1.5\n", TomlValueKind.Float)]
    [DataRow("a = true\n", TomlValueKind.Boolean)]
    [DataRow("a = 1979-05-27T07:32:00Z\n", TomlValueKind.OffsetDateTime)]
    [DataRow("a = 1979-05-27T07:32:00\n", TomlValueKind.LocalDateTime)]
    [DataRow("a = 1979-05-27\n", TomlValueKind.LocalDate)]
    [DataRow("a = 07:32:00\n", TomlValueKind.LocalTime)]
    [DataRow("a = [1]\n", TomlValueKind.Array)]
    [DataRow("a = {x = 1}\n", TomlValueKind.Table)]
    public void Parse_WhenMemberKindVaries_ShouldMaterializeMatchingNodeKind(string toml, TomlValueKind expectedKind)
    {
        var node = TomlNode.Parse(Encoding.UTF8.GetBytes(toml));

        Assert.AreEqual(expectedKind, node!.AsObject()["a"]!.GetValueKind());
    }

    /// <summary>
    /// Verifies that parsing canonical documents and re-serializing the resulting trees reproduces the source
    /// byte-for-byte.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="input">The canonical TOML document.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("empty document", "")]
    [DataRow("scalar kinds", "s = \"x\"\ni = 42\nf = 1.5\nb = true\n")]
    [DataRow("date-time kinds", "odt = 1979-05-27T07:32:00Z\nldt = 1979-05-27T07:32:00\nld = 1979-05-27\nlt = 07:32:00\n")]
    [DataRow("integer extremes", "min = -9223372036854775808\nmax = 9223372036854775807\n")]
    [DataRow("arrays", "a = [1, 2, 3]\nnested = [[1], []]\n")]
    [DataRow("sub-table", "name = \"x\"\n\n[sub]\nk = \"v\"\n")]
    public void Parse_WhenInputCanonical_ShouldRoundTripThroughToUtf8Bytes(string testName, string input)
    {
        _ = testName;
        byte[] bytes = Encoding.UTF8.GetBytes(input);

        byte[] roundTripped = TomlNode.Parse(bytes)!.ToUtf8Bytes();

        CollectionAssert.AreEqual(bytes, roundTripped);
    }

    /// <summary>
    /// Verifies that parsing a nested document links every child node to its container, so
    /// <see cref="TomlNode.Root" /> walks back to the parsed root.
    /// </summary>
    [TestMethod]
    public void Parse_WhenInputNested_ShouldBuildParentLinks()
    {
        var root = TomlNode.Parse(Encoding.UTF8.GetBytes("list = [1]\n"));

        TomlNode list = root!.AsObject()["list"]!;
        TomlNode leaf = list.AsArray()[0]!;

        Assert.AreSame(root, list.Parent);
        Assert.AreSame(list, leaf.Parent);
        Assert.AreSame(root, leaf.Root);
        Assert.IsNull(root.Parent);
    }

    /// <summary>
    /// Verifies that a parsed array holds its elements in document order, each with the array as its parent, whatever
    /// its length, and still takes an element added after the parse.
    /// </summary>
    /// <param name="toml">The document, whose array <c>a</c> holds the integers from one up.</param>
    /// <param name="length">The number of elements in the array.</param>
    [TestMethod]
    [DataRow("a = []\n", 0, DisplayName = "empty")]
    [DataRow("a = [1]\n", 1, DisplayName = "one element")]
    [DataRow("a = [1, 2, 3, 4]\n", 4, DisplayName = "four elements")]
    [DataRow("a = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17]\n", 17, DisplayName = "seventeen elements")]
    public void Parse_WhenArrayLengthVaries_ShouldHoldTheElementsInOrder(string toml, int length)
    {
        var root = TomlNode.Parse(Encoding.UTF8.GetBytes(toml));
        TomlArray array = root!.AsObject()["a"]!.AsArray();

        Assert.AreEqual(length, array.Count);
        for (int i = 0; i < length; i++)
        {
            TomlNode element = array[i]!;
            Assert.AreEqual((long)(i + 1), (long)element, $"The element at {i}.");
            Assert.AreSame(array, element.Parent, $"The parent of the element at {i}.");
        }

        array.Add(TomlValue.Create(0L));
        Assert.AreEqual(length + 1, array.Count);
    }

    /// <summary>
    /// Verifies that an array of tables parses into a <see cref="TomlArray" /> of <see cref="TomlObject" /> elements
    /// in document order.
    /// </summary>
    [TestMethod]
    public void Parse_WhenArrayOfTables_ShouldMaterializeArrayOfObjects()
    {
        var root = TomlNode.Parse(Encoding.UTF8.GetBytes("[[p]]\nname = \"a\"\n\n[[p]]\nname = \"b\"\n"));

        TomlArray products = root!.AsObject()["p"]!.AsArray();
        Assert.AreEqual(2, products.Count);
        Assert.AreEqual("a", (string)products[0]!["name"]!);
        Assert.AreEqual("b", (string)products[1]!["name"]!);
    }

    /// <summary>
    /// Gets documents that use each piece of syntax TOML v1.1.0 added, with the text their node trees write.
    /// </summary>
    /// <returns>One row per piece of syntax.</returns>
    public static IEnumerable<object[]> GetV11Documents()
    {
        yield return [new ValidKat<string, string>("escape character", "a = \"\\e\"\n", "a = \"\\u001B\"\n")];
        yield return [new ValidKat<string, string>("two-digit escape", "a = \"\\x41\"\n", "a = \"A\"\n")];
        yield return [new ValidKat<string, string>("local time without seconds", "a = 07:32\n", "a = 07:32:00\n")];
        yield return [new ValidKat<string, string>("local date-time without seconds", "a = 2026-01-02T07:32\n", "a = 2026-01-02T07:32:00\n")];
        yield return [new ValidKat<string, string>("offset date-time without seconds", "a = 2026-01-02T07:32Z\n", "a = 2026-01-02T07:32:00Z\n")];
        yield return [new ValidKat<string, string>("line breaks in an inline table", "a = {\n  b = 1,\n  c = 2\n}\n", "[a]\nb = 1\nc = 2\n")];
        yield return [new ValidKat<string, string>("trailing comma in an inline table", "a = { b = 1, }\n", "[a]\nb = 1\n")];
    }

    /// <summary>
    /// Verifies that a parse under TOML v1.1.0 reads the syntax that version added, and that the tree writes text that a
    /// default parse, under v1.0.0, reads back.
    /// </summary>
    /// <param name="kat">The document and the text its tree writes.</param>
    [TestMethod]
    [DynamicData(nameof(GetV11Documents), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Parse_WhenSpecVersionIsV11_ShouldReadItsSyntax(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        TomlNode node = TomlNode.Parse(Encoding.UTF8.GetBytes(kat.Input), new TomlNodeOptions { SpecVersion = TomlSpecVersion.V1_1 })!;

        Assert.AreEqual(kat.Expected, node.ToString());
        Assert.AreEqual(kat.Expected, TomlNode.Parse(Encoding.UTF8.GetBytes(kat.Expected))!.ToString());
    }

    /// <summary>
    /// Verifies that a parse with default options is one under TOML v1.0.0, which refuses the syntax v1.1.0 added.
    /// </summary>
    /// <param name="kat">The document that uses the syntax.</param>
    [TestMethod]
    [DynamicData(nameof(GetV11Documents), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Parse_WhenSpecVersionIsOmitted_ShouldRefuseV11Syntax(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] toml = Encoding.UTF8.GetBytes(kat.Input);

        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(toml, new TomlNodeOptions { PreserveComments = true });
        });
        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(toml);
        });
    }

    /// <summary>
    /// Verifies that the default parse builds case-sensitive tables, so a lookup differing only in case misses.
    /// </summary>
    [TestMethod]
    public void Parse_WhenOptionsOmitted_ShouldBuildCaseSensitiveTables()
    {
        TomlObject root = TomlNode.Parse(Encoding.UTF8.GetBytes("Name = \"x\"\n"))!.AsObject();

        Assert.IsFalse(root.ContainsKey("name"));
        Assert.IsTrue(root.ContainsKey("Name"));
    }

    /// <summary>
    /// Verifies that a case-insensitive parse of two keys that differ only in case throws
    /// <see cref="TomlFormatException" />, the duplicate-key error, because the table they build sees one key twice,
    /// rather than keeping only one of them.
    /// </summary>
    [TestMethod]
    public void Parse_WhenCaseInsensitiveKeysCollide_ShouldThrowTomlFormatException()
    {
        byte[] toml = Encoding.UTF8.GetBytes("a = 1\nA = 2\n");

        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(toml, new TomlNodeOptions { PropertyNameCaseInsensitive = true });
        });
    }

    /// <summary>
    /// Verifies that a case-insensitive parse throws <see cref="TomlFormatException" /> at the second of two keys that
    /// differ only in case, rather than keeping one of their values: at the root, in a table, between table headers,
    /// for dotted keys and in an inline table.
    /// </summary>
    /// <param name="toml">The document, whose key <c>A</c> matches an earlier key when case is ignored.</param>
    /// <param name="line">The expected 1-based line of the second key.</param>
    [TestMethod]
    [DataRow("a = 1\nA = 2\n", 2, DisplayName = "at the root")]
    [DataRow("[t]\na = 1\nA = 2\n", 3, DisplayName = "in a table")]
    [DataRow("[a]\nx = 1\n[A]\ny = 2\n", 3, DisplayName = "between table headers")]
    [DataRow("a.x = 1\nA.y = 2\n", 2, DisplayName = "dotted keys")]
    [DataRow("t = { a = 1, A = 2 }\n", 1, DisplayName = "in an inline table")]
    public void Parse_WhenCaseInsensitiveKeysCollide_ShouldReportTheSecondKey(string toml, int line)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(toml);

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(utf8, new TomlNodeOptions { PropertyNameCaseInsensitive = true });
        });

        Assert.AreEqual(line, ex.LineNumber, "The line of the second key.");
        Assert.IsTrue(ex.Message.Contains("'A'", StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that a case-insensitive parse reports the collision where the second key starts, its first segment for
    /// a dotted key, rather than where its value starts: for keys, dotted keys and inline tables as for table headers
    /// and arrays of tables.
    /// </summary>
    /// <param name="toml">The document, whose key <c>A</c> matches an earlier key when case is ignored.</param>
    /// <param name="line">The expected 1-based line of the second key.</param>
    /// <param name="column">The expected 1-based column of the second key.</param>
    /// <param name="offset">The expected zero-based byte offset of the second key.</param>
    [TestMethod]
    [DataRow("a = 1\nA = 2\n", 2, 1, 6, DisplayName = "at the root")]
    [DataRow("[t]\na = 1\nA = 2\n", 3, 1, 10, DisplayName = "in a table")]
    [DataRow("[a]\nx = 1\n[A]\ny = 2\n", 3, 2, 11, DisplayName = "between table headers")]
    [DataRow("[a]\n[A.b]\n", 2, 2, 5, DisplayName = "under a dotted table header")]
    [DataRow("[[a]]\n[[A]]\n", 2, 3, 8, DisplayName = "between arrays of tables")]
    [DataRow("a.x = 1\nA.y = 2\n", 2, 1, 8, DisplayName = "dotted keys")]
    [DataRow("t = { a = 1, A = 2 }\n", 1, 14, 13, DisplayName = "in an inline table")]
    public void Parse_WhenCaseInsensitiveKeysCollide_ShouldReportWhereTheSecondKeyStarts(string toml, int line, int column, int offset)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(toml);

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(utf8, new TomlNodeOptions { PropertyNameCaseInsensitive = true });
        });

        Assert.AreEqual(line, ex.LineNumber, "The line of the second key.");
        Assert.AreEqual(column, ex.ColumnNumber, "The column of the second key.");
        Assert.AreEqual(offset, ex.Offset, "The offset of the second key.");
    }

    /// <summary>
    /// Verifies that a parse builds, for every valid v1.0.0 document of the toml-test corpus and for documents of every
    /// value kind and of keys that collide ignoring case, the tree that reading the document's token stream builds: the
    /// same kinds, values, names in order, parents and name comparison, or the same exception at the same position, with
    /// ordinal and with case-insensitive names.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenAnyDocumentIsParsed_ShouldBuildTheTreeTheTokenStreamBuilds()
    {
        string corpus = Path.Combine(AppContext.BaseDirectory, "TomlTestCorpus");
        var documents = new List<(string Name, byte[] Toml)>();
        foreach (string line in File.ReadLines(Path.Combine(corpus, "files-toml-1.0.0")))
        {
            if (line.StartsWith("valid/", StringComparison.Ordinal) && line.EndsWith(".toml", StringComparison.Ordinal))
                documents.Add((line, File.ReadAllBytes(Path.Combine(corpus, line))));
        }

        string[] extra =
        [
            "a = 1\nA = 2\n",
            "[t]\na = 1\nA = 2\n",
            "[a]\nx = 1\n[A]\ny = 2\n",
            "[a]\n[A.b]\n",
            "[[a]]\n[[A]]\n",
            "a.x = 1\nA.y = 2\n",
            "t = { a = 1, A = 2 }\n",
            "x = { b = 1, c = [{ d = 1, D = 2 }] }\n[y]\nB = 1\nb = 2\n",
            "s = 'x'\nb = \"e\\u00e9\\n\"\ni = -42\nf = 1.5e-3\nn = nan\nt = true\nodt = 1979-05-27T07:32:00.999999-07:00\nldt = 1979-05-27T07:32:00.5\nld = 1979-05-27\nlt = 07:32:00.25\n",
            "a = [[1, 2], [{ x = 1 }, { y = [true] }], []]\n[t.u]\nv = []\n[[aot]]\n[[aot]]\nz = {}\n",
            "\"k\\u00e9y\" = 1\n'lit' = 2\n\"a.b\" = 3\n\"\" = 4\n",
        ];
        foreach (string toml in extra)
            documents.Add((toml, Encoding.UTF8.GetBytes(toml)));

        foreach ((string name, byte[] toml) in documents)
        {
            foreach (bool caseInsensitive in (bool[])[false, true])
            {
                var options = new TomlNodeOptions { PropertyNameCaseInsensitive = caseInsensitive };
                string expected = DescribeOutcome(() => ReadThroughTheTokenStream(toml, options));
                string actual = DescribeOutcome(() => TomlNode.Parse(toml, options));

                Assert.AreEqual(expected, actual, $"{name}, case-insensitive {caseInsensitive}");
            }
        }
    }

    /// <summary>
    /// Builds a document's tree from the reader's token stream, as a parse built it before it read the rows directly.
    /// </summary>
    /// <param name="toml">The UTF-8 TOML bytes.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <returns>The root node.</returns>
    private static TomlNode ReadThroughTheTokenStream(byte[] toml, TomlNodeOptions options)
    {
        var reader = new TomlDocumentReader(toml, default, recordKeyOffsets: options.PropertyNameCaseInsensitive, pooled: false);
        Assert.IsTrue(reader.Read());
        return TomlNode.ReadFrom(ref reader, options);
    }

    /// <summary>
    /// Builds a tree and describes it, or describes the exception building it throws.
    /// </summary>
    /// <param name="build">The function that builds the tree.</param>
    /// <returns>The description of the tree, or of the exception: its type, message and position.</returns>
    private static string DescribeOutcome(Func<TomlNode?> build)
    {
        try
        {
            var text = new StringBuilder();
            DescribeNode(build(), null, text);
            return text.ToString();
        }
        catch (TomlFormatException ex)
        {
            return $"!{ex.GetType().Name}: {ex.Message} at {ex.LineNumber}:{ex.ColumnNumber}:{ex.Offset}";
        }
    }

    /// <summary>
    /// Describes a node exactly: its kind and value, or its members in order, each with whether its parent is the node
    /// that holds it and whether the table finds its name in upper case.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="parent">The node expected to hold it, or <see langword="null" /> for the root.</param>
    /// <param name="text">The description so far.</param>
    private static void DescribeNode(TomlNode? node, TomlNode? parent, StringBuilder text)
    {
        if (node is null)
        {
            text.Append("null");
            return;
        }

        text.Append(ReferenceEquals(node.Parent, parent) ? string.Empty : "(orphan)");
        switch (node)
        {
            case TomlObject table:
                text.Append('{');
                foreach (KeyValuePair<string, TomlNode?> member in table)
                {
                    text.Append(member.Key).Append(table.ContainsKey(member.Key.ToUpperInvariant()) ? "^" : string.Empty).Append('=');
                    DescribeNode(member.Value, table, text);
                    text.Append(';');
                }

                text.Append('}');
                break;

            case TomlArray array:
                text.Append('[');
                foreach (TomlNode? element in array)
                {
                    DescribeNode(element, array, text);
                    text.Append(',');
                }

                text.Append(']');
                break;

            default:
                TomlValue value = node.AsValue();
                text.Append(value.GetValueKind()).Append(':').Append(value.GetValueKind() switch
                {
                    TomlValueKind.String => value.GetValue<string>(),
                    TomlValueKind.Integer => value.GetValue<long>().ToString(CultureInfo.InvariantCulture),
                    TomlValueKind.Float => BitConverter.DoubleToInt64Bits(value.GetValue<double>()).ToString(CultureInfo.InvariantCulture),
                    TomlValueKind.Boolean => value.GetValue<bool>() ? "true" : "false",
                    TomlValueKind.OffsetDateTime => value.GetValue<DateTimeOffset>().Ticks.ToString(CultureInfo.InvariantCulture) + "/" + value.GetValue<DateTimeOffset>().Offset.Ticks.ToString(CultureInfo.InvariantCulture),
                    TomlValueKind.LocalDateTime => value.GetValue<DateTime>().Ticks.ToString(CultureInfo.InvariantCulture) + "/" + value.GetValue<DateTime>().Kind.ToString(),
                    TomlValueKind.LocalDate => value.GetValue<DateOnly>().DayNumber.ToString(CultureInfo.InvariantCulture),
                    _ => value.GetValue<TimeOnly>().Ticks.ToString(CultureInfo.InvariantCulture),
                });
                break;
        }
    }

    /// <summary>
    /// Verifies that the default, case-sensitive parse keeps two keys that differ only in case as two entries, as TOML
    /// requires.
    /// </summary>
    [TestMethod]
    public void Parse_WhenKeysDifferOnlyInCase_ShouldKeepBothKeys()
    {
        byte[] toml = Encoding.UTF8.GetBytes("a = 1\nA = 2\n");

        TomlObject root = TomlNode.Parse(toml)!.AsObject();

        CollectionAssert.AreEqual(new[] { "a", "A" }, root.Select(pair => pair.Key).ToArray());
    }
}
