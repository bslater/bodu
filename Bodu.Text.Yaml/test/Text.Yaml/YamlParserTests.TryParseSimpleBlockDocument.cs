// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.TryParseSimpleBlockDocument.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

public partial class YamlParserTests
{
    /// <summary>
    /// Verifies that a document in the simple block form is read in one pass, under every option set that admits its
    /// depth, into exactly the rows, decoded text, names and node properties the general parse produces for it.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: 1")]
    [DataRow("a: 1\n")]
    [DataRow("a: 1\nb: two\n")]
    [DataRow("a:\n  b: 1\n")]
    [DataRow("a:\n- 1\n- 2\nb: 3\n")]
    [DataRow("a:\n  - 1\n  - 2\n")]
    [DataRow("- a\n- b\n")]
    [DataRow("-\n  a: 1\n  b: 2\n-\n  a: 3\n")]
    [DataRow("- a: 1\n  b: 2\n- a: 3\n")]
    [DataRow("-   a: 1\n    b: 2\n")]
    [DataRow("- a:\n    b: 1\n")]
    [DataRow("- a:\n  - 1\n")]
    [DataRow("a:\n")]
    [DataRow("a:")]
    [DataRow("a:\nb:\n")]
    [DataRow("a:   \nb: 1   \n")]
    [DataRow("-\n")]
    [DataRow("-")]
    [DataRow("- \n-  \n")]
    [DataRow("a:\n\n\n  b: 1\n")]
    [DataRow("a: 1\n\n   \nb: 2\n\n  ")]
    [DataRow("  a: 1\n  b: 2\n")]
    [DataRow("a: http://x.y/z\n")]
    [DataRow("- 2025-04-01T09:30:15Z\n")]
    [DataRow("a: value:x\n")]
    [DataRow("key with spaces: v\n")]
    [DataRow("a  : v\n")]
    [DataRow("a:  v\n")]
    [DataRow("a: -5\nb: +5.5\nc: .5\nd: -0.5e3\ne: +1\nf: -0\n")]
    [DataRow("a: true\nb: False\nc: null\nd: NULL\ne: nulls\nf: tRue\n")]
    [DataRow("y: yes\nn: no\no: on\nf: off\nY: Y\nN: n\n")]
    [DataRow("a: 0x1F\nb: 0o17\nc: 007\nd: 08\ne: 0b101\nf: 1_000\n")]
    [DataRow("a: 9223372036854775807\nb: 9223372036854775808\nc: -9223372036854775809\nd: 1.7976931348623157e308\n")]
    [DataRow("a: 123456789012345678\nb: 1234567890123456789\nc: 0\nd: 00\n")]
    [DataRow("a:\n b:\n  c:\n   d: 1\n")]
    [DataRow("a: C+\nb: a-\nc: a,b\nd: a=b\ne: a;b\nf: a~b\n")]
    [DataRow("- -5\n- .5e3\n- +0x1\n- 1-2\n")]
    [DataRow("1: a\n12: b\n007: c\ntrue: d\nnull: e\n")]
    public void TryParseSimpleBlockDocument_WhenDocumentIsInTheSimpleBlockForm_ShouldReadTheRowsOfTheGeneralParse(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        Assert.IsTrue(AssertReadsAsGeneralParse(source, default, document), "The document was declined.");
        Assert.IsTrue(AssertReadsAsGeneralParse(source, new YamlReaderOptions { SpecVersion = YamlSpecVersion.V1_1 }, document), "The document was declined under YAML 1.1.");
        _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
    }

    /// <summary>
    /// Verifies that a document in the simple block form but for one byte, or one marker line, that the one-pass
    /// reading cannot accept, at its end, is declined before any row is written, so that the decline costs only the
    /// prescan.
    /// </summary>
    /// <param name="tail">The text after the simple lines, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("x: [1]\n")]
    [DataRow("x: [ ]\n")]
    [DataRow("x: {a: 1}\n")]
    [DataRow("x: [\n")]
    [DataRow("x: {")]
    [DataRow("x: |\n  q\n")]
    [DataRow("x: >\n  q\n")]
    [DataRow("x: &a q\n")]
    [DataRow("x: *a\n")]
    [DataRow("x: !t q\n")]
    [DataRow("%TAG ! t\n")]
    [DataRow("? x\n")]
    [DataRow("x: @q\n")]
    [DataRow("x: `q\n")]
    [DataRow("x:\tq\n")]
    [DataRow("x: q\r")]
    [DataRow("x: q\rr\n")]
    [DataRow("x: q\r\r\n")]
    [DataRow("x: \u00e9\n")]
    [DataRow("x: \u007f\n")]
    public void TryParseSimpleBlockDocument_WhenALateLineHoldsARejectedByte_ShouldDeclineBeforeWritingARow(string tail)
    {
        var document = new StringBuilder();
        for (int i = 0; i < 200; i++)
            document.Append('k').Append(i.ToString(CultureInfo.InvariantCulture)).Append(": v\n");

        YamlReaderStore store = CreateStore(Encoding.UTF8.GetBytes(document.Append(tail).ToString()));
        bool read = YamlParser.TryParseSimpleBlockDocument(store, YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);

        Assert.IsFalse(read);
        Assert.IsEmpty(store.Rows, "A row was written before the document was declined.");
    }

