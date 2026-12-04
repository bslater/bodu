// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.IsPlainUntaggedScalar.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="Utf8YamlReader.IsPlainUntaggedScalar" />, which tells a converter whether the current scalar
/// was written plain and without a tag, as a number the core schema did not resolve must be.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Verifies that only a plain scalar without a tag, anchored or not, is reported as a plain untagged scalar, and
    /// that a tagged, quoted or block scalar, and a collection, are not.
    /// </summary>
    [TestMethod]
    public void IsPlainUntaggedScalar_WhenOnEachKindOfNode_ShouldReportOnlyPlainScalarsWithoutATag()
    {
        const string Yaml = "- !!str 1\n- 1\n- '1'\n- !!int 2\n- &a 3\n- *a\n- \"4\"\n- ! 5\n- |\n  6\n- null\n- !!null null\n- [7]\n";

        CollectionAssert.AreEqual(
            new[]
            {
                "StartSequence:False", "String:False", "Integer:True", "String:False", "Integer:False", "Integer:True",
                "Integer:True", "String:False", "String:False", "String:False", "Null:True", "Null:False",
                "StartSequence:False", "Integer:True", "EndSequence:False", "EndSequence:False",
            },
            ReadUntaggedFlags(Yaml));
    }

    /// <summary>
    /// Verifies that each of many tagged scalars, and each untagged scalar among them, is reported by its own tag,
    /// however many nodes carry a tag.
    /// </summary>
    /// <param name="count">The number of tagged scalars, each followed by an untagged one.</param>
    [TestMethod]
    [DataRow(1, DisplayName = "one tagged scalar")]
    [DataRow(40, DisplayName = "more tagged scalars than a first table holds")]
    public void IsPlainUntaggedScalar_WhenManyScalarsCarryTags_ShouldReportEachByItsOwnTag(int count)
    {
        var yaml = new StringBuilder();
        var expected = new List<string> { "StartSequence:False" };
        for (int i = 0; i < count; i++)
        {
            yaml.Append("- !!int 1\n- 2\n");
            expected.Add("Integer:False");
            expected.Add("Integer:True");
        }

        expected.Add("EndSequence:False");

        CollectionAssert.AreEqual(expected, ReadUntaggedFlags(yaml.ToString()));
    }

    /// <summary>
    /// Reads a document through a reader and reports, for every token, its type and whether the reader reported the
    /// current node a plain untagged scalar.
    /// </summary>
    /// <param name="yaml">The YAML text.</param>
    /// <returns>One <c>TokenType:Flag</c> entry per token.</returns>
    private static List<string> ReadUntaggedFlags(string yaml)
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(yaml));
        var flags = new List<string>();
        while (reader.Read())
            flags.Add(reader.TokenType + ":" + reader.IsPlainUntaggedScalar);

        return flags;
    }
}
