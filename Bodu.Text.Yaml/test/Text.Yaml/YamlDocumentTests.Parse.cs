// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.Parse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Document;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="YamlDocument.Parse(string)" />: the position it reports when it rejects its input, where the
/// one-based <see cref="YamlFormatException.LineNumber" /> and <see cref="YamlFormatException.ColumnNumber" /> and the
/// zero-based <see cref="YamlFormatException.Offset" /> point at the offending text whichever line breaks precede it,
/// and the collection nesting it accepts under <see cref="YamlDocumentOptions.MaxDepth" />.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>
    /// Verifies that collections nested exactly <see cref="YamlDocumentOptions.MaxDepth" /> deep, flow and block, with
    /// a scalar at the deepest level, parse into that many nested collections, because the limit counts the sequences
    /// and mappings and not the scalar.
    /// </summary>
    /// <param name="shape">The kind of collection nested: a flow or block sequence or mapping.</param>
    /// <param name="maxDepth">The maximum depth configured, and the number of collections nested.</param>
    [TestMethod]
    [DataRow("flow sequence", 1)]
    [DataRow("flow sequence", 3)]
    [DataRow("flow sequence", 64)]
    [DataRow("flow mapping", 1)]
    [DataRow("flow mapping", 3)]
    [DataRow("block sequence", 1)]
    [DataRow("block sequence", 3)]
    [DataRow("block mapping", 1)]
    [DataRow("block mapping", 3)]
    [DataRow("block mapping", 64)]
    public void Parse_WhenCollectionsNestExactlyMaxDepth_ShouldParse(string shape, int maxDepth)
    {
        string yaml = NestCollections(shape, maxDepth);

        using var document = YamlDocument.Parse(yaml, new YamlDocumentOptions { MaxDepth = maxDepth });

        YamlElement element = document.RootElement;
        var depth = 0;
        while (element.ValueKind is YamlValueKind.Sequence or YamlValueKind.Mapping)
        {
            element = element.ValueKind == YamlValueKind.Sequence ? element[0] : element.GetProperty("a");
            depth++;
        }

        Assert.AreEqual(maxDepth, depth);
        Assert.AreEqual("x", element.GetString());
    }

    /// <summary>
    /// Verifies that collections nested one level deeper than <see cref="YamlDocumentOptions.MaxDepth" />, flow and
    /// block, with a scalar at the deepest level, are rejected with <see cref="YamlFormatException" />.
    /// </summary>
    /// <param name="shape">The kind of collection nested: a flow or block sequence or mapping.</param>
    /// <param name="maxDepth">The maximum depth configured, one less than the number of collections nested.</param>
    [TestMethod]
    [DataRow("flow sequence", 1)]
    [DataRow("flow sequence", 3)]
    [DataRow("flow sequence", 64)]
    [DataRow("flow mapping", 1)]
    [DataRow("flow mapping", 3)]
    [DataRow("block sequence", 1)]
    [DataRow("block sequence", 3)]
    [DataRow("block mapping", 1)]
    [DataRow("block mapping", 3)]
    [DataRow("block mapping", 64)]
    public void Parse_WhenCollectionsNestOneBeyondMaxDepth_ShouldThrowYamlFormatException(string shape, int maxDepth)
    {
        string yaml = NestCollections(shape, maxDepth + 1);

        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml, new YamlDocumentOptions { MaxDepth = maxDepth });
        });
    }

    /// <summary>
    /// Verifies that 64 nested empty flow sequences parse under the default <see cref="YamlDocumentOptions.MaxDepth" />
    /// of 64.
    /// </summary>
    [TestMethod]
    public void Parse_WhenEmptySequencesNestToDefaultMaxDepth_ShouldParse()
    {
        using var document = YamlDocument.Parse(new string('[', 64) + new string(']', 64));

        Assert.AreEqual(YamlValueKind.Sequence, document.RootElement.ValueKind);
    }

    /// <summary>
    /// Verifies that 65 nested empty flow sequences are rejected with <see cref="YamlFormatException" /> under the
    /// default <see cref="YamlDocumentOptions.MaxDepth" /> of 64.
    /// </summary>
    [TestMethod]
    public void Parse_WhenEmptySequencesNestBeyondDefaultMaxDepth_ShouldThrowYamlFormatException()
    {
        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(new string('[', 65) + new string(']', 65));
        });
    }

    /// <summary>
    /// Verifies that an error at the first character of the input, the reserved indicator <c>@</c>, is reported at line
    /// 1, column 1 and offset 0, so lines and columns count from one and offsets from zero.
    /// </summary>
    [TestMethod]
    public void Parse_WhenErrorIsAtFirstCharacter_ShouldReportOneBasedLineAndColumn()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("@a");
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(1, ex.ColumnNumber);
        Assert.AreEqual(0, ex.Offset);
    }

    /// <summary>
    /// Verifies that a malformed first line, one indented by a tab, is reported at line 1.
    /// </summary>
    [TestMethod]
    public void Parse_WhenFirstLineIsMalformed_ShouldReportLineNumberOne()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("\tkey: value\n");
        });

        Assert.AreEqual(1, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that an alias with no name on the second line, <c>a:\n- b: *,</c>, is reported at line 2.
    /// </summary>
    [TestMethod]
    public void Parse_WhenErrorIsOnSecondLine_ShouldReportLineTwo()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("a:\n- b: *,");
        });

        Assert.AreEqual(2, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that an alias naming an undefined anchor, <c>a: *x</c>, is reported at the alias: line 1, column 4.
    /// </summary>
    [TestMethod]
    public void Parse_WhenAliasNamesUndefinedAnchor_ShouldReportAliasPosition()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("a: *x");
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(4, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that a key a nested mapping repeats is reported on the line of the repeated key, line 4, rather than at
    /// the end of the mapping.
    /// </summary>
    [TestMethod]
    public void Parse_WhenMappingKeyIsDuplicated_ShouldReportLineOfDuplicateKey()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("obj:\n  a: 1\n  b: 2\n  a: 3\n");
        });

        Assert.AreEqual(4, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that a key a mapping repeats is reported at the start of the repeated key, line 3, column 1, rather
    /// than at its value.
    /// </summary>
    [TestMethod]
    public void Parse_WhenMappingKeyIsDuplicated_ShouldReportColumnOfDuplicateKey()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("a: 1\nb: 2\na: 3\n");
        });

        Assert.AreEqual(3, ex.LineNumber);
        Assert.AreEqual(1, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that an alias naming an undefined anchor is reported at the alias, with its line, column and offset, in
    /// block and flow collections.
    /// </summary>
    /// <param name="yaml">A document with an alias to an undefined anchor.</param>
    /// <param name="line">The line of the alias.</param>
    /// <param name="column">The column of the alias.</param>
    /// <param name="offset">The byte offset of the alias.</param>
    [TestMethod]
    [DataRow("a: *x", 1, 4, 3, DisplayName = "a block mapping value")]
    [DataRow("- *x", 1, 3, 2, DisplayName = "a block sequence entry")]
    [DataRow("a: 1\nb:\n  - *nope\n", 3, 5, 12, DisplayName = "a nested block sequence entry")]
    [DataRow("{ a: *x }", 1, 6, 5, DisplayName = "a flow mapping value")]
    [DataRow("[ 1, *x ]", 1, 6, 5, DisplayName = "a flow sequence entry")]
    public void Parse_WhenAliasIsUndefined_ShouldReportAliasPosition(string yaml, int line, int column, int offset)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(line, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(offset, ex.Offset);
    }

    /// <summary>
    /// Verifies that an anchor name a document defines a second time is reported at the repeated anchor, with its
    /// line, column and offset, wherever the anchored node stands.
    /// </summary>
    /// <param name="yaml">A document that defines one anchor name twice.</param>
    /// <param name="line">The line of the repeated anchor.</param>
    /// <param name="column">The column of the repeated anchor.</param>
    /// <param name="offset">The byte offset of the repeated anchor.</param>
    [TestMethod]
    [DataRow("a: &x 1\nb: &x 2\n", 2, 4, 11, DisplayName = "a block mapping value")]
    [DataRow("a: &x 1\nb: !!str &x 2\n", 2, 10, 17, DisplayName = "an anchor after a tag")]
    [DataRow("a: &x 1\nb: &x\n  c: 2\n", 2, 4, 11, DisplayName = "an anchor before a block mapping")]
    [DataRow("a: &x 1\n&x b: 2\n", 2, 1, 8, DisplayName = "an implicit key")]
    [DataRow("- &x [1, &x 2]\n", 1, 10, 9, DisplayName = "a flow sequence entry")]
    [DataRow("{&x a: 1, &x b: 2}\n", 1, 11, 10, DisplayName = "a flow mapping key")]
    public void Parse_WhenAnchorIsRepeated_ShouldReportRepeatedAnchorPosition(string yaml, int line, int column, int offset)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(line, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(offset, ex.Offset);
    }

    /// <summary>
    /// Verifies that an alias that closes a cycle, naming an anchor whose node contains it, is reported at that alias,
    /// with its line, column and offset, in block and flow collections.
    /// </summary>
    /// <param name="yaml">A document with an alias inside the node its anchor names.</param>
    /// <param name="line">The line of the alias.</param>
    /// <param name="column">The column of the alias.</param>
    /// <param name="offset">The byte offset of the alias.</param>
    [TestMethod]
    [DataRow("a: &x [1, *x]\n", 1, 11, 10, DisplayName = "a flow sequence entry")]
    [DataRow("&a [*a]\n", 1, 5, 4, DisplayName = "the root's only entry")]
    [DataRow("&a {b: [*a]}\n", 1, 9, 8, DisplayName = "an entry two collections down")]
    [DataRow("{a: &x {b: *x}}\n", 1, 12, 11, DisplayName = "a flow mapping value")]
    [DataRow("a: &x\n  b: *x\n", 2, 6, 11, DisplayName = "a block mapping value")]
    [DataRow("- &x\n  - *x\n", 2, 5, 9, DisplayName = "a block sequence entry")]
    public void Parse_WhenAliasClosesCycle_ShouldReportAliasPosition(string yaml, int line, int column, int offset)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(line, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(offset, ex.Offset);
    }

    /// <summary>
    /// Verifies that a key a mapping repeats is reported where the repeated key starts, with its line, column and
    /// offset, in block and flow mappings.
    /// </summary>
    /// <param name="yaml">A document with a repeated mapping key.</param>
    /// <param name="line">The line of the repeated key.</param>
    /// <param name="column">The column of the repeated key.</param>
    /// <param name="offset">The byte offset of the repeated key.</param>
    [TestMethod]
    [DataRow("a: 1\nb: 2\na: 3\n", 3, 1, 10, DisplayName = "a block mapping")]
    [DataRow("obj:\n  a: 1\n  b: 2\n  a: 3\n", 4, 3, 21, DisplayName = "a nested block mapping")]
    [DataRow("- a: 1\n  a: 2\n", 2, 3, 9, DisplayName = "a compact mapping in a sequence")]
    [DataRow("&k a: 1\n&j a: 2\n", 2, 1, 8, DisplayName = "an anchored key, from its anchor")]
    [DataRow("? a\n: 1\n? a\n: 2\n", 3, 3, 10, DisplayName = "an explicit key")]
    [DataRow("{ a: 1, b: 2, a: 3 }", 1, 15, 14, DisplayName = "a flow mapping")]
    [DataRow("{ a: 1,\n  a: 2 }", 2, 3, 10, DisplayName = "a flow mapping across lines")]
    public void Parse_WhenKeyIsDuplicated_ShouldReportKeyPosition(string yaml, int line, int column, int offset)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(line, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(offset, ex.Offset);
    }

    /// <summary>
    /// Verifies that a tab indenting the third line of a document whose lines end in CRLF is reported at line 3, each
    /// CRLF counting as one line break.
    /// </summary>
    [TestMethod]
    public void Parse_WhenCrLfLineBreaksPrecedeError_ShouldReportErrorLine()
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("a: 1\r\nb: 2\r\n\tc: 3\r\n");
        });

        Assert.AreEqual(3, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that an unterminated flow sequence after a CRLF line break is reported at the same line and column,
    /// line 2, column 4, as after an LF line break.
    /// </summary>
    [TestMethod]
    public void Parse_WhenCrLfLineBreaksPrecedeError_ShouldReportSameLineAsLf()
    {
        var crLf = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("foo\r\nbar: [");
        });

        var lf = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse("foo\nbar: [");
        });

        Assert.AreEqual(2, crLf.LineNumber, "CRLF line number.");
        Assert.AreEqual(4, crLf.ColumnNumber, "CRLF column number.");
        Assert.AreEqual(2, lf.LineNumber, "LF line number.");
        Assert.AreEqual(4, lf.ColumnNumber, "LF column number.");
    }

    /// <summary>
    /// Verifies that the line of an error after two line breaks counts a CRLF pair as one break and a lone CR as one
    /// break, like an LF.
    /// </summary>
    /// <param name="yaml">The input: two line breaks, then an unterminated flow sequence.</param>
    /// <param name="expectedLine">The line the error is expected on.</param>
    [TestMethod]
    [DataRow("\r\n[", 2, DisplayName = "CRLF counts as one break")]
    [DataRow("\r\r[", 3, DisplayName = "CR CR counts as two breaks")]
    [DataRow("\n\n[", 3, DisplayName = "LF LF counts as two breaks")]
    public void Parse_WhenCrLfOrCrLineBreaksPrecedeError_ShouldCountEachBreakAsOneLine(string yaml, int expectedLine)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(expectedLine, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that an error the parser reports where its cursor stands, after blank lines, comment lines, trailing
    /// comments and plain scalars ended by a following line, reports the line and column that a count of the line
    /// breaks before its offset gives, whichever line breaks and white space those lines hold.
    /// </summary>
    /// <param name="yaml">A document whose last line holds an invalid escape sequence.</param>
    /// <param name="line">The line of the invalid escape sequence.</param>
    [TestMethod]
    [DataRow("a: 1\n# c\nb: \"\\q\"", 3, DisplayName = "a comment line, LF")]
    [DataRow("a: 1\r\n# c\r\n\r\nb: \"\\q\"", 4, DisplayName = "a comment line and a blank line, CRLF")]
    [DataRow("a: 1\r# c\r\rb: \"\\q\"", 4, DisplayName = "a comment line and a blank line, CR")]
    [DataRow("a: 1\n  \t \n\t# c\r\n \r# d\n\nb: \"\\q\"", 7, DisplayName = "white space, tabs and mixed line breaks")]
    [DataRow("# one\n# two\r\n# three\rb: \"\\q\"", 4, DisplayName = "comment lines that open the document")]
    [DataRow("a: b\nc: \"\\q\"", 2, DisplayName = "a plain scalar ended by a less indented line")]
    [DataRow("a: b\r\n c\r\nd: \"\\q\"", 3, DisplayName = "a plain scalar continued on a second line, CRLF")]
    [DataRow("- x # c\r- \"\\q\"", 2, DisplayName = "a trailing comment, CR")]
    [DataRow("a: 1 # c\r\nb: \"\\q\"", 2, DisplayName = "a trailing comment, CRLF")]
    [DataRow("a: \"x\" # c\rb: \"\\q\"", 2, DisplayName = "a trailing comment after a quoted scalar, CR")]
    [DataRow("- [1] # c\r- \"\\q\"", 2, DisplayName = "a trailing comment after a flow sequence, CR")]
    [DataRow("a: # c\r  \"\\q\"", 2, DisplayName = "a comment after a value indicator, CR")]
    public void Parse_WhenBlankAndCommentLinesPrecedeAnError_ShouldReportTheLineAndColumnOfItsOffset(string yaml, int line)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.IsNotNull(ex.Offset);
        (int expectedLine, int expectedColumn) = CountLineAndColumn(yaml, (int)ex.Offset);
        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(expectedLine, ex.LineNumber, "LineNumber against the offset");
        Assert.AreEqual(expectedColumn, ex.ColumnNumber, "ColumnNumber against the offset");
        Assert.IsTrue(ex.Offset > yaml.LastIndexOf('"', yaml.Length - 2), "The error lies inside the last scalar.");
    }

    /// <summary>
    /// Counts the one-based line and column of an offset in ASCII text, where a line feed, a carriage return and line
    /// feed pair, and a lone carriage return each end a line.
    /// </summary>
    /// <param name="text">The ASCII text.</param>
    /// <param name="offset">The zero-based offset.</param>
    /// <returns>The one-based line and column of the offset.</returns>
    private static (int Line, int Column) CountLineAndColumn(string text, int offset)
    {
        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < offset; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, offset - lineStart + 1);
    }

    /// <summary>
    /// Builds a document of collections of one kind nested to the specified depth, each mapping keyed <c>a</c>, with
    /// the scalar <c>x</c> at the deepest level.
    /// </summary>
    /// <param name="shape">The kind of collection nested: a flow or block sequence or mapping.</param>
    /// <param name="depth">The number of collections nested.</param>
    /// <returns>The YAML text.</returns>
    private static string NestCollections(string shape, int depth) => shape switch
    {
        "flow sequence" => new string('[', depth) + "x" + new string(']', depth),
        "flow mapping" => string.Concat(Enumerable.Repeat("{a: ", depth)) + "x" + new string('}', depth),
        "block sequence" => string.Concat(Enumerable.Repeat("- ", depth)) + "x\n",
        "block mapping" =>
            string.Concat(Enumerable.Range(0, depth).Select(level => new string(' ', 2 * level) + "a:\n"))
            + new string(' ', 2 * depth) + "x\n",
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };
}