    /// <summary>
    /// Verifies that a document holding empty flow collections as values, items and the values of mappings that begin
    /// on a dash's line, after plain and quoted keys, followed by spaces and comments, and plain scalars holding brackets
    /// and braces, is read in one pass, under every option set, into the rows the general parse produces for it.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: []\n")]
    [DataRow("a: {}\n")]
    [DataRow("a: []\nb: {}\nc: []")]
    [DataRow("a: [] # c\nb: {}   \nc: []  # d: e\n")]
    [DataRow("- []\n- {}\n- [] # c\n")]
    [DataRow("- k: []\n  l: {}\n- m: {}\n")]
    [DataRow("\"k\": []\n'l': {}\n\"m\\t\": []\n")]
    [DataRow("a:\n  b: []\n  c:\n    - {}\n    - []\n")]
    [DataRow("a: b]\nc: d}\ne: f[]g\nh: i{}j\n")]
    [DataRow("- a]\n- b{}\n- \"[]\"\n- '{}'\n- \"]\"\n")]
    [DataRow("a: []\n...\n")]
    [DataRow("--- # c\na: {}\n--- x\n")]
    public void TryParseSimpleBlockDocument_WhenTheDocumentHoldsEmptyFlowCollections_ShouldReadTheRowsOfTheGeneralParse(string document)
    {
        Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, document), "The document was declined.");
        _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
    }

    /// <summary>
    /// Verifies that a document whose flow collections the general parse reads otherwise, or rejects, is declined, with
    /// nothing left in the store: a flow collection with content or spaces in it, one that does not close, one followed
    /// on its line by more than a comment or by a comment glued to it, one as a key, and one at the root.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: [1]\n")]
    [DataRow("a: [ ]\n")]
    [DataRow("a: { }\n")]
    [DataRow("a: [\n]\n")]
    [DataRow("a: []]\n")]
    [DataRow("a: {}}\n")]
    [DataRow("a: [] x\n")]
    [DataRow("a: []#c\n")]
    [DataRow("a: []: b\n")]
    [DataRow("[]: a\n")]
    [DataRow("{}: a\n")]
    [DataRow("- []: a\n")]
    [DataRow("- [] x\n")]
    [DataRow("[]\n")]
    [DataRow("{}\n")]
    [DataRow("a: ]\n")]
    [DataRow("a: }x\n")]
    public void TryParseSimpleBlockDocument_WhenAFlowCollectionIsReadOtherwise_ShouldDeclineAndLeaveNoRows(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
        }
    }

    /// <summary>
    /// Verifies that an empty flow collection, which counts toward the nesting depth as any collection does, is read in
    /// one pass when it reaches the maximum depth, as the value of an entry and as an item, and declined when it passes
    /// it, for the general parse to report the depth.
    /// </summary>
    /// <param name="maxDepth">The maximum depth.</param>
    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(17)]
    [DataRow(64)]
    public void TryParseSimpleBlockDocument_WhenAnEmptyFlowCollectionReachesOrPassesTheMaximumDepth_ShouldReadOnlyUpToIt(int maxDepth)
    {
        var options = new YamlReaderOptions { MaxDepth = maxDepth };
        foreach (string empty in (string[])["[]", "{}"])
        {
            // A chain of mappings as deep as the depth less one, whose last entry is the flow collection.
            string atLimit = NestMappings(maxDepth - 1).Replace(": v\n", ": " + empty + "\n", StringComparison.Ordinal);
            string pastLimit = NestMappings(maxDepth).Replace(": v\n", ": " + empty + "\n", StringComparison.Ordinal);
            Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(atLimit), options, $"{empty} at depth {maxDepth}"), $"{empty} at depth {maxDepth}: declined");
            Assert.IsFalse(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(pastLimit), options, $"{empty} past depth {maxDepth}"), $"{empty} past depth {maxDepth}: read");

            string itemAtLimit = NestSequences(maxDepth - 1).Replace("- v\n", "- " + empty + "\n", StringComparison.Ordinal);
            string itemPastLimit = NestSequences(maxDepth).Replace("- v\n", "- " + empty + "\n", StringComparison.Ordinal);
            Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(itemAtLimit), options, $"item {empty} at depth {maxDepth}"), $"item {empty} at depth {maxDepth}: declined");
            Assert.IsFalse(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(itemPastLimit), options, $"item {empty} past depth {maxDepth}"), $"item {empty} past depth {maxDepth}: read");
        }
    }

    /// <summary>
    /// Verifies that a document whose lines end in a carriage return and line feed, every line or some, is read in one
    /// pass, under every option set, into the rows the general parse produces for it: entries and items with values,
    /// with values on the lines after them and with null values, mappings that begin on a dash's line, blank and
    /// comment lines, spaces and comments before the line break, a key's colon before the line break, colons in plain
    /// values, quoted scalars, empty flow collections and document markers.
    /// </summary>
    /// <param name="document">The document, with <c>\r\n</c> for each carriage return and line feed.</param>
    [TestMethod]
    [DataRow("a: 1\r\n")]
    [DataRow("a: 1\r\nb: two\r\nc: 3.5\r\nd: true\r\ne: null\r\n")]
    [DataRow("a: 1\r\nb: 2")]
    [DataRow("a: 1  \r\nb: x y \r\n")]
    [DataRow("a:\r\n  b: 1\r\n  c:\r\n    - x\r\n    -\r\n    - y\r\nd:\r\n")]
    [DataRow("a:\r\nb:  \r\nc:")]
    [DataRow("- 1\r\n-\r\n- \r\n-  \r\n- k: v\r\n  l:\r\n- m:\r\n")]
    [DataRow("a:\r\n- 1\r\n- 2\r\nb: 3\r\n")]
    [DataRow("\r\na: 1\r\n\r\n  \r\nb: 2\r\n\r\n")]
    [DataRow("# c\r\na: 1 # d\r\nb: # e\r\n  c: 2\r\n  # f\r\n")]
    [DataRow("a: b:c\r\nc: d:e\r\n")]
    [DataRow("- b:\r\n- c:\r\n  d: e\r\n")]
    [DataRow("\"k\": \"v\"\r\n'l': 'w' \r\n\"m\":\r\n  - \"x\\ty\"\r\n")]
    [DataRow("a: []\r\nb: {} \r\nc:\r\n- []\r\n")]
    [DataRow("---\r\na: 1\r\n")]
    [DataRow("--- # c\r\na: 1\r\n...\r\n")]
    [DataRow("a: 1\r\n---\r\nb: 2\r\n")]
    [DataRow("a: 1\r\n... \r\n")]
    [DataRow("a:\r\n...\r\n")]
    [DataRow("a: 1\nb: 2\r\nc:\n  d: 3\r\n  e: 4\n")]
    [DataRow("a: 1\r\n  ")]
    public void TryParseSimpleBlockDocument_WhenLinesEndInACarriageReturnAndLineFeed_ShouldReadTheRowsOfTheGeneralParse(string document)
    {
        Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, document), "The document was declined.");
        _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
    }

    /// <summary>
    /// Verifies that a document holding a carriage return that is not right before a line feed, which is a line break
    /// of its own, or holding a carriage return and line feed inside a construct the general parse reads across lines,
    /// is declined, with nothing left in the store.
    /// </summary>
    /// <param name="document">The document, with <c>\r</c> for each carriage return and <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: 1\r")]
    [DataRow("a: 1\rb: 2\r")]
    [DataRow("a: 1\r\r\n")]
    [DataRow("a: x\ry\r\n")]
    [DataRow("a:\r  b: 1\r\n")]
    [DataRow("\ra: 1\r\n")]
    [DataRow("a: \"x\r\n  y\"\r\n")]
    [DataRow("a: 'x\r\n  y'\r\n")]
    [DataRow("a: x\r\n  y\r\n")]
    [DataRow("a: |\r\n  x\r\n")]
    [DataRow("a: [\r\n]\r\n")]
    [DataRow("a\r\n")]
    [DataRow("\"k\"\r\n: v\r\n")]
    public void TryParseSimpleBlockDocument_WhenACarriageReturnIsReadOtherwise_ShouldDeclineAndLeaveNoRows(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
        }
    }

    /// <summary>
    /// Verifies that a line of every shape the simple block form holds, ending in a carriage return and line feed, is
    /// read into the rows of the general parse at every length around the width the reading examines at once, so that
    /// the line break falls before, across and after the window's end and the line is read from its masks and byte by
    /// byte alike.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenALineBreakFallsAnywhereAroundTheWindow_ShouldReadTheRowsOfTheGeneralParse()
    {
        string[] shapes =
        [
            "k: {0}", "k:{1}", "- {0}", "-{1}", "- k: {0}", "- k:{1}", "k: {0} # c", "k: \"{0}\"", "k: '{0}'", "k: []{1}",
            "{1}# {0}", "{1}", "k: {0}:v",
        ];

        int read = 0;
        foreach (string shape in shapes)
        {
            for (int width = 0; width < 72; width++)
            {
                string text = shape
                    .Replace("{0}", new string('v', Math.Max(1, width)), StringComparison.Ordinal)
                    .Replace("{1}", new string(' ', width), StringComparison.Ordinal);
                bool item = shape.StartsWith('-');
                string first = item ? "- s\r\n" : "s: t\r\n";
                string fillers = string.Concat(Enumerable.Range(0, 20).Select(i => (item ? "- f" : "f") + i.ToString(CultureInfo.InvariantCulture) + (item ? "\r\n" : ": g\r\n")));
                string document = first + text + "\r\n" + fillers;
                read += AssertReadsAsGeneralParseUnderEveryOption(document, string.Create(CultureInfo.InvariantCulture, $"{shape} at width {width}")) > 0 ? 1 : 0;
            }
        }

        Assert.AreEqual(shapes.Length * 72, read, "Some lines were declined.");
    }

    /// <summary>
    /// Verifies that a document holding a plain value that ends in a colon, before a line break or at the end of the
    /// input, which is a value indicator the general parse rejects, is declined, with nothing left in the store, so that
    /// the general parse reports it: as a mapping value at the root, nested or on a dash's line, after other entries, a
    /// comment or a space, and after another colon.
    /// </summary>
    /// <param name="document">The document, with <c>\r</c> for each carriage return and <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: value:\n")]
    [DataRow("a: b:")]
    [DataRow("a: b:\r\n")]
    [DataRow("a: b:\r\nc: d:e\r\n")]
    [DataRow("a: 1\nb: x:\nc: 2\n")]
    [DataRow("a: b::\n")]
    [DataRow("a: b :\n")]
    [DataRow("a: b#:\n")]
    [DataRow("a:\n  b: c:\n")]
    [DataRow("- k: v:\n")]
    [DataRow("- a: b\n  c: d:\n")]
    [DataRow("a: b # c:\nd: e:\n")]
    public void TryParseSimpleBlockDocument_WhenAPlainValueEndsInAColon_ShouldDeclineAndLeaveNoRows(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
        }
    }

    /// <summary>
    /// Verifies that a line whose plain value ends in a colon, before a line feed or a carriage return and line feed, is
    /// declined, with nothing left in the store, at every length around the width the reading examines at once, so that
    /// the colon falls before, across and after the window's end and the line is examined from its masks and byte by
    /// byte alike.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenAPlainValueEndsInAColonAnywhereAroundTheWindow_ShouldDeclineAndLeaveNoRows()
    {
        string[] shapes = ["k: {0}:", "- k: {0}:", "k: {0}::", "k: {0} :", "k: v {0}:"];
        foreach (string lineEnd in new[] { "\n", "\r\n" })
        {
            foreach (string shape in shapes)
            {
                for (int width = 0; width < 72; width++)
                {
                    string text = shape.Replace("{0}", new string('v', Math.Max(1, width)), StringComparison.Ordinal);
                    bool item = shape.StartsWith('-');
                    string first = (item ? "- s" : "s: t") + lineEnd;
                    string fillers = string.Concat(Enumerable.Range(0, 20).Select(i => (item ? "- f" : "f") + i.ToString(CultureInfo.InvariantCulture) + (item ? string.Empty : ": g") + lineEnd));
                    byte[] source = Encoding.UTF8.GetBytes(first + text + lineEnd + fillers);
                    string label = string.Create(CultureInfo.InvariantCulture, $"{shape} at width {width}, {lineEnd.Length} byte line ends");
                    foreach (YamlReaderOptions options in CrossCheckOptions)
                    {
                        YamlReaderStore store = CreateStore(source);
                        bool read = YamlParser.TryParseSimpleBlockDocument(
                            store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

                        Assert.IsFalse(read, $"{label}: read under options with maximum depth {options.EffectiveMaxDepth}.");
                        Assert.AreEqual(0, store.RowCount, label);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Verifies that a document with comments, on lines of their own at any indentation, before its first line and
    /// after its last, after a value, after a value indicator or a dash with nothing else on the line, and after a
    /// document marker, is read in one pass, under every option set, into the rows the general parse produces for it.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("# c\na: 1\n")]
    [DataRow("#\n#c\n  # c\na: 1\n")]
    [DataRow("a: 1\n# c")]
    [DataRow("a: 1\n# c\n")]
    [DataRow("a: 1\n    # c\n")]
    [DataRow("a: 1 # c\n")]
    [DataRow("a: 1   # c\n")]
    [DataRow("a: 1 #\n")]
    [DataRow("a: 1 #c: d\n")]
    [DataRow("a: 1 # c: d # e\n")]
    [DataRow("a: b#c\n")]
    [DataRow("a: b#c # d\n")]
    [DataRow("a: b:c # d: e\n")]
    [DataRow("a: true # c\nb: null # c\nc: 1.5 # c\nd: 0x1F # c\n")]
    [DataRow("a: # c\n  b: 1\n")]
    [DataRow("a:   #\n  b: 1\n")]
    [DataRow("a: # c\nb: 1\n")]
    [DataRow("a: # c\n# d\n  - 1 # e\n")]
    [DataRow("a:\n# c\n  b: 1\n")]
    [DataRow("a:\n  # c\n\n  b: 1\n# d\nc: 2\n")]
    [DataRow("- a # c\n- b\n")]
    [DataRow("- # c\n  a: 1\n")]
    [DataRow("- # c\n- 1\n")]
    [DataRow("-   # c\n")]
    [DataRow("- a # c: d\n")]
    [DataRow("- a: 1 # c\n  b: # d\n    - 2\n")]
    [DataRow("- a: # c\n    b: 1\n")]
    [DataRow("--- # c\na: 1\n")]
    [DataRow("---   #c\n- 1\n")]
    [DataRow("a: 1\n... # c\nb: 2\n")]
    [DataRow("a: 1\n--- # c\n")]
    [DataRow("key with spaces: value with spaces # and a comment\n")]
    public void TryParseSimpleBlockDocument_WhenTheDocumentHoldsComments_ShouldReadTheRowsOfTheGeneralParse(string document)
    {
        Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, document), "The document was declined.");
        _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
    }

    /// <summary>
    /// Verifies that a document whose comments the general parse reads otherwise, or rejects, is declined, with nothing
    /// left in the store: a number sign in a key, a colon before a space ahead of a comment, a comment glued to a
    /// marker, and a line that continues a scalar a comment ended.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a#b: c\n")]
    [DataRow("- a#b: c # d\n")]
    [DataRow("a #b: c\n")]
    [DataRow("a: b: c # d\n")]
    [DataRow("- a: b: c # d\n")]
    [DataRow("a:# c\n")]
    [DataRow("-# c\n")]
    [DataRow("---# c\na: 1\n")]
    [DataRow("a: 1\n...# c\n")]
    [DataRow("a: 1 # c\n  d\n")]
    [DataRow("a: 1\n  # c\n  d\n")]
    [DataRow("# c\n")]
    [DataRow("# c\n\n# d")]
    [DataRow("--- # c\n# d\n")]
    public void TryParseSimpleBlockDocument_WhenACommentIsReadOtherwise_ShouldDeclineAndLeaveNoRows(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
        }
    }

    /// <summary>
    /// Verifies that a document whose root follows a document start marker alone on its line, or ends at a line that
    /// begins with a document marker, is read in one pass, under every option set, into the rows the general parse
    /// produces for the first document of the stream, with a null that ends at a marker standing at the marker.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("---\na: 1")]
    [DataRow("---\na: 1\n")]
    [DataRow("---   \n\na:\n  - 1\n")]
    [DataRow("\n\n---\n- a\n")]
    [DataRow("a: 1\n---\nb: 2\n")]
    [DataRow("a: 1\n--- x\n")]
    [DataRow("a: 1\n---")]
    [DataRow("a: 1\n--- \n...\n")]
    [DataRow("a: 1\n...\n")]
    [DataRow("a: 1\n...")]
    [DataRow("a: 1\n...   \nb: c\n")]
    [DataRow("a: 1\n\n...\n--- x\n")]
    [DataRow("- a\n---\n- b\n")]
    [DataRow("- a\n...\n- b\n")]
    [DataRow("a:\n---\n")]
    [DataRow("a:\n\n   \n...\n")]
    [DataRow("-\n---\n")]
    [DataRow("- k:\n...\n")]
    [DataRow("  a: 1\n---\n")]
    [DataRow("a:\n  b:\n    - 1\n---\n")]
    [DataRow("---\na: 1\n---\nb: 2\n---\n")]
    [DataRow("---\n- a\n...\n---\n- b\n")]
    public void TryParseSimpleBlockDocument_WhenDocumentMarkersBeginOrEndTheDocument_ShouldReadTheRowsOfTheGeneralParse(string document)
    {
        Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, document), "The document was declined.");
        _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
    }

    /// <summary>
    /// Verifies that a document whose marker lines the general parse reads otherwise, or rejects, is declined, with
    /// nothing left in the store: a start marker with content after it, a document empty after its start marker, an
    /// end marker with content after it, a marker followed by another byte, and a marker that is indented.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("--- a\nb: 1\n")]
    [DataRow("--- a: 1\n")]
    [DataRow("--- - a\n- b\n")]
    [DataRow("---x\na: 1\n")]
    [DataRow("---\n")]
    [DataRow("---")]
    [DataRow("--- \n\n")]
    [DataRow("---\n---\na: 1\n")]
    [DataRow("---\n...\na: 1\n")]
    [DataRow("...\na: 1\n")]
    [DataRow("a: 1\n... x\n")]
    [DataRow("a: 1\n...x\n")]
    [DataRow("a: 1\n---x\n")]
    [DataRow("a: 1\n....\n")]
    [DataRow("a: 1\n ---\n")]
    [DataRow("a: 1\n --- \n")]
    [DataRow("a:\n  b: 1\n  ---\n")]
    [DataRow("- a\n- ---\n")]
    public void TryParseSimpleBlockDocument_WhenAMarkerLineIsReadOtherwise_ShouldDeclineAndLeaveNoRows(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
        }
    }

    /// <summary>
    /// Verifies that a document in the simple block form but for one byte of any value after the last value, at its
    /// end, is declined before any row is written when the prescan rejects the byte, or the byte opens a pair it cannot
    /// close, is declined at the end of its line, with nothing left in the store, when the byte is a colon, which ends
    /// the value in a value indicator, and is read into the rows of the general parse otherwise.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenTheLastValueEndsInAnyByte_ShouldDeclineEarlyExactlyTheRejectedBytes()
    {
        var document = new StringBuilder();
        for (int i = 0; i < 200; i++)
            document.Append('k').Append(i.ToString(CultureInfo.InvariantCulture)).Append(": v\n");

        byte[] prefix = Encoding.UTF8.GetBytes(document.Append("x: a").ToString());
        for (int value = 0; value < 256; value++)
        {
            byte[] source = [.. prefix, (byte)value];
            string label = string.Create(CultureInfo.InvariantCulture, $"byte 0x{value:X2}");
            if (IsRejectedByPrescan((byte)value) || PrescanPartner((byte)value) != 0)
            {
                YamlReaderStore store = CreateStore(source);
                bool read = YamlParser.TryParseSimpleBlockDocument(store, YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);
                Assert.IsFalse(read, $"{label}: read");
                Assert.IsEmpty(store.Rows, $"{label}: a row was written before the document was declined.");
            }
            else if (value == ':')
            {
                Assert.IsFalse(AssertReadsAsGeneralParse(source, default, label), $"{label}: read");
            }
            else
            {
                Assert.IsTrue(AssertReadsAsGeneralParse(source, default, label), $"{label}: declined");
            }
        }
    }

    /// <summary>
    /// Verifies that a document outside the simple block form is declined, with nothing left in the store, so that the
    /// general parse reads it, or rejects it, from its start.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("")]
    [DataRow("\n\n")]
    [DataRow("a: http://x.y/z?q=1#frag\n")]
    [DataRow("a: C#\nb: a#\nc: a,b\nd: a[b]\ne: a'b\nf: a&b\n")]
    [DataRow("   ")]
    [DataRow("a")]
    [DataRow("a\nb\n")]
    [DataRow("a: 1\r")]
    [DataRow("a: 1\r2\n")]
    [DataRow("a: 1\n\rb: 2\n")]
    [DataRow("a:\t1\n")]
    [DataRow("\ta: 1\n")]
    [DataRow("\uFEFFa: 1\n")]
    [DataRow("a: \u00E9\n")]
    [DataRow("a: [1]\n")]
    [DataRow("a: {b: 1}\n")]
    [DataRow("a: &x 1\n")]
    [DataRow("a: *x\n")]
    [DataRow("a: !!str 1\n")]
    [DataRow("a: |\n  x\n")]
    [DataRow("a: >\n  x\n")]
    [DataRow("? a\n: 1\n")]
    [DataRow("%YAML 1.2\n---\na: 1\n")]
    [DataRow("a: b\n  c\n")]
    [DataRow("- b\n  c\n")]
    [DataRow("a: b: c\n")]
    [DataRow("a: 1\na: 2\n")]
    [DataRow("a: 1\n  b: 2\n")]
    [DataRow("a:\n  b: 1\n c: 2\n")]
    [DataRow("- a\nb: 1\n")]
    [DataRow("a: 1\n- b\n")]
    [DataRow("a:b: c\n")]
    [DataRow("a#b: c\n")]
    [DataRow("<<: a\n")]
    [DataRow("- - a\n")]
    [DataRow("a: ~\n")]
    [DataRow("a: /path\n")]
    [DataRow("a:\n  - b\n  c: 1\n")]
    [DataRow("- a: 1\n b: 2\n")]
    [DataRow("a:\n  b\n")]
    [DataRow("- a: b: c\n")]
    [DataRow("- a\u0000\n")]
    [DataRow("a: 1\n\u007F\n")]
    public void TryParseSimpleBlockDocument_WhenDocumentIsOutsideTheSimpleBlockForm_ShouldDeclineAndLeaveNoRows(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
        }
    }

    /// <summary>
    /// Verifies that a mapping holding a number of keys around the limits up to which its keys are scanned, at the root,
    /// nested, and as a sequence item, is read into the rows of the general parse, which marks a mapping of more than
    /// twelve keys as indexed.
    /// </summary>
    /// <param name="keys">The number of keys.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(12)]
    [DataRow(13)]
    [DataRow(31)]
    [DataRow(32)]
    [DataRow(33)]
    [DataRow(34)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(129)]
    [DataRow(1000)]
    [DataRow(10000)]
    public void TryParseSimpleBlockDocument_WhenAMappingHoldsKeysAroundTheScanLimits_ShouldReadTheRowsOfTheGeneralParse(int keys)
    {
        foreach (string document in KeyCountDocuments(keys, -1))
        {
            Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, $"{keys} keys"), $"{keys} keys: the document was declined.");
            YamlReaderStore store = CreateStore(Encoding.UTF8.GetBytes(document));
            _ = YamlParser.TryParseSimpleBlockDocument(store, YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);
            Assert.AreEqual(keys > YamlParser.LinearKeyScanLimit, HasIndexedMapping(store), $"{keys} keys: indexed mark");
        }
    }

    /// <summary>
    /// Verifies that a mapping that repeats a key, at the first, a middle or the last of a number of keys around the
    /// scan limits, is declined under every duplicate-key policy, so that the general parse applies the policy.
    /// </summary>
    /// <param name="keys">The number of keys before the repeat.</param>
    /// <param name="repeated">The index of the key repeated: zero, the middle, or the last.</param>
    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(12, 0)]
    [DataRow(12, 11)]
    [DataRow(13, 6)]
    [DataRow(13, 12)]
    [DataRow(32, 31)]
    [DataRow(33, 0)]
    [DataRow(33, 32)]
    [DataRow(100, 50)]
    [DataRow(1000, 999)]
    public void TryParseSimpleBlockDocument_WhenAMappingRepeatsAKey_ShouldDeclineUnderEveryPolicy(int keys, int repeated)
    {
        foreach (string document in KeyCountDocuments(keys, repeated))
        {
            foreach (YamlDuplicateKeyBehavior policy in Enum.GetValues<YamlDuplicateKeyBehavior>())
            {
                YamlReaderStore store = CreateStore(Encoding.UTF8.GetBytes(document));
                bool read = YamlParser.TryParseSimpleBlockDocument(store, YamlSpecVersion.V1_2, 64, policy, YamlMergeKeyBehavior.Expand);
                Assert.IsFalse(read, $"{keys} keys repeating key {repeated} under {policy}");
                Assert.AreEqual(0, store.RowCount);
            }
        }
    }

    /// <summary>
    /// Verifies that keys that differ in one byte, at their start, middle or end, or in length, are read as different
    /// keys, into the rows of the general parse.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenKeysNearlyRepeat_ShouldReadThemAsDifferentKeys()
    {
        string[] stems = ["a", "ab", "abcdefg", "abcdefgh", "abcdefghi", "abcdefghijklmnop", "abcdefghijklmnopq", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"];
        foreach (string stem in stems)
        {
            for (int count = 2; count <= 40; count += 19)
            {
                var text = new StringBuilder();
                for (int i = 0; i < stem.Length; i++)
                {
                    char[] changed = stem.ToCharArray();
                    changed[i] = 'z';
                    text.Append(changed).Append(": 1\n");
                }

                text.Append(stem).Append(": 1\n").Append(stem).Append("z: 1\n").Append(stem.AsSpan(0, stem.Length - 1)).Append("y: 1\n");
                for (int i = 0; i < count; i++)
                    text.Append(stem).Append(i.ToString(CultureInfo.InvariantCulture)).Append(": 1\n");

                Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(text.ToString()), default, stem), $"{stem}: the document was declined.");
            }
        }
    }

    /// <summary>
    /// Verifies that containers nested exactly as deep as the maximum depth are read into the rows of the general
    /// parse, and that one container more is declined, so that the general parse reports the depth, for nesting by
    /// mapping, by sequence, and by a mapping that begins on a dash's line.
    /// </summary>
    /// <param name="maxDepth">The maximum depth.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(17)]
    [DataRow(64)]
    public void TryParseSimpleBlockDocument_WhenNestingReachesOrPassesTheMaximumDepth_ShouldReadOnlyUpToIt(int maxDepth)
    {
        var options = new YamlReaderOptions { MaxDepth = maxDepth };
        foreach (Func<int, string> nest in new Func<int, string>[] { NestMappings, NestSequences, NestCompactMappings })
        {
            Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(nest(maxDepth)), options, $"depth {maxDepth}"), $"depth {maxDepth}: declined");
            Assert.IsFalse(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(nest(maxDepth + 1)), options, $"depth {maxDepth + 1}"), $"depth {maxDepth + 1}: read");
        }
    }

    /// <summary>
    /// Verifies that entries and items whose lines end before, at, and after the width the reading examines a line in
    /// at once, at every indentation that width admits and near the end of the source, are read into the rows of the
    /// general parse.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenLinesEndAroundTheWindow_ShouldReadTheRowsOfTheGeneralParse()
    {
        for (int indent = 0; indent <= 66; indent += 3)
        {
            for (int width = 1; width <= 140; width++)
            {
                string pad = new(' ', indent);
                string value = new('v', width);
                string document = string.Concat(
                    "r:\n", pad, " k: ", value, "\n", pad, " q:\n", pad, " - ", value, "\n", pad, " - ", value, "  \n", pad, " - k: ", value, "\n");
                string label = string.Create(CultureInfo.InvariantCulture, $"indent {indent}, width {width}");
                Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, label), $"{label}: declined");
                Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document.TrimEnd('\n')), default, label + " without the last line feed"), $"{label}: declined");
            }
        }
    }

    /// <summary>
    /// Verifies that documents read in turn on one thread, in one pass, by the general parse, and failing part-way,
    /// leave nothing behind that changes the next document's rows.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenDocumentsAreReadInTurnOnOneThread_ShouldReadEachAsTheGeneralParse()
    {
        var random = new Random(4242);
        for (int i = 0; i < 400; i++)
        {
            string document = SimpleBlockDocumentGenerator.Document(random);
            _ = AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), CrossCheckOptions[i % CrossCheckOptions.Length], "document " + i);

            // A document that fails part-way through the general parse, after the one-pass reading declined it.
            Assert.ThrowsExactly<YamlFormatException>(() =>
            {
                _ = YamlDocument.Parse("a: 1\nb: 2\n" + new string('c', i % 7) + ": [\n");
            });
        }
    }

    /// <summary>
    /// Verifies that documents read on many threads at once are each read into the rows of the general parse, each
    /// thread reusing its own parser.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenDocumentsAreReadOnManyThreads_ShouldReadEachAsTheGeneralParse()
    {
        string[] documents = Enumerable.Range(0, 64).Select(i => SimpleBlockDocumentGenerator.Document(new Random(9000 + i))).ToArray();
        Parallel.For(0, 512, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            _ = AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(documents[i % documents.Length]), CrossCheckOptions[i % CrossCheckOptions.Length], "document " + i);
        });
    }

    /// <summary>
    /// Builds a mapping of a number of keys, optionally repeating one of them at the end, at the root, nested in a
    /// mapping, and as an item of a sequence beginning on the dash's line.
    /// </summary>
    /// <param name="keys">The number of distinct keys.</param>
    /// <param name="repeated">The index of the key to repeat after them, or <c>-1</c> for none.</param>
    /// <returns>The three documents.</returns>
    private static string[] KeyCountDocuments(int keys, int repeated)
    {
        var root = new StringBuilder();
        var nested = new StringBuilder("outer:\n");
        var item = new StringBuilder();
        for (int i = 0; i <= keys; i++)
        {
            if (i == keys && repeated < 0)
                break;

            string key = "key" + (i == keys ? repeated : i).ToString(CultureInfo.InvariantCulture);
            root.Append(key).Append(": ").Append(i.ToString(CultureInfo.InvariantCulture)).Append('\n');
            nested.Append("  ").Append(key).Append(": v\n");
            item.Append(i == 0 ? "- " : "  ").Append(key).Append(":\n").Append("    - x\n");
        }

        return [root.ToString(), nested.ToString(), item.ToString()];
    }

    /// <summary>
    /// Determines whether the prescan rejects a byte wherever it stands: every byte outside printable ASCII but the
    /// line feed and carriage return, and the indicators that begin a construct the one-pass reading leaves to the
    /// general parse.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns><see langword="true" /> when the byte is rejected.</returns>
    private static bool IsRejectedByPrescan(byte b) =>
        b >= 0x7F || (b < 0x20 && b is not ((byte)'\n' or (byte)'\r')) || "!%&*>?@`|".Contains((char)b, StringComparison.Ordinal);

    /// <summary>
    /// Returns the byte the prescan requires right after a byte that opens a pair, or zero for a byte that opens none:
    /// the closing bracket or brace after an opening one, and the line feed after a carriage return.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns>The partner, or zero.</returns>
    private static byte PrescanPartner(byte b) =>
        b switch
        {
            (byte)'[' => (byte)']',
            (byte)'{' => (byte)'}',
            (byte)'\r' => (byte)'\n',
            _ => 0,
        };

    /// <summary>
    /// Determines whether a store holds a mapping marked as indexed.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <returns><see langword="true" /> when a mapping row carries the indexed mark.</returns>
    private static bool HasIndexedMapping(YamlReaderStore store)
    {
        for (int i = 0; i < store.RowCount; i++)
        {
            if ((store.Rows[i].Flags & YamlReaderRowFlags.KeyIndexed) != 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Builds a chain of mappings nested a number of levels deep.
    /// </summary>
    /// <param name="depth">The number of mappings.</param>
    /// <returns>The document.</returns>
    private static string NestMappings(int depth)
    {
        var text = new StringBuilder();
        for (int i = 0; i < depth; i++)
            text.Append(' ', i).Append('k').Append(i < depth - 1 ? ":\n" : ": v\n");

        return text.ToString();
    }

    /// <summary>
    /// Builds a chain of sequences nested a number of levels deep.
    /// </summary>
    /// <param name="depth">The number of sequences.</param>
    /// <returns>The document.</returns>
    private static string NestSequences(int depth)
    {
        var text = new StringBuilder();
        for (int i = 0; i < depth; i++)
            text.Append(' ', i).Append(i < depth - 1 ? "-\n" : "- v\n");

        return text.ToString();
    }

    /// <summary>
    /// Builds a chain of sequences whose items are mappings that begin on the dash's line, a number of containers deep.
    /// </summary>
    /// <param name="depth">The number of containers.</param>
    /// <returns>The document.</returns>
    private static string NestCompactMappings(int depth)
    {
        // Each "- k:" line opens a sequence and the mapping on its dash's line; the key's value opens the next pair.
        var text = new StringBuilder();
        int remaining = depth;
        int column = 0;
        while (remaining > 2)
        {
            text.Append(' ', column).Append("- k:\n");
            column += 2;
            remaining -= 2;
        }

        text.Append(' ', column).Append(remaining == 1 ? "- v\n" : "- k: v\n");
        return text.ToString();
    }
}
