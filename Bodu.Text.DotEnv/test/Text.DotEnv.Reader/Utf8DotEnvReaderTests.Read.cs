// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvReaderTests.Read.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.DotEnv.Reader;

namespace Bodu.Text.DotEnv.Reader;

/// <summary>
/// Contains the member backbone tests for <see cref="Utf8DotEnvReader.Read" />, verifying the token stream produced
/// for representative DotEnv inputs.
/// </summary>
[TestClass]
public partial class Utf8DotEnvReaderTests
{
    /// <summary>
    /// Reads every token from the supplied source and returns a compact <c>Kind:Value</c> transcript.
    /// </summary>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>The token transcript.</returns>
    private static List<string> Transcribe(string source, DotEnvReaderOptions options = default) =>
        Transcribe(Encoding.UTF8.GetBytes(source), options);

    /// <summary>
    /// Reads every token from the supplied source bytes, which need not be valid UTF-8, and returns a compact
    /// <c>Kind:Value</c> transcript.
    /// </summary>
    /// <param name="bytes">The DotEnv source bytes.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>The token transcript.</returns>
    private static List<string> Transcribe(byte[] bytes, DotEnvReaderOptions options = default)
    {
        var reader = new Utf8DotEnvReader(bytes, options);
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                DotEnvTokenType.PropertyName => $"Name:{reader.GetString()}",
                DotEnvTokenType.String => $"String:{reader.GetString()}",
                DotEnvTokenType.Comment => $"Comment:{reader.GetString()}",
                _ => reader.TokenType.ToString(),
            });
        }

        return tokens;
    }

    /// <summary>
    /// Reads every entry from the supplied source as <c>KEY=value</c> text, prefixed with <c>export</c> and a space
    /// when the entry carried the prefix.
    /// </summary>
    /// <param name="source">The DotEnv source text.</param>
    /// <returns>The entries, in source order.</returns>
    private static List<string> ReadEntryTexts(string source)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(source);
        var reader = new Utf8DotEnvReader(bytes);
        var entries = new List<string>();
        string key = string.Empty;

        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.PropertyName)
                key = reader.CurrentIsExport ? "export " + reader.GetString() : reader.GetString();
            else if (reader.TokenType == DotEnvTokenType.String)
                entries.Add($"{key}={reader.GetString()}");
        }

        return entries;
    }

    /// <summary>
    /// Verifies that a simple key/value assignment produces the framed property-name and string token stream.
    /// </summary>
    [TestMethod]
    public void Read_WhenSimpleAssignment_ShouldProduceFramedTokens()
    {
        List<string> tokens = Transcribe("HOST=localhost\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:HOST", "String:localhost", "EndObject" },
            tokens);
    }

    /// <summary>
    /// Verifies that an <c>export</c> prefix is stripped and the key/value pair is still surfaced.
    /// </summary>
    [TestMethod]
    public void Read_WhenExportPrefix_ShouldStripPrefixAndReadEntry()
    {
        List<string> tokens = Transcribe("export PORT=5432\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:PORT", "String:5432", "EndObject" },
            tokens);
    }

    /// <summary>
    /// Verifies that a double-quoted value has its quotes stripped and its escape sequences resolved.
    /// </summary>
    [TestMethod]
    public void Read_WhenDoubleQuotedValueWithEscapes_ShouldResolveEscapes()
    {
        List<string> tokens = Transcribe("MSG=\"a\\tb\\nc\"\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:MSG", "String:a\tb\nc", "EndObject" },
            tokens);
    }

    /// <summary>
    /// Verifies that a single-quoted value is treated literally, without escape processing.
    /// </summary>
    [TestMethod]
    public void Read_WhenSingleQuotedValue_ShouldTreatContentLiterally()
    {
        List<string> tokens = Transcribe("PATH='a\\tb'\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:PATH", "String:a\\tb", "EndObject" },
            tokens);
    }

    /// <summary>
    /// Verifies that a comment line is surfaced as a <see cref="DotEnvTokenType.Comment" /> token by default.
    /// </summary>
    [TestMethod]
    public void Read_WhenCommentLine_ShouldSurfaceCommentToken()
    {
        List<string> tokens = Transcribe("# a note\nK=v\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Comment: a note", "Name:K", "String:v", "EndObject" },
            tokens);
    }

    /// <summary>
    /// Verifies that an inline comment following whitespace terminates an unquoted value.
    /// </summary>
    [TestMethod]
    public void Read_WhenInlineComment_ShouldTerminateUnquotedValue()
    {
        List<string> tokens = Transcribe("K=value # trailing\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:K", "String:value", "EndObject" },
            tokens);
    }

    /// <summary>
    /// Verifies that a <c>#</c> separated from the <c>=</c> by whitespace starts an inline comment, so the entry's
    /// value is empty rather than the comment text.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    [TestMethod]
    [DataRow("one space", "KEY= # comment\n")]
    [DataRow("two spaces", "KEY=  # comment\n")]
    [DataRow("a tab", "KEY=\t# comment\n")]
    [DataRow("no final line feed", "KEY= # comment")]
    public void Read_WhenWhitespaceSeparatesTheAssignmentFromAHash_ShouldReadAnEmptyValue(string testName, string source)
    {
        _ = testName;

        List<string> tokens = Transcribe(source);

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:KEY", "String:", "EndObject" },
            tokens,
            string.Join(" | ", tokens));
    }

    /// <summary>
    /// Verifies that an entry whose value is only an inline comment does not swallow the entry on the next line.
    /// </summary>
    [TestMethod]
    public void Read_WhenAnEmptyValueIsFollowedByACommentAndAnotherEntry_ShouldReadBothEntries()
    {
        List<string> tokens = Transcribe("KEY= # comment\nOTHER=val\n");

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:KEY", "String:", "Name:OTHER", "String:val", "EndObject" },
            tokens,
            string.Join(" | ", tokens));
    }

    /// <summary>
    /// Verifies that a <c>#</c> with no whitespace before it stays part of an unquoted value, whether it opens the
    /// value or follows other text.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="value">The expected value.</param>
    [TestMethod]
    [DataRow("a hash opening the value", "KEY=#value\n", "#value")]
    [DataRow("a hash inside a URL", "KEY=http://host/#anchor\n", "http://host/#anchor")]
    public void Read_WhenAHashHasNoWhitespaceBeforeIt_ShouldKeepItInTheValue(string testName, string source, string value)
    {
        _ = testName;

        List<string> tokens = Transcribe(source);

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:KEY", $"String:{value}", "EndObject" },
            tokens,
            string.Join(" | ", tokens));
    }

    /// <summary>
    /// Verifies that only the first <c>#</c> with whitespace before it ends an unquoted value: each <c>#</c> before it
    /// stays in the value, whatever line ending follows the entry and whether one does, and the next entry is read.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="expected">The entries expected, as <c>KEY=value</c> text.</param>
    [TestMethod]
    [DataRow("a hash before a comment", "KEY=a#b #c\nNEXT=1\n", "KEY=a#b|NEXT=1")]
    [DataRow("two hashes before a comment", "KEY=a#b#c # d\nNEXT=1\n", "KEY=a#b#c|NEXT=1")]
    [DataRow("a hash opening the value", "KEY=#a #b\nNEXT=1\n", "KEY=#a|NEXT=1")]
    [DataRow("a carriage return", "KEY=a#b #c\rNEXT=1\r", "KEY=a#b|NEXT=1")]
    [DataRow("a CRLF", "KEY=a#b #c\r\nNEXT=1\r\n", "KEY=a#b|NEXT=1")]
    [DataRow("no line ending", "KEY=a#b #c", "KEY=a#b")]
    [DataRow("a hash ending the input", "KEY=a#", "KEY=a#")]
    [DataRow("a hash before a line ending", "KEY=a#\nNEXT=1\n", "KEY=a#|NEXT=1")]
    [DataRow("a comment holding hashes", "KEY=a #b#c #d\nNEXT=1\n", "KEY=a|NEXT=1")]
    [DataRow("a hash on the next line", "KEY=a\n#b\nNEXT=1 #c\n", "KEY=a|NEXT=1")]
    [DataRow("trailing whitespace before a comment", "KEY=a#b \t #c\nNEXT=1\n", "KEY=a#b|NEXT=1")]
    [DataRow("a hash after a character beyond ASCII", "KEY=é#b é #c\nNEXT=1\n", "KEY=é#b é|NEXT=1")]
    public void Read_WhenAValueHoldsHashesBeforeAComment_ShouldEndItAtTheFirstHashAfterWhitespace(string testName, string source, string expected)
    {
        _ = testName;

        List<string> entries = ReadEntryTexts(source);

        Assert.AreEqual(expected, string.Join("|", entries));
    }

    /// <summary>
    /// Verifies that a key holds every ASCII letter, digit and <c>_</c>, and ends at the first byte that is none of
    /// them, which, when it is neither whitespace nor <c>=</c>, makes the entry malformed.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="expected">The entries expected, as <c>KEY=value</c> text, or <c>throws</c>.</param>
    [TestMethod]
    [DataRow("every class of key byte", "_aZ09_zA9=1\n", "_aZ09_zA9=1")]
    [DataRow("a one-byte key", "a=1\n", "a=1")]
    [DataRow("a long key", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_=1\n", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_=1")]
    [DataRow("a key ending at the input's end", "KEY", "throws")]
    [DataRow("a key ending at a dot", "KEY.x=1\n", "throws")]
    [DataRow("a key ending at a hyphen", "KEY-x=1\n", "throws")]
    [DataRow("a key ending at a character beyond ASCII", "KEYé=1\n", "throws")]
    [DataRow("a key ending at the bytes before the brackets", "KEY@=1\n", "throws")]
    [DataRow("a key ending at the bytes after the brackets", "KEY`=1\n", "throws")]
    [DataRow("a key ending at an opening brace", "KEY{=1\n", "throws")]
    [DataRow("a key ending at a bracket", "KEY[=1\n", "throws")]
    [DataRow("a key ending at whitespace", "KEY \t=1\n", "KEY=1")]
    public void Read_WhenAKeyEnds_ShouldEndItAtTheFirstByteAKeyCannotHold(string testName, string source, string expected)
    {
        _ = testName;

        string actual;
        try
        {
            actual = string.Join("|", ReadEntryTexts(source));
        }
        catch (DotEnvFormatException)
        {
            actual = "throws";
        }

        Assert.AreEqual(expected, actual);
    }

    /// <summary>
    /// Verifies that <c>export</c> is a prefix only when whitespace follows it, so that a key that begins with it, or
    /// is it, is read as a key, and that a key beginning with another letter is read whole.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="expected">The entries expected, as <c>KEY=value</c> text.</param>
    [TestMethod]
    [DataRow("the prefix", "export KEY=1\n", "export KEY=1")]
    [DataRow("a key beginning with the word", "exporter=1\n", "exporter=1")]
    [DataRow("the word as the key", "export=1\n", "export=1")]
    [DataRow("a key that is a prefix of the word", "exp=1\n", "exp=1")]
    [DataRow("a key beginning with e", "enabled=1\n", "enabled=1")]
    [DataRow("the prefix before a key that begins with it", "export exporter=1\n", "export exporter=1")]
    public void Read_WhenAnEntryBeginsWithExport_ShouldTakeItAsAPrefixOnlyBeforeWhitespace(string testName, string source, string expected)
    {
        _ = testName;

        List<string> entries = ReadEntryTexts(source);

        Assert.AreEqual(expected, string.Join("|", entries));
    }

    /// <summary>
    /// Verifies that a final block reports, token for token, what the full grammar reports for every entry at the edges
    /// of the form a final block reads in one pass: keys that begin with <c>e</c> or are the <c>export</c> word, values
    /// that open with a quote, with each whitespace character or with a byte beyond ASCII, that end with whitespace or a
    /// byte beyond ASCII, that hold a <c>#</c>, or are empty, under every line ending and at the end of the input.
    /// </summary>
    /// <remarks>
    /// The full grammar's transcript is that of a block that is not the last, which holds every line of the input, each
    /// with its line ending, and is never read in one pass.
    /// </remarks>
    [TestMethod]
    public void Read_WhenAFinalBlockHoldsEntriesAtTheEdgesOfTheSimplestForm_ShouldReadThemAsTheFullGrammarDoes()
    {
        string[] keys = ["a", "e", "E", "exp", "export", "exporter", "_e", "KEY_1"];
        string[] values =
        [
            string.Empty, "v", "\"q\"", "'q'", " v", "\tv", "\vv", "\fv", "v ", "v\t", "v\v", "v\f", "\u00A0v", "v\u00A0",
            "\u3000v", "v\u3000", "\u00E9", "a\u00E9b", "#", "#a", "a#b", "a #b", "a\t#b", "=v", "v=w", "a b", "0", "-1.5e3",
        ];
        string[] lineEndings = ["\n", "\r\n", "\r"];
        DotEnvReaderOptions[] options =
        [
            default,
            new DotEnvReaderOptions { DisallowExportPrefix = true },
            new DotEnvReaderOptions { DisallowInlineComments = true },
        ];
        var failures = new List<string>();

        foreach (DotEnvReaderOptions option in options)
        {
            foreach (string key in keys)
            {
                foreach (string value in values)
                {
                    foreach (string lineEnding in lineEndings)
                    {
                        foreach (string separator in new[] { "=", " =", "= " })
                        {
                            byte[] input = Encoding.UTF8.GetBytes(key + separator + value + lineEnding + "NEXT=1" + lineEnding);
                            List<string> expected = DotEnvReaderTranscript.ReadInBlocks(input, option, [input.Length]);
                            List<string> actual = DotEnvReaderTranscript.ReadWhole(input, option);
                            if (!expected.SequenceEqual(actual))
                                failures.Add($"[{Encoding.UTF8.GetString(input).Replace("\r", "\\r").Replace("\n", "\\n")}]: [{string.Join(" | ", actual)}], expected [{string.Join(" | ", expected)}]");
                        }
                    }
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    /// <summary>
    /// Verifies that with inline comments disallowed, a <c>#</c> after the whitespace that follows <c>=</c> stays part
    /// of the value.
    /// </summary>
    [TestMethod]
    public void Read_WhenInlineCommentsAreDisallowed_ShouldKeepAHashAfterTheAssignmentInTheValue()
    {
        List<string> tokens = Transcribe("KEY= # comment\n", new DotEnvReaderOptions { DisallowInlineComments = true });

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:KEY", "String:# comment", "EndObject" },
            tokens,
            string.Join(" | ", tokens));
    }

    /// <summary>
    /// Verifies that a whitespace character other than space and tab is whitespace wherever the reader skips or trims
    /// whitespace: before a key, on a blank line, before a comment, after <c>export</c>, around <c>=</c>, after an
    /// unquoted value, and before an inline <c>#</c>.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="whitespace">The whitespace character, one to three UTF-8 bytes long.</param>
    [TestMethod]
    [DataRow("form feed", "\f")]
    [DataRow("vertical tab", "\v")]
    [DataRow("no-break space", " ")]
    [DataRow("ideographic space", "　")]
    public void Read_WhenWhitespaceIsNotSpaceOrTab_ShouldTreatItAsWhitespaceInEveryPosition(string testName, string whitespace)
    {
        _ = testName;
        string w = whitespace;
        (string Position, string Source, string Expected)[] cases =
        [
            ("before a key", $"{w}KEY=value\n", "KEY=value"),
            ("on a blank line", $"{w}\nKEY=value\n", "KEY=value"),
            ("before a comment", $"{w}# note\nKEY=value\n", "KEY=value"),
            ("after export", $"export{w}KEY=value\n", "export KEY=value"),
            ("before =", $"KEY{w}=value\n", "KEY=value"),
            ("after =", $"KEY={w}value\n", "KEY=value"),
            ("after an unquoted value", $"KEY=value{w}\n", "KEY=value"),
            ("before an inline #", $"KEY=value{w}# note\n", "KEY=value"),
            ("between = and an inline #", $"KEY={w}# note\n", "KEY="),
            ("in every position at once", $"{w}export{w}KEY{w}={w}value{w}#{w}note{w}\n", "export KEY=value"),
        ];
        var problems = new List<string>();

        foreach ((string position, string source, string expected) in cases)
        {
            try
            {
                List<string> entries = ReadEntryTexts(source);
                if (entries.Count != 1 || entries[0] != expected)
                    problems.Add($"{position}: read [{string.Join(", ", entries)}], expected [{expected}]");
            }
            catch (DotEnvFormatException ex)
            {
                problems.Add($"{position}: threw {ex.Message}");
            }
        }

        Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// Verifies that text other than whitespace and a comment after a closing quote throws
    /// <see cref="DotEnvFormatException" /> at the first byte of that text, rather than being dropped or kept.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="line">The expected 1-based line number of the text.</param>
    /// <param name="column">The expected 1-based column number of the text.</param>
    /// <param name="offset">The expected zero-based byte offset of the text.</param>
    [TestMethod]
    [DataRow("text right after a double quote", "KEY=\"value\"junk\n", 1, 12, 11)]
    [DataRow("a comma right after a single quote", "a='b',c\n", 1, 6, 5)]
    [DataRow("a third quote after the closing quote", "EV_DNE=\"a\"b\"\n", 1, 11, 10)]
    [DataRow("a word after whitespace", "TOKEN=\"abc\" oops\n", 1, 13, 12)]
    [DataRow("a second quoted word after whitespace", "KEY=\"a\" \"b\"\n", 1, 9, 8)]
    [DataRow("text after a value that spans lines", "KEY=\"a\nb\"junk\n", 2, 3, 9)]
    [DataRow("text after a single quote on a later line", "A=1\nB='x'y\n", 2, 6, 9)]
    public void Read_WhenTextFollowsAClosingQuote_ShouldThrowDotEnvFormatExceptionAtTheText(string testName, string source, int line, int column, int offset)
    {
        _ = testName;

        DotEnvFormatException ex = Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = Transcribe(source);
        });

        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(column, ex.ColumnNumber, "ColumnNumber");
        Assert.AreEqual(offset, ex.Offset, "Offset");
    }

    /// <summary>
    /// Verifies that whitespace, a comment, a line ending or the end of the input after a closing quote leaves the
    /// quoted value as it is.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    [TestMethod]
    [DataRow("a comment after a space", "KEY=\"value\" # comment\n")]
    [DataRow("a comment right after the quote", "KEY=\"value\"#comment\n")]
    [DataRow("a comment after a single quote and a tab", "KEY='value'\t# comment\n")]
    [DataRow("trailing spaces", "KEY=\"value\"   \n")]
    [DataRow("a trailing no-break space", "KEY=\"value\" \n")]
    [DataRow("a CRLF line ending", "KEY='value' \r\n")]
    [DataRow("the end of the input", "KEY=\"value\"")]
    public void Read_WhenWhitespaceOrACommentFollowsAClosingQuote_ShouldReadTheQuotedValue(string testName, string source)
    {
        _ = testName;

        List<string> tokens = Transcribe(source);

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:KEY", "String:value", "EndObject" },
            tokens,
            string.Join(" | ", tokens));
    }

    /// <summary>
    /// Verifies that disallowing inline comments, which end unquoted values, still lets a comment follow a closing
    /// quote.
    /// </summary>
    [TestMethod]
    public void Read_WhenInlineCommentsAreDisallowed_ShouldStillAllowACommentAfterAClosingQuote()
    {
        List<string> tokens = Transcribe("KEY=\"value\" # comment\n", new DotEnvReaderOptions { DisallowInlineComments = true });

        CollectionAssert.AreEqual(
            new List<string> { "StartObject", "Name:KEY", "String:value", "EndObject" },
            tokens,
            string.Join(" | ", tokens));
    }

    /// <summary>
    /// Verifies that a double-quoted value resolves each escape in the documented set to its character, joins a line
    /// ending in a backslash to the next, and keeps the backslash of any other escape, octal-looking ones included.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="escape">The escape sequence, written between <c>x</c> and <c>y</c> in the value.</param>
    /// <param name="expected">The text the escape should read as.</param>
    [TestMethod]
    [DataRow("backslash", "\\\\", "\\")]
    [DataRow("single quote", "\\'", "'")]
    [DataRow("double quote", "\\\"", "\"")]
    [DataRow("bell", "\\a", "\a")]
    [DataRow("backspace", "\\b", "\b")]
    [DataRow("form feed", "\\f", "\f")]
    [DataRow("line feed", "\\n", "\n")]
    [DataRow("carriage return", "\\r", "\r")]
    [DataRow("tab", "\\t", "\t")]
    [DataRow("vertical tab", "\\v", "\v")]
    [DataRow("dollar", "\\$", "$")]
    [DataRow("line continuation", "\\\n", "")]
    [DataRow("line continuation after CRLF", "\\\r\n", "")]
    [DataRow("unknown letter", "\\z", "\\z")]
    [DataRow("unknown space", "\\ ", "\\ ")]
    [DataRow("octal-looking digits", "\\0123", "\\0123")]
    public void Read_WhenDoubleQuotedValueHasAnEscape_ShouldResolveOnlyTheDocumentedSet(string testName, string escape, string expected)
    {
        _ = testName;

        List<string> entries = ReadEntryTexts($"KEY=\"x{escape}y\"\n");

        Assert.AreEqual(1, entries.Count, string.Join(" | ", entries));
        Assert.AreEqual($"KEY=x{expected}y", entries[0]);
    }

    /// <summary>
    /// Verifies that the message for a key that starts with a character keys may not hold names that character as
    /// written, whatever its UTF-8 length.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="character">The character that starts the key.</param>
    [TestMethod]
    [DataRow("a one-byte character", "-")]
    [DataRow("a two-byte character", "é")]
    [DataRow("a three-byte character", "€")]
    [DataRow("a four-byte character", "\U0001F600")]
    public void Read_WhenKeyStartsWithACharacterKeysCannotHold_ShouldNameItInTheMessage(string testName, string character)
    {
        _ = testName;

        DotEnvFormatException ex = Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = Transcribe($"{character}KEY=1\n");
        });

        Assert.IsTrue(ex.Message.Contains($"'{character}'", StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that the message for a key that starts with a byte that does not begin a valid UTF-8 sequence names
    /// that byte in hexadecimal rather than decoding it as a character.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="value">The byte that starts the key.</param>
    /// <param name="named">The text the message should name.</param>
    [TestMethod]
    [DataRow("a byte that never starts a sequence", 0xFF, "'0xFF'")]
    [DataRow("a lead byte without its continuation", 0xC3, "'0xC3'")]
    [DataRow("a continuation byte", 0x80, "'0x80'")]
    public void Read_WhenKeyStartsWithAByteThatIsNotUtf8_ShouldNameTheByteInHex(string testName, int value, string named)
    {
        _ = testName;
        byte[] bytes = [(byte)value, .. "=1\n"u8];

        DotEnvFormatException ex = Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            var reader = new Utf8DotEnvReader(bytes);
            while (reader.Read())
            {
            }
        });

        Assert.IsTrue(ex.Message.Contains(named, StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that an empty document produces only the framing object tokens.
    /// </summary>
    [TestMethod]
    public void Read_WhenEmptyDocument_ShouldProduceOnlyFraming()
    {
        List<string> tokens = Transcribe(string.Empty);

        CollectionAssert.AreEqual(new List<string> { "StartObject", "EndObject" }, tokens);
    }

    /// <summary>
    /// Verifies that a key with no assignment operator throws <see cref="DotEnvFormatException" />.
    /// </summary>
    [TestMethod]
    public void Read_WhenMissingAssignment_ShouldThrowDotEnvFormatException()
    {
        Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = Transcribe("KEY\n");
        });
    }

    /// <summary>
    /// Verifies that an unterminated double-quoted value throws <see cref="DotEnvFormatException" />.
    /// </summary>
    [TestMethod]
    public void Read_WhenUnterminatedDoubleQuote_ShouldThrowDotEnvFormatException()
    {
        Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = Transcribe("K=\"open\n");
        });
    }

    /// <summary>
    /// Verifies that a rejected entry is reported at the line, the 1-based column and the byte offset of one position,
    /// the byte at which the reader found the error or the opening quote of an unterminated value, the column counted
    /// in bytes from the start of that position's line.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text.</param>
    /// <param name="line">The expected 1-based line number.</param>
    /// <param name="column">The expected 1-based column number.</param>
    /// <param name="offset">The expected zero-based byte offset.</param>
    [TestMethod]
    [DataRow("invalid key at the start of the first line", "=abc\n", 1, 1, 0)]
    [DataRow("missing assignment on the first line", "API KEY=abc\n", 1, 5, 4)]
    [DataRow("invalid key after the export prefix", "export -KEY=v\n", 1, 8, 7)]
    [DataRow("indented invalid key on a later line", "A=1\n  1KEY=v\n", 2, 3, 6)]
    [DataRow("missing assignment on a later line", "A=1\nB=2\nKEY value\n", 3, 5, 12)]
    [DataRow("missing assignment after a CRLF line ending", "A=1\r\nKEY value\r\n", 2, 5, 9)]
    [DataRow("missing assignment after a lone CR line ending", "A=1\rKEY value\r", 2, 5, 8)]
    [DataRow("missing assignment after a byte-order mark", "﻿KEY value\n", 1, 5, 7)]
    [DataRow("unterminated double quote at the end of the input", "KEY=\"abc", 1, 5, 4)]
    [DataRow("unterminated single quote on a later line", "A=1\nKEY=  'abc\n", 2, 7, 10)]
    public void Read_WhenEntryIsMalformed_ShouldReportTheLineColumnAndOffsetOfTheError(string testName, string source, int line, int column, int offset)
    {
        _ = testName;

        DotEnvFormatException ex = Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = Transcribe(source);
        });

        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(column, ex.ColumnNumber, "ColumnNumber");
        Assert.AreEqual(offset, ex.Offset, "Offset");
    }

    /// <summary>
    /// Verifies that an unterminated quoted value is reported at its opening quote, so that the line, the 1-based byte
    /// column and the byte offset all describe that one position, wherever the reader found the value unterminated.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="source">The DotEnv source text, whose unterminated value opens on line 2.</param>
    /// <param name="line">The expected 1-based line number of the opening quote.</param>
    /// <param name="column">The expected 1-based byte column of the opening quote.</param>
    /// <param name="offset">The expected zero-based byte offset of the opening quote.</param>
    [TestMethod]
    [DataRow("double quote at the end of the input", "A=1\nKEY=\"abc", 2, 5, 8)]
    [DataRow("double quote over the lines after it", "A=1\nKEY=\"abc\ndef\nB=2\n", 2, 5, 8)]
    [DataRow("double quote ending in a backslash", "A=1\nKEY=\"abc\\", 2, 5, 8)]
    [DataRow("double quote after export and spaces", "A=1\nexport  KEY = \"abc\n", 2, 15, 18)]
    [DataRow("double quote after a CR LF line", "A=1\r\nKEY=\"abc", 2, 5, 9)]
    [DataRow("single quote at a line feed", "A=1\nKEY='abc\nB=2\n", 2, 5, 8)]
    [DataRow("single quote at a lone CR", "A=1\nKEY='abc\rB=2\r", 2, 5, 8)]
    [DataRow("single quote at the end of the input", "A=1\nKEY='abc", 2, 5, 8)]
    public void Read_WhenQuotedValueIsUnterminated_ShouldReportTheOpeningQuote(string testName, string source, int line, int column, int offset)
    {
        _ = testName;

        DotEnvFormatException ex = Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = Transcribe(source);
        });

        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(column, ex.ColumnNumber, "ColumnNumber");
        Assert.AreEqual(offset, ex.Offset, "Offset");
    }

    /// <summary>
    /// Verifies that a million consecutive comment lines are read without exhausting the stack, whether the reader
    /// reports or skips them, and that the one entry after them is read.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="skipComments">Whether the reader skips comment lines instead of reporting them.</param>
    [TestMethod]
    [DataRow("comment lines reported", false)]
    [DataRow("comment lines skipped", true)]
    public void Read_WhenManyConsecutiveCommentLines_ShouldNotOverflowTheStack(string testName, bool skipComments)
    {
        _ = testName;
        byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("# comment\n", 1_000_000)) + "FOO=bar\n");
        var reader = new Utf8DotEnvReader(bytes, new DotEnvReaderOptions { SkipComments = skipComments });
        var entries = new List<string>();
        string? key = null;

        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.PropertyName)
                key = reader.GetString();
            else if (reader.TokenType == DotEnvTokenType.String)
                entries.Add($"{key}={reader.GetString()}");
        }

        CollectionAssert.AreEqual(new List<string> { "FOO=bar" }, entries);
    }

    /// <summary>
    /// Verifies that a quoted value of two million characters, longer than any entry bound the library declares, is
    /// read whole rather than cut short or dropped.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="quote">The quote character that delimits the value.</param>
    [TestMethod]
    [DataRow("double-quoted", "\"")]
    [DataRow("single-quoted", "'")]
    public void Read_WhenQuotedValueIsVeryLong_ShouldReturnWholeValue(string testName, string quote)
    {
        _ = testName;
        const int Length = 2_000_000;
        byte[] bytes = Encoding.UTF8.GetBytes($"KEY={quote}{new string('a', Length)}{quote}\n");
        var reader = new Utf8DotEnvReader(bytes);
        string? value = null;

        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.String)
                value = reader.GetString();
        }

        Assert.IsNotNull(value);
        Assert.AreEqual(Length, value.Length);
        Assert.IsFalse(value.AsSpan().ContainsAnyExcept('a'), "The value holds a character the input does not.");
    }
}
