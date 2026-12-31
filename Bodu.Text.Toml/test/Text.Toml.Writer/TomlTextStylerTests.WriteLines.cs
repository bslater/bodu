// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTextStylerTests.WriteLines.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Writer;

public sealed partial class TomlTextStylerTests
{
    /// <summary>
    /// Gets lines the writer gives, with their text when integers are hexadecimal and strings multi-line literals.
    /// </summary>
    /// <value>One row per kind of line.</value>
    public static IEnumerable<object[]> LineRows =>
    [
        [new ValidKat<string, string>("integer", "a = 255\n", "a = 0xFF\n")],
        [new ValidKat<string, string>("integer with a comment", "a = 16 # 16 \"b\"\n", "a = 0x10 # 16 \"b\"\n")],
        [new ValidKat<string, string>("integer in another base already", "a = 0o17\n", "a = 0o17\n")],
        [new ValidKat<string, string>("values that are not integers", "a = 1.5\nb = 1e21\nc = 1979-05-27\nd = 07:32:00\ne = true\nf = inf\n", "a = 1.5\nb = 1e21\nc = 1979-05-27\nd = 07:32:00\ne = true\nf = inf\n")],
        [new ValidKat<string, string>("string", "a = \"x\\ny\"\n", "a = '''\nx\ny'''\n")],
        [new ValidKat<string, string>("string with a comment", "a = \"x\" # \"y\"\n", "a = '''\nx''' # \"y\"\n")],
        [new ValidKat<string, string>("string in another form already", "a = 'x'\nb = 16\n", "a = 'x'\nb = 0x10\n")],
        [new ValidKat<string, string>("multi-line string", "a = \"\"\"\nb = 16\n\\\"\\\\\"\"\"\nc = 16\n", "a = \"\"\"\nb = 16\n\\\"\\\\\"\"\"\nc = 0x10\n")],
        [new ValidKat<string, string>("multi-line string that ends in a quotation mark", "a = \"\"\"\nx\\\"\"\"\" # 1\nc = 16\n", "a = \"\"\"\nx\\\"\"\"\" # 1\nc = 0x10\n")],
        [new ValidKat<string, string>("multi-line literal string", "a = '''\nb = 16\n\\''' # 16\nc = 16\n", "a = '''\nb = 16\n\\''' # 16\nc = 0x10\n")],
        [new ValidKat<string, string>("comment that ends as a multi-line string opens", "a = 16 # b = \"\"\"\nc = 16\n", "a = 0x10 # b = \"\"\"\nc = 0x10\n")],
        [new ValidKat<string, string>("keys", "\"1 = 16\" = 16\n16 = 16\n\"a\\\"b\" = \"16\"\n", "\"1 = 16\" = 0x10\n16 = 0x10\n\"a\\\"b\" = '''\n16'''\n")],
        [new ValidKat<string, string>("array", "a = [16, \"x\", [17]]\n", "a = [0x10, 'x', [0x11]]\n")],
        [new ValidKat<string, string>("inline table", "a = { 16 = 16, \"17\" = \"17\", b = {} }\n", "a = { 16 = 0x10, \"17\" = '17', b = {} }\n")],
        [new ValidKat<string, string>("array of several lines", "a = [\n    # 16\n    16, # 16\n    { b = \"x\" },\n]\n", "a = [\n    # 16\n    0x10, # 16\n    { b = 'x' },\n]\n")],
        [new ValidKat<string, string>("header, comment and empty line", "\n# 16\n[a.\"16\"] # 16\n[[16]]\n", "\n# 16\n[a.\"16\"] # 16\n[[16]]\n")],
        [new ValidKat<string, string>("nothing", string.Empty, string.Empty)],
    ];

    /// <summary>
    /// Verifies that the values of whole lines are rewritten, and that keys, headers, comments, and values already in a
    /// form of their own are not.
    /// </summary>
    /// <param name="kat">The lines and their text afterwards.</param>
    [TestMethod]
    [DynamicData(nameof(LineRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteLines_WhenLinesHoldValues_ShouldRewriteOnlyThose(ValidKat<string, string> kat) =>
        Assert.AreEqual(kat.Expected, GetText(target => TomlTextStyler.WriteLines(target, Encoding.UTF8.GetBytes(kat.Input), TomlIntegerFormat.Hexadecimal, TomlStringStyle.MultiLineLiteral)));

    /// <summary>
    /// Verifies that nothing changes when both styles are the ones the writer uses anyway.
    /// </summary>
    /// <param name="kat">The lines.</param>
    [TestMethod]
    [DynamicData(nameof(LineRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteLines_WhenStylesAreTheDefaults_ShouldCopyTheText(ValidKat<string, string> kat) =>
        Assert.AreEqual(kat.Input, GetText(target => TomlTextStyler.WriteLines(target, Encoding.UTF8.GetBytes(kat.Input), TomlIntegerFormat.Decimal, TomlStringStyle.Basic)));

    /// <summary>
    /// Verifies that the text a style gives is left as it is by the same style.
    /// </summary>
    /// <param name="kat">The lines and their text after the first time.</param>
    [TestMethod]
    [DynamicData(nameof(LineRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteLines_WhenStylesWereAppliedAlready_ShouldChangeNothing(ValidKat<string, string> kat) =>
        Assert.AreEqual(kat.Expected, GetText(target => TomlTextStyler.WriteLines(target, Encoding.UTF8.GetBytes(kat.Expected), TomlIntegerFormat.Hexadecimal, TomlStringStyle.MultiLineLiteral)));
}
