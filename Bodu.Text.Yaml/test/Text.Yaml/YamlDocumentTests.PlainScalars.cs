// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.PlainScalars.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Document;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies plain-scalar parsing rules: the indicators a plain scalar cannot begin with, the colon and hash indicator
/// boundaries, multi-line folding, and empty (null) mapping values.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>Verifies that a colon without a following space stays within a plain scalar (a URL).</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenColonHasNoFollowingSpace_ShouldStayInPlainScalar()
    {
        using var doc = YamlDocument.Parse("url: http://example.com\n");
        Assert.AreEqual("http://example.com", doc.RootElement.GetProperty("url").GetString());
    }

    /// <summary>Verifies that a hash without a preceding space does not start a comment.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenHashHasNoPrecedingSpace_ShouldNotStartComment()
    {
        using var doc = YamlDocument.Parse("text: hash#tag\n");
        Assert.AreEqual("hash#tag", doc.RootElement.GetProperty("text").GetString());
    }

    /// <summary>Verifies that a space before a hash starts a comment that truncates the value.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenSpacePrecedesHash_ShouldTruncateAtComment()
    {
        using var doc = YamlDocument.Parse("text: hello # comment\n");
        Assert.AreEqual("hello", doc.RootElement.GetProperty("text").GetString());
    }

    /// <summary>Verifies that a multi-line plain scalar folds continuation lines into spaces.</summary>
    [TestMethod]
    public void Parse_WhenMultiLinePlain_ShouldFold()
    {
        using var doc = YamlDocument.Parse("text: this is\n  a long value\n");
        Assert.AreEqual("this is a long value", doc.RootElement.GetProperty("text").GetString());
    }

    /// <summary>Verifies that an empty mapping value resolves to null.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenMappingValueEmpty_ShouldResolveToNull()
    {
        using var doc = YamlDocument.Parse("key:\nother: value\n");
        Assert.AreEqual(YamlValueKind.Null, doc.RootElement.GetProperty("key").ValueKind);
        Assert.AreEqual("value", doc.RootElement.GetProperty("other").GetString());
    }

    /// <summary>Verifies that an explicit key with an empty value resolves to null.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenExplicitKeyHasEmptyValue_ShouldResolveToNull()
    {
        using var doc = YamlDocument.Parse("? key\n:\n");
        Assert.AreEqual(YamlValueKind.Null, doc.RootElement.GetProperty("key").ValueKind);
    }

    /// <summary>
    /// Verifies that a plain scalar in block context cannot begin with an indicator that YAML reserves there, nor with
    /// <c>-</c>, <c>?</c> or <c>:</c> followed by a space.
    /// </summary>
    /// <param name="yaml">A document whose plain scalar begins with an indicator.</param>
    [TestMethod]
    [DataRow("]", DisplayName = "a closing bracket")]
    [DataRow("}", DisplayName = "a closing brace")]
    [DataRow("- ]", DisplayName = "a closing bracket as a sequence entry")]
    [DataRow("a: }", DisplayName = "a closing brace as a mapping value")]
    [DataRow("a: ? b", DisplayName = "a question mark and a space as a mapping value")]
    [DataRow("a: : b", DisplayName = "a colon and a space as a mapping value")]
    [DataRow("a: @b", DisplayName = "a commercial at")]
    [DataRow("a: `b", DisplayName = "a grave accent")]
    public void Parse_WhenBlockPlainScalarStartsWithIndicator_ShouldThrowYamlFormatException(string yaml)
    {
        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });
    }

    /// <summary>
    /// Verifies that a plain scalar in flow context cannot begin with an indicator that YAML reserves there, nor with
    /// <c>-</c>, <c>?</c> or <c>:</c> followed by a space or a flow indicator.
    /// </summary>
    /// <param name="yaml">A flow collection whose plain scalar begins with an indicator.</param>
    [TestMethod]
    [DataRow("[ |a ]", DisplayName = "a vertical bar")]
    [DataRow("[ >a ]", DisplayName = "a greater-than sign")]
    [DataRow("[ %a ]", DisplayName = "a percent sign")]
    [DataRow("[ @a ]", DisplayName = "a commercial at")]
    [DataRow("[ `a ]", DisplayName = "a grave accent")]
    [DataRow("{ a: ? b }", DisplayName = "a question mark and a space as a mapping value")]
    [DataRow("[ -, a ]", DisplayName = "a hyphen before a comma")]
    public void Parse_WhenFlowPlainScalarStartsWithIndicator_ShouldThrowYamlFormatException(string yaml)
    {
        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });
    }

    /// <summary>
    /// Verifies that <c>-</c>, <c>?</c> and <c>:</c> may begin a plain scalar when a character that could continue
    /// the scalar follows them, in block and flow context.
    /// </summary>
    /// <param name="yaml">A document whose plain scalars begin with those indicators.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("- -a\n- ?a\n- :a\n", """["-a","?a",":a"]""", DisplayName = "block context")]
    [DataRow("[ -a, ?a, :a ]", """["-a","?a",":a"]""", DisplayName = "flow context")]
    public void Parse_WhenPlainScalarStartsWithIndicatorAndSafeCharacter_ShouldReadIt(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that an implicit mapping key, first or later in its mapping, cannot begin with an indicator that cannot
    /// begin a plain scalar, nor with <c>-</c> followed by a space.
    /// </summary>
    /// <param name="yaml">A document with an implicit key that begins with an indicator.</param>
    [TestMethod]
    [DataRow(",foo: bar", DisplayName = "a comma, first key")]
    [DataRow("@foo: bar", DisplayName = "a commercial at, first key")]
    [DataRow("`foo: bar", DisplayName = "a grave accent, first key")]
    [DataRow("k: v\n%foo: bar", DisplayName = "a percent sign, later key")]
    [DataRow("k: v\n|foo: bar", DisplayName = "a vertical bar, later key")]
    [DataRow("k: v\n>foo: bar", DisplayName = "a greater-than sign, later key")]
    [DataRow("k: v\n]foo: bar", DisplayName = "a closing bracket, later key")]
    [DataRow("k: v\n}foo: bar", DisplayName = "a closing brace, later key")]
    [DataRow("k: v\n- : bar", DisplayName = "a dash and a space, later key")]
    [DataRow("- k: v\n  @foo: bar", DisplayName = "a commercial at, later key of a nested mapping")]
    [DataRow("&a @foo: bar", DisplayName = "a commercial at after an anchor")]
    public void Parse_WhenImplicitKeyStartsWithIndicator_ShouldThrowYamlFormatException(string yaml)
    {
        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });
    }

    /// <summary>
    /// Verifies that an implicit key may begin with <c>-</c>, <c>?</c> or <c>:</c> followed by a character that could
    /// continue a plain scalar, and that a value indicator at the start of an entry is an empty key.
    /// </summary>
    /// <param name="yaml">A document with such keys.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("k: v\n-a: 1\n?a: 2\n:a: 3\n", """{"k":"v","-a":1,"?a":2,":a":3}""", DisplayName = "safe characters")]
    [DataRow("k: v\n: bar\n", """{"k":"v","":"bar"}""", DisplayName = "an empty key")]
    public void Parse_WhenImplicitKeyStartsWithIndicatorAndSafeCharacter_ShouldReadIt(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a tab never counts as indentation in a plain scalar's continuation line: a line indented by too
    /// few spaces before a tab ends the scalar, and its tab is then rejected as indentation.
    /// </summary>
    /// <param name="yaml">A document whose plain scalar is followed by a tab-indented line.</param>
    [TestMethod]
    [DataRow(" - foo\n \t- bar\n", DisplayName = "a sequence entry after a space and a tab")]
    [DataRow("- a\n\tb\n", DisplayName = "a sequence entry's scalar")]
    [DataRow("a: b\n\tc\n", DisplayName = "a mapping value")]
    [DataRow("key:\n  a\n\tb\n", DisplayName = "a mapping value on the next line")]
    public void Parse_WhenTabIndentsPlainContinuation_ShouldThrowYamlFormatException(string yaml)
    {
        Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });
    }

    /// <summary>
    /// Verifies that a tab after a continuation line's indentation spaces is separation, so the line continues the
    /// plain scalar.
    /// </summary>
    /// <param name="yaml">A document whose plain scalar continues after spaces and a tab.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("- a\n \tb\n", """["a b"]""", DisplayName = "a sequence entry's scalar")]
    [DataRow("a: b\n \tc\n", """{"a":"b c"}""", DisplayName = "a mapping value")]
    public void Parse_WhenTabFollowsContinuationIndentation_ShouldContinueScalar(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a plain scalar ends at a following line indented less than its continuation lines must be, at the
    /// end of the input after a line break, and at a blank line or comment line that such a line follows, in every line
    /// break style.
    /// </summary>
    /// <param name="yaml">A document whose plain scalar is followed by a line that ends it.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("a: b\nc: d\n", """{"a":"b","c":"d"}""", DisplayName = "a less indented entry, LF")]
    [DataRow("a: b\r\nc: d", """{"a":"b","c":"d"}""", DisplayName = "a less indented entry, CRLF")]
    [DataRow("a: b\rc: d", """{"a":"b","c":"d"}""", DisplayName = "a less indented entry, CR")]
    [DataRow("a:\n  b: c\nd: e\n", """{"a":{"b":"c"},"d":"e"}""", DisplayName = "an outer entry")]
    [DataRow("a:\n  b: c\n  d: e\n", """{"a":{"b":"c","d":"e"}}""", DisplayName = "a sibling entry")]
    [DataRow("a: b\n", """{"a":"b"}""", DisplayName = "the end of the input after LF")]
    [DataRow("a: b\r\n", """{"a":"b"}""", DisplayName = "the end of the input after CRLF")]
    [DataRow("a: b\r", """{"a":"b"}""", DisplayName = "the end of the input after CR")]
    [DataRow("- b\n- c\n", """["b","c"]""", DisplayName = "a sequence entry")]
    [DataRow("a: b\n\nc: d\n", """{"a":"b","c":"d"}""", DisplayName = "a blank line")]
    [DataRow("a: b\n  \nc: d\n", """{"a":"b","c":"d"}""", DisplayName = "a line of spaces")]
    [DataRow("a: b\n# c\nd: e\n", """{"a":"b","d":"e"}""", DisplayName = "a comment line")]
    public void Parse_WhenALessIndentedLineFollowsAPlainScalar_ShouldEndTheScalar(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a line indented exactly as far as a plain scalar's continuation lines must be, or further,
    /// continues the scalar, after a blank line too, and that a top-level scalar continues at any indentation.
    /// </summary>
    /// <param name="yaml">A document whose plain scalar continues on a following line.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("a: b\n c\n", """{"a":"b c"}""", DisplayName = "a mapping value, LF")]
    [DataRow("a: b\r\n c\r\n", """{"a":"b c"}""", DisplayName = "a mapping value, CRLF")]
    [DataRow("a: b\r c\r", """{"a":"b c"}""", DisplayName = "a mapping value, CR")]
    [DataRow("a:\n  b: c\n   d\n", """{"a":{"b":"c d"}}""", DisplayName = "a nested mapping value")]
    [DataRow("a: b\n    c\n", """{"a":"b c"}""", DisplayName = "a line indented further")]
    [DataRow("- b\n c\n", """["b c"]""", DisplayName = "a sequence entry")]
    [DataRow("a: b\n\n c\n", """{"a":"b\nc"}""", DisplayName = "after a blank line")]
    [DataRow("b\nc\n", "\"b c\"", DisplayName = "a top-level scalar")]
    [DataRow("a: b\n  c:d\n  e::f\n", """{"a":"b c:d e::f"}""", DisplayName = "lines holding colons before text")]
    public void Parse_WhenALineReachesTheContinuationIndentation_ShouldContinueTheScalar(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a block mapping entry whose key and value are plain scalars on one line is read as written,
    /// whatever the key and value begin with, hold and end in, however they are separated, and whatever follows the
    /// line.
    /// </summary>
    /// <param name="yaml">A document of block mapping entries on one line each.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("a: b\n", """{"a":"b"}""", DisplayName = "a word")]
    [DataRow("key: Product number 7\n", """{"key":"Product number 7"}""", DisplayName = "words separated by spaces")]
    [DataRow("_a: _b\n1: 2\n", """{"_a":"_b","1":2}""", DisplayName = "an underscore and a digit")]
    [DataRow("a: -1\nb: +2\nc: .5\nd: -.5\n", """{"a":-1,"b":2,"c":0.5,"d":-0.5}""", DisplayName = "signs and decimal points")]
    [DataRow("a: -x\nb: .x\nc: ~\n", """{"a":"-x","b":".x","c":null}""", DisplayName = "indicators that begin a plain scalar")]
    [DataRow("a: null\nb: true\nc: 0x1F\nd: 1e3\n", """{"a":null,"b":true,"c":31,"d":1000}""", DisplayName = "resolved values")]
    [DataRow("a:  b\n", """{"a":"b"}""", DisplayName = "two spaces after the indicator")]
    [DataRow("a:\tb\n", """{"a":"b"}""", DisplayName = "a tab after the indicator")]
    [DataRow("a: b  \nc: d\t\n", """{"a":"b","c":"d"}""", DisplayName = "trailing white space")]
    [DataRow("a  : b\nc\t: d\n", """{"a":"b","c":"d"}""", DisplayName = "white space before the indicator")]
    [DataRow("a: b#c\n", """{"a":"b#c"}""", DisplayName = "a number sign in the value")]
    [DataRow("a: b #c\n", """{"a":"b"}""", DisplayName = "a comment after the value")]
    [DataRow("a: b\t#c\n", """{"a":"b"}""", DisplayName = "a comment after a tab")]
    [DataRow("a: b:c\n", """{"a":"b:c"}""", DisplayName = "a colon in the value")]
    [DataRow("a: b::c\nd: e:f:g\n", """{"a":"b::c","d":"e:f:g"}""", DisplayName = "colons before text")]
    [DataRow("a: b:#c\n", """{"a":"b:#c"}""", DisplayName = "a colon before a number sign")]
    [DataRow("a: b # c:\n", """{"a":"b"}""", DisplayName = "a comment that ends in a colon")]
    [DataRow("a: http://x.org/p?q#f\n", """{"a":"http://x.org/p?q#f"}""", DisplayName = "a URL")]
    [DataRow("a: http://x:80/\n", """{"a":"http://x:80/"}""", DisplayName = "a URL with a port")]
    [DataRow("a:b: c\na#b: d\na b: e\n", """{"a:b":"c","a#b":"d","a b":"e"}""", DisplayName = "a colon, a number sign and a space in the key")]
    [DataRow("a: b", """{"a":"b"}""", DisplayName = "the end of the input")]
    [DataRow("a: b\r\nc: d\r\n", """{"a":"b","c":"d"}""", DisplayName = "CRLF")]
    [DataRow("a: b\n  c\nd: e\n", """{"a":"b c","d":"e"}""", DisplayName = "a continuation line")]
    [DataRow("a: b\n\n  c\n", """{"a":"b\nc"}""", DisplayName = "a blank line and a continuation line")]
    [DataRow("x:\n  a: b\n  c: d\ne: f\n", """{"x":{"a":"b","c":"d"},"e":"f"}""", DisplayName = "a nested mapping")]
    public void Parse_WhenAMappingEntryIsAPlainKeyAndValueOnOneLine_ShouldReadThemAsWritten(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a block sequence entry whose value is a plain scalar on the dash's line is read as written, whatever
    /// the value begins with, holds and ends in, however it is separated from the dash, and whatever follows the line.
    /// </summary>
    /// <param name="yaml">A document of block sequence entries.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("- a\n- b\n", """["a","b"]""", DisplayName = "words")]
    [DataRow("- Product number 7\n", """["Product number 7"]""", DisplayName = "words separated by spaces")]
    [DataRow("- -1\n- +2\n- .5\n- _\n", """[-1,2,0.5,"_"]""", DisplayName = "signs, a decimal point and an underscore")]
    [DataRow("- -x\n- .x\n", """["-x",".x"]""", DisplayName = "indicators that begin a plain scalar")]
    [DataRow("-  a\n", """["a"]""", DisplayName = "two spaces after the dash")]
    [DataRow("-\ta\n", """["a"]""", DisplayName = "a tab after the dash")]
    [DataRow("- a  \n- b\t\n", """["a","b"]""", DisplayName = "trailing white space")]
    [DataRow("- a:b\n", """["a:b"]""", DisplayName = "a colon in the value")]
    [DataRow("- a: b\n", """[{"a":"b"}]""", DisplayName = "a compact mapping")]
    [DataRow("- a:\n- b:", """[{"a":null},{"b":null}]""", DisplayName = "a colon that ends the line and the input")]
    [DataRow("- a#b\n", """["a#b"]""", DisplayName = "a number sign in the value")]
    [DataRow("- a #b\n", """["a"]""", DisplayName = "a comment after the value")]
    [DataRow("- a", """["a"]""", DisplayName = "the end of the input")]
    [DataRow("- a\r\n- b\r\n", """["a","b"]""", DisplayName = "CRLF")]
    [DataRow("- a\n  b\n- c\n", """["a b","c"]""", DisplayName = "a continuation line")]
    [DataRow("- a\n -b\n", """["a -b"]""", DisplayName = "a continuation line that begins with a dash")]
    [DataRow("x:\n- a\n- b\ny: c\n", """{"x":["a","b"],"y":"c"}""", DisplayName = "a sequence at its key's column")]
    [DataRow("- - a\n  - b\n", """[["a","b"]]""", DisplayName = "a nested compact sequence")]
    public void Parse_WhenASequenceEntryIsAPlainValueOnOneLine_ShouldReadItAsWritten(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }

    /// <summary>
    /// Verifies that a value indicator inside a plain value, a colon followed by white space, a line break or the end of
    /// the input, is rejected where it stands, with its line, column and offset, on the value's first line or on a
    /// continuation line, after other entries, node properties, comments and a document marker too.
    /// </summary>
    /// <param name="yaml">
    /// A document whose plain value holds a colon followed by white space, a line break or the end of the input.
    /// </param>
    /// <param name="line">The line of the colon.</param>
    /// <param name="column">The column of the colon.</param>
    /// <param name="offset">The byte offset of the colon.</param>
    [TestMethod]
    [DataRow("a: b: c\n", 1, 5, 4, DisplayName = "a mapping value")]
    [DataRow("x: 1\na: b: c\n", 2, 5, 9, DisplayName = "a later mapping value")]
    [DataRow("a: b:\tc\n", 1, 5, 4, DisplayName = "a colon before a tab")]
    [DataRow("- a: b: c\n", 1, 7, 6, DisplayName = "a compact mapping value")]
    [DataRow("a: b: \n", 1, 5, 4, DisplayName = "a colon before a space that ends the line")]
    [DataRow("a: b:\n", 1, 5, 4, DisplayName = "a colon before a line feed")]
    [DataRow("a: b:", 1, 5, 4, DisplayName = "a colon at the end of the input")]
    [DataRow("a: b:\r\n", 1, 5, 4, DisplayName = "a colon before a carriage return and line feed")]
    [DataRow("a: b:\r", 1, 5, 4, DisplayName = "a colon before a carriage return")]
    [DataRow("a: b:\nc: d:", 1, 5, 4, DisplayName = "colons that end a line and the input")]
    [DataRow("x: 1\na: b:\n", 2, 5, 9, DisplayName = "a later mapping value that ends in a colon")]
    [DataRow("- a: b:\n", 1, 7, 6, DisplayName = "a compact mapping value that ends in a colon")]
    [DataRow("a: b::\n", 1, 6, 5, DisplayName = "a colon after a colon")]
    [DataRow("a: b:c:\n", 1, 7, 6, DisplayName = "a colon after a colon in the value")]
    [DataRow("a: b :\n", 1, 6, 5, DisplayName = "a colon after a space")]
    [DataRow("a: b#:\n", 1, 6, 5, DisplayName = "a colon after a number sign")]
    [DataRow("a: !!str b:\n", 1, 11, 10, DisplayName = "a tagged value")]
    [DataRow("a: &x b:\n", 1, 8, 7, DisplayName = "an anchored value")]
    [DataRow("a: b # c:\nd: e:\n", 2, 5, 14, DisplayName = "a value after a comment that ends in a colon")]
    [DataRow("a: b:\n  c: d\n", 1, 5, 4, DisplayName = "a colon before a more indented entry")]
    [DataRow("a: b:\nc0: 0\nc1: 1\nc2: 2\nc3: 3\nc4: 4\nc5: 5\nc6: 6\nc7: 7\nc8: 8\nc9: 9\n", 1, 5, 4, DisplayName = "a colon before a line feed, ten entries before the end")]
    [DataRow("a: b:\r\nc0: 0\r\nc1: 1\r\nc2: 2\r\nc3: 3\r\nc4: 4\r\nc5: 5\r\nc6: 6\r\nc7: 7\r\nc8: 8\r\nc9: 9\r\n", 1, 5, 4, DisplayName = "a colon before a carriage return and line feed, ten entries before the end")]
    [DataRow("a: b\n  c:\n", 2, 4, 8, DisplayName = "a continuation line")]
    [DataRow("a: b\n  c:", 2, 4, 8, DisplayName = "a continuation line that ends the input")]
    [DataRow("a: b\n  c:\r\n", 2, 4, 8, DisplayName = "a continuation line, CRLF")]
    [DataRow("a: b\n\n  c:\n", 3, 4, 9, DisplayName = "a continuation line after a blank line")]
    [DataRow("a:\n  b\n  c:\n", 3, 4, 10, DisplayName = "the second line of a value that begins after its key's line")]
    [DataRow("- a\n  b:\n", 2, 4, 7, DisplayName = "a sequence entry's continuation line")]
    [DataRow("foo\nbar:\n", 2, 4, 7, DisplayName = "a top-level scalar's continuation line")]
    [DataRow("--- foo\nbar:\n", 2, 4, 11, DisplayName = "a continuation line after a document start marker")]
    public void Parse_WhenAPlainValueHoldsAValueIndicator_ShouldReportTheIndicator(string yaml, int line, int column, int offset)
    {
        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            using var document = YamlDocument.Parse(yaml);
        });

        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(column, ex.ColumnNumber, "ColumnNumber");
        Assert.AreEqual(offset, ex.Offset, "Offset");
    }

    /// <summary>
    /// Verifies that a colon that ends a key, with or without a value, in a block or flow collection, or that ends the
    /// text of a quoted scalar or a line of a block scalar, where a plain value could not end in one, is read as
    /// written.
    /// </summary>
    /// <param name="yaml">A document with a colon that ends a key or a quoted or block scalar.</param>
    /// <param name="expected">The document expected, as JSON.</param>
    [TestMethod]
    [DataRow("b:", """{"b":null}""", DisplayName = "a key at the end of the input")]
    [DataRow("b:\n  c: d", """{"b":{"c":"d"}}""", DisplayName = "a key before a nested mapping")]
    [DataRow("- b:\n- c:\n  d: e\n", """[{"b":null},{"c":null,"d":"e"}]""", DisplayName = "keys on a dash's line")]
    [DataRow("- b:c:\n", """[{"b:c":null}]""", DisplayName = "a key that holds a colon on a dash's line")]
    [DataRow("a: [b:\n]\n", """{"a":[{"b":null}]}""", DisplayName = "a key in a flow sequence")]
    [DataRow("{a: b,\n c:\n}\n", """{"a":"b","c":null}""", DisplayName = "a key in a flow mapping")]
    [DataRow("a: 'b:'\n", """{"a":"b:"}""", DisplayName = "a single-quoted value")]
    [DataRow("a: \"b:\"\n", """{"a":"b:"}""", DisplayName = "a double-quoted value")]
    [DataRow("a: |\n  b:\n  c:\n", """{"a":"b:\nc:\n"}""", DisplayName = "a literal block scalar")]
    [DataRow("a: >\n  b:\n  c:\n", """{"a":"b: c:\n"}""", DisplayName = "a folded block scalar")]
    public void Parse_WhenAColonEndsAKeyOrAQuotedOrBlockScalar_ShouldReadTheDocument(string yaml, string expected)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(expected, ToJson(document.RootElement));
    }
}
