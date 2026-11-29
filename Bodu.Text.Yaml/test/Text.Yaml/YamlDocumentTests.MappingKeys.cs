// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.MappingKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the mapping key contracts: a scalar key is named by its text as written in every key form (implicit block
/// keys, flow mapping keys, explicit keys and flow-sequence pairs), whatever value the schema resolves the text to and
/// however often the document repeats it, an implicit key holds at most 1024 characters, and a key that is not a scalar
/// is rejected where it begins.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>The keys of the YAML 1.2 key-naming documents, each named by its text, as JSON.</summary>
    private const string CoreSchemaKeysJson = """{"0x10":"a","1.0":"b","True":"c","~":"d","1e3":"e"}""";

    /// <summary>The pairs of the YAML 1.2 key-naming flow sequence, each key named by its text, as JSON.</summary>
    private const string CoreSchemaPairsJson = """[{"0x10":"a"},{"1.0":"b"},{"True":"c"},{"~":"d"},{"1e3":"e"}]""";

    /// <summary>The keys of the YAML 1.1 key-naming documents, each named by its text, as JSON.</summary>
    private const string Yaml11KeysJson = """{"y":"a","on":"b","010":"c","0b11":"d","1_000":"e"}""";

    /// <summary>The mappings of the repeated-key documents, whose keys are spelled differently in each mapping, as JSON.</summary>
    private const string RepeatedKeysJson =
        """[{"name":1,"quoted key":2,"single":3,"":4},{"name":5,"quoted key":6,"single":7,"":8},{"name":9,"quoted key":10,"single":11,"":12}]""";

    /// <summary>
    /// Verifies that a plain key whose text resolves to an integer, a float, a boolean or null is named by its text in
    /// every key form, as an implicit block key is, under both schemas.
    /// </summary>
    /// <param name="yaml">A document whose keys resolve to values other than strings.</param>
    /// <param name="version">The specification version the document is read under.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow(
        "0x10: a\n1.0: b\nTrue: c\n~: d\n1e3: e\n",
        YamlSpecVersion.V1_2,
        CoreSchemaKeysJson,
        DisplayName = "block keys")]
    [DataRow(
        "{ 0x10: a, 1.0: b, True: c, ~: d, 1e3: e }",
        YamlSpecVersion.V1_2,
        CoreSchemaKeysJson,
        DisplayName = "flow keys")]
    [DataRow(
        "{ ? 0x10 : a, ? 1.0 : b, ? True : c, ? ~ : d, ? 1e3 : e }",
        YamlSpecVersion.V1_2,
        CoreSchemaKeysJson,
        DisplayName = "explicit flow keys")]
    [DataRow(
        "? 0x10\n: a\n? 1.0\n: b\n? True\n: c\n? ~\n: d\n? 1e3\n: e\n",
        YamlSpecVersion.V1_2,
        CoreSchemaKeysJson,
        DisplayName = "explicit block keys")]
    [DataRow(
        "[ 0x10: a, 1.0: b, True: c, ~: d, 1e3: e ]",
        YamlSpecVersion.V1_2,
        CoreSchemaPairsJson,
        DisplayName = "flow sequence pairs")]
    [DataRow(
        "y: a\non: b\n010: c\n0b11: d\n1_000: e\n",
        YamlSpecVersion.V1_1,
        Yaml11KeysJson,
        DisplayName = "YAML 1.1 block keys")]
    [DataRow(
        "{ y: a, on: b, 010: c, 0b11: d, 1_000: e }",
        YamlSpecVersion.V1_1,
        Yaml11KeysJson,
        DisplayName = "YAML 1.1 flow keys")]
    [DataRow(
        "? y\n: a\n? on\n: b\n? 010\n: c\n? 0b11\n: d\n? 1_000\n: e\n",
        YamlSpecVersion.V1_1,
        Yaml11KeysJson,
        DisplayName = "YAML 1.1 explicit block keys")]
    public void Parse_WhenKeyResolvesToValue_ShouldNameKeyByText(string yaml, YamlSpecVersion version, string expected)
    {
        using var document = YamlDocument.Parse(yaml, new YamlDocumentOptions { SpecVersion = version });

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that keys spelled differently are distinct even when they resolve to the same value, so a flow or
    /// explicit key never collides with a key it does not spell.
    /// </summary>
    /// <param name="yaml">A document whose keys resolve to the same value.</param>
    /// <param name="version">The specification version the document is read under.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("{ x: 1, y: 2 }", YamlSpecVersion.V1_1, """{"x":1,"y":2}""", DisplayName = "y beside x, YAML 1.1")]
    [DataRow("{ y: 2, yes: 3 }", YamlSpecVersion.V1_1, """{"y":2,"yes":3}""", DisplayName = "y beside yes, YAML 1.1")]
    [DataRow("? y\n: 2\n? yes\n: 3\n", YamlSpecVersion.V1_1, """{"y":2,"yes":3}""", DisplayName = "explicit y, yes")]
    [DataRow("{ 0x10: a, 16: b }", YamlSpecVersion.V1_2, """{"0x10":"a","16":"b"}""", DisplayName = "0x10 beside 16")]
    [DataRow("{ 1.0: a, 1: b }", YamlSpecVersion.V1_2, """{"1.0":"a","1":"b"}""", DisplayName = "1.0 beside 1")]
    [DataRow("{ ~: a, null: b }", YamlSpecVersion.V1_2, """{"~":"a","null":"b"}""", DisplayName = "~ beside null")]
    public void Parse_WhenKeysResolveAlike_ShouldStayDistinct(string yaml, YamlSpecVersion version, string expected)
    {
        using var document = YamlDocument.Parse(yaml, new YamlDocumentOptions { SpecVersion = version });

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that mappings that spell the same keys differently, plain, quoted and escaped, in every key form, name
    /// their values by the keys' text in every mapping.
    /// </summary>
    /// <param name="yaml">A sequence of mappings whose keys repeat in different spellings.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow(
        "- name: 1\n  \"quoted key\": 2\n  'single': 3\n  \"\": 4\n"
            + "- \"name\": 5\n  'quoted key': 6\n  single: 7\n  '': 8\n"
            + "- 'name': 9\n  \"quoted\\x20key\": 10\n  \"\\u0073ingle\": 11\n  \"\": 12\n",
        RepeatedKeysJson,
        DisplayName = "block keys")]
    [DataRow(
        "- {name: 1, \"quoted key\": 2, 'single': 3, \"\": 4}\n"
            + "- {\"name\": 5, 'quoted key': 6, single: 7, '': 8}\n"
            + "- {'name': 9, \"quoted\\x20key\": 10, \"\\u0073ingle\": 11, \"\": 12}\n",
        RepeatedKeysJson,
        DisplayName = "flow keys")]
    [DataRow(
        "- ? name\n  : 1\n  ? \"quoted key\"\n  : 2\n  ? 'single'\n  : 3\n  ? \"\"\n  : 4\n"
            + "- ? \"name\"\n  : 5\n  ? 'quoted key'\n  : 6\n  ? single\n  : 7\n  ? ''\n  : 8\n"
            + "- {? 'name' : 9, ? \"quoted\\x20key\" : 10, ? \"\\u0073ingle\" : 11, ? \"\" : 12}\n",
        RepeatedKeysJson,
        DisplayName = "explicit keys")]
    [DataRow(
        "- [name: 1, \"quoted key\": 2]\n- ['name': 3, quoted key: 4]\n- [\"n\\x61me\": 5, 'quoted key': 6]\n",
        """[[{"name":1},{"quoted key":2}],[{"name":3},{"quoted key":4}],[{"name":5},{"quoted key":6}]]""",
        DisplayName = "flow-sequence pairs")]
    [DataRow(
        "- {1: a, 0x10: b, true: c, ~: d}\n- {1: e, 0x10: f, true: g, ~: h}\n- 1: i\n  0x10: j\n  true: k\n  ~: l\n",
        """[{"1":"a","0x10":"b","true":"c","~":"d"},{"1":"e","0x10":"f","true":"g","~":"h"},{"1":"i","0x10":"j","true":"k","~":"l"}]""",
        DisplayName = "keys that resolve to other values")]
    [DataRow(
        "- \u00E9t\u00E9: 1\n- \"\\u00e9t\\u00e9\": 2\n- '\u00E9t\u00E9': 3\n- {\u00E9t\u00E9: 4}\n- {\"\u00E9t\u00E9\": 5}\n",
        """[{"\u00E9t\u00E9":1},{"\u00E9t\u00E9":2},{"\u00E9t\u00E9":3},{"\u00E9t\u00E9":4},{"\u00E9t\u00E9":5}]""",
        DisplayName = "multi-byte keys")]
    public void Parse_WhenMappingsRepeatKeysInEverySpelling_ShouldNameEachValueByTheKeyText(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a quoted block key that holds an escaped quote, a doubled single quote or an escaped backslash
    /// begins a mapping, wherever the mapping stands, and names its value by the decoded text.
    /// </summary>
    /// <param name="yaml">A document whose block mapping has one quoted key, valued <c>1</c>.</param>
    /// <param name="key">The decoded key.</param>
    [TestMethod]
    [DataRow("'it''s': 1\n", "it's", DisplayName = "a doubled single quote")]
    [DataRow("'a''': 1\n", "a'", DisplayName = "a doubled single quote that ends the key")]
    [DataRow("'''': 1\n", "'", DisplayName = "a doubled single quote alone")]
    [DataRow("\"say \\\"hi\\\"\": 1\n", "say \"hi\"", DisplayName = "escaped double quotes")]
    [DataRow("\"a\\\\\": 1\n", "a\\", DisplayName = "an escaped backslash that ends the key")]
    [DataRow("- 'it''s': 1\n", "it's", DisplayName = "a compact mapping in a sequence")]
    [DataRow("x:\n  \"a\\\"b\": 1\n", "a\"b", DisplayName = "a nested mapping")]
    public void Parse_WhenAQuotedBlockKeyHoldsAnEscapedQuote_ShouldReadTheMapping(string yaml, string key)
    {
        using var document = YamlDocument.Parse(yaml);

        YamlElement mapping = document.RootElement;
        if (mapping.ValueKind == YamlValueKind.Sequence)
            mapping = mapping[0];
        else if (mapping.TryGetProperty("x", out YamlElement nested))
            mapping = nested;

        Assert.AreEqual(1, mapping.EnumerateMapping().Count());
        Assert.AreEqual(1L, mapping.GetProperty(key).GetInt64());
    }

    /// <summary>
    /// Verifies that a block mapping that repeats a key an earlier mapping also uses, spelled another way, is rejected as
    /// a duplicate key where the repeated key begins.
    /// </summary>
    /// <param name="spelling">The second spelling of the key <c>name</c>.</param>
    [TestMethod]
    [DataRow("name", DisplayName = "plain")]
    [DataRow("\"name\"", DisplayName = "double-quoted")]
    [DataRow("'name'", DisplayName = "single-quoted")]
    [DataRow("\"n\\x61me\"", DisplayName = "escaped")]
    public void Parse_WhenMappingRepeatsAKeyInAnotherSpelling_ShouldThrowYamlFormatException(string spelling)
    {
        string yaml = "- name: 1\n- name: 1\n  " + spelling + ": 2\n";

        YamlFormatException ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(YamlResourceStrings.Format_Invalid_YamlDuplicateKey, ex.Message);
        Assert.AreEqual(3, ex.LineNumber);
        Assert.AreEqual(3, ex.ColumnNumber);
        Assert.AreEqual(22, ex.Offset);
    }

    /// <summary>
    /// Verifies that a flow mapping that repeats a key an earlier mapping also uses, spelled another way, is rejected as
    /// a duplicate key where the repeated key begins.
    /// </summary>
    /// <param name="spelling">The second spelling of the key <c>name</c>.</param>
    [TestMethod]
    [DataRow("name", DisplayName = "plain")]
    [DataRow("\"name\"", DisplayName = "double-quoted")]
    [DataRow("'name'", DisplayName = "single-quoted")]
    [DataRow("\"n\\x61me\"", DisplayName = "escaped")]
    public void Parse_WhenFlowMappingRepeatsAKeyInAnotherSpelling_ShouldThrowYamlFormatException(string spelling)
    {
        string yaml = "- {name: 1}\n- {name: 1, " + spelling + ": 2}\n";

        YamlFormatException ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(YamlResourceStrings.Format_Invalid_YamlDuplicateKey, ex.Message);
        Assert.AreEqual(2, ex.LineNumber);
        Assert.AreEqual(13, ex.ColumnNumber);
        Assert.AreEqual(24, ex.Offset);
    }

    /// <summary>
    /// Verifies that a mapping that repeats one of its keys, in another spelling, is rejected where the repeated key
    /// begins, whether it holds fewer entries than the parser compares a new key with one by one, as many, or more, so
    /// that its keys are indexed, and whichever of its keys it repeats.
    /// </summary>
    /// <param name="keys">The number of distinct keys before the repeat.</param>
    /// <param name="repeated">The key the mapping repeats.</param>
    /// <param name="flow">Whether the mapping is a flow mapping rather than a block mapping.</param>
    [TestMethod]
    [DataRow(1, 0, false)]
    [DataRow(12, 0, false)]
    [DataRow(12, 11, false)]
    [DataRow(13, 0, false)]
    [DataRow(13, 12, false)]
    [DataRow(14, 13, false)]
    [DataRow(100, 0, false)]
    [DataRow(100, 57, false)]
    [DataRow(100, 99, false)]
    [DataRow(12, 11, true)]
    [DataRow(13, 12, true)]
    [DataRow(100, 57, true)]
    public void Parse_WhenAMappingOnEitherSideOfTheScanLimitRepeatsAKey_ShouldThrowYamlFormatException(int keys, int repeated, bool flow)
    {
        var yaml = new StringBuilder(flow ? "{" : string.Empty);
        for (int i = 0; i < keys; i++)
            yaml.Append(KeyEntry("k" + i, i.ToString(CultureInfo.InvariantCulture), flow));

        // The repeat spells its key with an escape, so that it is compared with the keys read as written by its decoded
        // text.
        int offset = yaml.Length;
        yaml.Append(KeyEntry("\"\\x6B" + repeated + "\"", "dup", flow)).Append(flow ? "}\n" : string.Empty);

        YamlFormatException ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml.ToString());
        });

        Assert.AreEqual(YamlResourceStrings.Format_Invalid_YamlDuplicateKey, ex.Message);
        Assert.AreEqual(offset, ex.Offset);
    }

    /// <summary>
    /// Verifies that under the use-first and use-last policies a mapping on either side of the scan limit that repeats a
    /// key keeps the first value, or the last, which moves the key to the end, as a mapping of any size does.
    /// </summary>
    /// <param name="keys">The number of distinct keys before the repeat.</param>
    /// <param name="repeated">The key the mapping repeats.</param>
    /// <param name="behavior">The duplicate-key policy.</param>
    [TestMethod]
    [DataRow(12, 3, YamlDuplicateKeyBehavior.UseFirst)]
    [DataRow(13, 3, YamlDuplicateKeyBehavior.UseFirst)]
    [DataRow(40, 39, YamlDuplicateKeyBehavior.UseFirst)]
    [DataRow(12, 3, YamlDuplicateKeyBehavior.UseLast)]
    [DataRow(13, 12, YamlDuplicateKeyBehavior.UseLast)]
    [DataRow(40, 0, YamlDuplicateKeyBehavior.UseLast)]
    public void Parse_WhenAMappingOnEitherSideOfTheScanLimitRepeatsAKeyUnderAPolicy_ShouldKeepThePolicysValue(int keys, int repeated, YamlDuplicateKeyBehavior behavior)
    {
        var yaml = new StringBuilder();
        var expected = new List<string>();
        for (int i = 0; i < keys; i++)
        {
            yaml.Append(KeyEntry("k" + i, "v" + i, flow: false));
            expected.Add("k" + i + "=v" + i);
        }

        // A second repeat after the first shows that the index keeps naming the entry the policy kept.
        yaml.Append(KeyEntry("k" + repeated, "first-dup", flow: false)).Append(KeyEntry("\"k" + repeated + "\"", "second-dup", flow: false));
        if (behavior == YamlDuplicateKeyBehavior.UseLast)
        {
            expected.Remove("k" + repeated + "=v" + repeated);
            expected.Add("k" + repeated + "=second-dup");
        }

        using var document = YamlDocument.Parse(yaml.ToString(), new YamlDocumentOptions { DuplicateKeyBehavior = behavior });
        var actual = document.RootElement.EnumerateMapping().Select(p => p.Name + "=" + p.Value.GetString()).ToList();

        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// Verifies that a mapping too large to scan, which merges another such mapping, keeps its own entries and takes the
    /// merged mapping's other keys after them, as a mapping of any size does.
    /// </summary>
    [TestMethod]
    public void Parse_WhenALargeMappingMergesALargeMapping_ShouldKeepItsOwnKeys()
    {
        var yaml = new StringBuilder("base: &b\n");
        for (int i = 0; i < 20; i++)
            yaml.Append("  k").Append(i).Append(": b").Append(i).Append('\n');

        yaml.Append("merged:\n  <<: *b\n");
        var expected = new List<string>();
        for (int i = 0; i < 20; i += 3)
        {
            yaml.Append("  k").Append(i).Append(": own").Append(i).Append('\n');
            expected.Add("k" + i + "=own" + i);
        }

        for (int i = 0; i < 10; i++)
        {
            yaml.Append("  x").Append(i).Append(": own").Append('\n');
            expected.Add("x" + i + "=own");
        }

        for (int i = 0; i < 20; i++)
        {
            if (i % 3 != 0)
                expected.Add("k" + i + "=b" + i);
        }

        using var document = YamlDocument.Parse(yaml.ToString());
        var actual = document.RootElement.GetProperty("merged").EnumerateMapping().Select(p => p.Name + "=" + p.Value.GetString()).ToList();

        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// Formats one entry of a block or flow mapping.
    /// </summary>
    /// <param name="key">The key as the document writes it.</param>
    /// <param name="value">The value as the document writes it.</param>
    /// <param name="flow">Whether the entry belongs to a flow mapping.</param>
    /// <returns>The entry's text, with its separator.</returns>
    private static string KeyEntry(string key, string value, bool flow) =>
        flow ? key + ": " + value + ", " : key + ": " + value + "\n";

    /// <summary>
    /// Verifies that a document with more distinct keys than the parse's key cache holds, followed by mappings that
    /// repeat some of them, names every value by its own key.
    /// </summary>
    [TestMethod]
    public void Parse_WhenKeysOutnumberTheKeyCache_ShouldNameEveryValueByItsKey()
    {
        int count = (2 * KeyStringCache.MaxEntries) + 1;
        var yaml = new StringBuilder("wide:\n");
        for (int i = 0; i < count; i++)
            yaml.Append("  k").Append(i).Append(": ").Append(i).Append('\n');

        yaml.Append("rows:\n");
        for (int i = 0; i < 3; i++)
            yaml.Append("  - {k0: 0, k").Append(count - 1).Append(": 1}\n");

        using var document = YamlDocument.Parse(yaml.ToString());
        var names = new List<string>();
        foreach (YamlProperty property in document.RootElement.GetProperty("wide").EnumerateMapping())
            names.Add(property.Name);

        Assert.HasCount(count, names);
        for (int i = 0; i < count; i++)
            Assert.AreEqual("k" + i, names[i]);

        Assert.AreEqual("{\"k0\":0,\"k" + (count - 1) + "\":1}", ToJson(document.RootElement.GetProperty("rows")[2]));
    }

    /// <summary>
    /// Verifies that an implicit key of 1024 characters, counted with its node properties, its quotes and the spaces
    /// before its value indicator, is read, in a block mapping and in a flow-sequence pair alike.
    /// </summary>
    /// <param name="template">The document, in which <c>{0}</c> stands for the key's run of characters.</param>
    /// <param name="unit">The character the run repeats.</param>
    /// <param name="count">The number of characters in the run.</param>
    [TestMethod]
    [DataRow("{0}: v\n", "x", 1024, DisplayName = "a plain key")]
    [DataRow("\"{0}\": v\n", "x", 1022, DisplayName = "a quoted key, with its quotes")]
    [DataRow("{0} : v\n", "x", 1023, DisplayName = "a plain key, with a space before its indicator")]
    [DataRow("a: 1\n{0}: v\n", "x", 1024, DisplayName = "a later key")]
    [DataRow("- {0}: v\n", "x", 1024, DisplayName = "a compact mapping key")]
    [DataRow("&a {0}: v\n", "x", 1021, DisplayName = "an anchored key, with its anchor")]
    [DataRow("[ {0}: v ]", "x", 1024, DisplayName = "a flow-sequence pair key")]
    [DataRow("{0}: v\n", "\u00E9", 1024, DisplayName = "two-byte characters")]
    [DataRow("{0}: v\n", "\uD83D\uDE00", 1024, DisplayName = "characters outside the Basic Multilingual Plane")]
    public void Parse_WhenImplicitKeyHas1024Characters_ShouldReadIt(string template, string unit, int count)
    {
        string key = string.Concat(Enumerable.Repeat(unit, count));
        using var document = YamlDocument.Parse(template.Replace("{0}", key, StringComparison.Ordinal));

        YamlElement mapping = document.RootElement.ValueKind == YamlValueKind.Sequence
            ? document.RootElement[0]
            : document.RootElement;
        Assert.AreEqual("v", mapping.GetProperty(key).GetString());
    }

    /// <summary>
    /// Verifies that an implicit key longer than 1024 characters, counted with its node properties, its quotes and the
    /// spaces before its value indicator, is rejected, in a block mapping and in a flow-sequence pair alike.
    /// </summary>
    /// <param name="template">The document, in which <c>{0}</c> stands for the key's run of characters.</param>
    /// <param name="unit">The character the run repeats.</param>
    /// <param name="count">The number of characters in the run.</param>
    [TestMethod]
    [DataRow("{0}: v\n", "x", 1025, DisplayName = "a plain key")]
    [DataRow("\"{0}\": v\n", "x", 1023, DisplayName = "a quoted key, with its quotes")]
    [DataRow("{0} : v\n", "x", 1024, DisplayName = "a plain key, with a space before its indicator")]
    [DataRow("a: 1\n{0}: v\n", "x", 1025, DisplayName = "a later key")]
    [DataRow("- {0}: v\n", "x", 1025, DisplayName = "a compact mapping key")]
    [DataRow("&a {0}: v\n", "x", 1022, DisplayName = "an anchored key, with its anchor")]
    [DataRow("[ {0}: v ]", "x", 1025, DisplayName = "a flow-sequence pair key")]
    [DataRow("{0}: v\n", "\u00E9", 1025, DisplayName = "two-byte characters")]
    [DataRow("{0}: v\n", "\uD83D\uDE00", 1025, DisplayName = "characters outside the Basic Multilingual Plane")]
    public void Parse_WhenImplicitKeyExceeds1024Characters_ShouldThrowYamlFormatException(
        string template,
        string unit,
        int count)
    {
        string key = string.Concat(Enumerable.Repeat(unit, count));

        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(template.Replace("{0}", key, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// Verifies that a sequence, mapping, or alias used as a flow mapping key, a flow-pair key or an explicit key is
    /// rejected with the complex-key message where the key begins, at its first node property when it has one, with its
    /// line, column and offset, rather than after the key.
    /// </summary>
    /// <param name="yaml">A document with a key that is not a scalar.</param>
    /// <param name="line">The line on which the key begins.</param>
    /// <param name="column">The column at which the key begins.</param>
    /// <param name="offset">The byte offset at which the key begins.</param>
    [TestMethod]
    [DataRow("a: &k key\nb: {*k : v}\n", 2, 5, 14, DisplayName = "an alias as a flow mapping key")]
    [DataRow("a: &k key\nb: {\"q\" : v, *k : w}\n", 2, 14, 23, DisplayName = "an alias as a later flow mapping key")]
    [DataRow("{[1] : v}\n", 1, 2, 1, DisplayName = "a flow sequence as a flow mapping key")]
    [DataRow("a: &k key\n? *k\n: v\n", 2, 3, 12, DisplayName = "an alias as an explicit key")]
    [DataRow("a: &k key\nb: [*k : v]\n", 2, 5, 14, DisplayName = "an alias as a flow-pair key")]
    [DataRow("a: &k key\nb: {? *k : v}\n", 2, 7, 16, DisplayName = "an alias as an explicit flow mapping key")]
    [DataRow("{&a [1] : v}\n", 1, 2, 1, DisplayName = "an anchored flow sequence as a flow mapping key")]
    [DataRow("[&a {x: 1} : v]\n", 1, 2, 1, DisplayName = "an anchored flow mapping as a flow-pair key")]
    [DataRow("? &a [1]\n: v\n", 1, 3, 2, DisplayName = "an anchored flow sequence as an explicit key")]
    [DataRow("?\n  &a [1]\n: v\n", 2, 3, 4, DisplayName = "an explicit key on the line after its indicator")]
    public void Parse_WhenKeyIsNotScalar_ShouldReportComplexKeyWhereKeyBegins(string yaml, int line, int column, int offset)
    {
        YamlFormatException ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(YamlResourceStrings.Format_Invalid_YamlComplexKeyUnsupported, ex.Message);
        Assert.AreEqual(line, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(offset, ex.Offset);
    }
}
