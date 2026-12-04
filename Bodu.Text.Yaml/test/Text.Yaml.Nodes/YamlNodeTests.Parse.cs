// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlNodeTests.Parse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Nodes;

/// <summary>
/// Verifies <see cref="YamlNode.Parse(string)" />, which builds the tree from the parsed rows: keys a document repeats
/// share one string, aliases and merge keys are expanded, and the containers built behave as containers built in code.
/// </summary>
public partial class YamlNodeTests
{
    /// <summary>
    /// Verifies that a key that every mapping of a sequence repeats, in any spelling, is held by one string in every
    /// mapping of the tree.
    /// </summary>
    [TestMethod]
    public void Parse_WhenMappingsRepeatAKey_ShouldShareOneStringForIt()
    {
        YamlArray rows = YamlNode.Parse("- {name: a, \"id\": 1}\n- name: b\n  id: 2\n- {'name': c, id: 3}\n")!.AsArray();

        string[] names = [.. rows.Select(row => row!.AsObject().Keys[0])];
        string[] ids = [.. rows.Select(row => row!.AsObject().Keys[1])];

        Assert.AreSame(names[0], names[1]);
        Assert.AreSame(names[0], names[2]);
        Assert.AreSame(ids[0], ids[1]);
        Assert.AreSame(ids[0], ids[2]);
    }

    /// <summary>
    /// Verifies that aliases expand to copies of their anchored nodes and merge keys to the merged entries, each copy a
    /// node of its own.
    /// </summary>
    [TestMethod]
    public void Parse_WhenTheDocumentHasAliasesAndMergeKeys_ShouldExpandThem()
    {
        YamlObject root = YamlNode.Parse("base: &b {x: 1, y: [2, 3]}\ncopy: *b\nmerged:\n  <<: *b\n  y: own\n")!.AsObject();

        Assert.AreEqual("base:\n  x: 1\n  \"y\":\n    - 2\n    - 3\ncopy:\n  x: 1\n  \"y\":\n    - 2\n    - 3\nmerged:\n  \"y\": own\n  x: 1\n", root.ToYamlString());
        Assert.AreNotSame(root["base"], root["copy"]);
    }

    /// <summary>
    /// Verifies that a parsed mapping and sequence accept the edits a container built in code accepts, keeping the
    /// order of their entries.
    /// </summary>
    [TestMethod]
    public void Parse_WhenTheParsedContainersAreEdited_ShouldBehaveAsBuiltContainers()
    {
        YamlObject root = YamlNode.Parse("a: 1\nb: [x, y]\nc: 3\n")!.AsObject();
        YamlArray b = root["b"]!.AsArray();

        root["d"] = YamlValue.Create("new");
        root["a"] = YamlValue.Create(10L);
        Assert.IsTrue(root.Remove("c"));
        root.Add("e", null);
        b.Insert(0, YamlValue.Create("w"));
        b.RemoveAt(2);
        b.Add(YamlValue.Create(true));

        Assert.AreEqual("a: 10\nb:\n  - w\n  - x\n  - true\nd: new\ne: null\n", root.ToYamlString());
        Assert.IsTrue(root.ContainsKey("d"));
        Assert.IsFalse(root.ContainsKey("c"));
    }

    /// <summary>
    /// Verifies that a scalar of every kind parses into a value of its kind, read back as the document wrote it.
    /// </summary>
    [TestMethod]
    public void Parse_WhenScalarsOfEveryKind_ShouldBuildTypedValues()
    {
        YamlArray items = YamlNode.Parse("- \"t\\te\"\n- -12\n- 0x1F\n- 2.5e3\n- .inf\n- false\n- ~\n- |\n  block\n")!.AsArray();

        object?[] values = [.. items.Select(item => item?.AsValue().GetValue<object>())];

        CollectionAssert.AreEqual(new object?[] { "t\te", -12L, 31L, 2500.0, double.PositiveInfinity, false, null, "block\n" }, values);
    }

    /// <summary>
    /// Verifies that a colon followed by a line break, the end of the input or a space in a plain value, a value
    /// indicator that cannot continue the value, is rejected with <see cref="YamlFormatException" /> at the colon, on
    /// the value's first line and on a continuation line alike.
    /// </summary>
    /// <param name="yaml">A document whose plain value holds a value indicator.</param>
    /// <param name="line">The line of the colon.</param>
    /// <param name="column">The column of the colon.</param>
    /// <param name="offset">The byte offset of the colon.</param>
    [TestMethod]
    [DataRow("a: b:\n", 1, 5, 4, DisplayName = "a colon before a line feed")]
    [DataRow("a: b:", 1, 5, 4, DisplayName = "a colon at the end of the input")]
    [DataRow("a: b:\r\n", 1, 5, 4, DisplayName = "a colon before a carriage return and line feed")]
    [DataRow("a: b: \n", 1, 5, 4, DisplayName = "a colon before a space")]
    [DataRow("a: b: c\n", 1, 5, 4, DisplayName = "a colon before a space and more text")]
    [DataRow("a: b\n  c:\n", 2, 4, 8, DisplayName = "a colon that ends a continuation line")]
    public void Parse_WhenAPlainValueHoldsAValueIndicator_ShouldThrowYamlFormatExceptionAtTheIndicator(string yaml, int line, int column, int offset)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            _ = YamlNode.Parse(yaml);
        });

        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(column, ex.ColumnNumber, "ColumnNumber");
        Assert.AreEqual(offset, ex.Offset, "Offset");
    }
}
