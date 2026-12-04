// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SimpleBlockDocumentGenerator.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Yaml;

/// <summary>
/// Generates documents in, near and outside the simple block form that the parser reads in one pass, from a seed, so
/// that the tests can hold that reading to the general parse over many shapes.
/// </summary>
/// <remarks>
/// The documents nest block mappings and sequences by indentation, with keys and plain scalars drawn from pools that
/// cover every Boolean and null spelling of YAML 1.1 and 1.2, numbers at the edges of the 64-bit and double ranges, and
/// near-duplicate and duplicate keys; mappings hold key counts around the scan limits, lines run past the width the
/// reading examines at once, and some documents are mutated by a byte or construct outside the form.
/// </remarks>
internal static class SimpleBlockDocumentGenerator
{
    /// <summary>The plain scalars a value or item is drawn from.</summary>
    private static readonly string[] s_scalars =
    [
        "a", "abc", "Spring catalog", "SKU-000000", "Product number 0", "x_y", "_", "_x", "x_", "a b", "a  b", "a - b",
        "0", "1", "7", "-1", "+1", "-0", "+0", "00", "007", "08", "09", "010", "0x1F", "0X1F", "0xG", "0o17", "0o8", "0b101",
        "0b2", "1_000", "1__0", "_1", "1_", "123456789012345678", "1234567890123456789", "12345678901234567890",
        "9223372036854775807", "9223372036854775808", "-9223372036854775808", "-9223372036854775809", "+9223372036854775807",
        "-123456789012345678", "1.5", ".5", "-.5", "+.5", "5.", "1e5", "1E-5", "1.0e+10", "1e", "e1", "1.2.3", "1..2", "-", "1-2",
        "1+2", "+", ".", "-.", "+.", ".inf", "-.inf", "+.inf", ".Inf", ".INF", ".iNf", ".nan", ".NaN", ".NAN", "-.nan", ".Nan",
        "inf", "nan", "Infinity", "1.7976931348623157e308", "1e400", "-1e400", "5e-324", "1e-400", "0.1", "87.125", "0.3125",
        "12.5", "1_0.5", "1.5_0", "true", "True", "TRUE", "tRue", "false", "False", "FALSE", "fAlse", "yes", "Yes", "YES",
        "yEs", "no", "No", "NO", "nO", "on", "On", "ON", "oN", "off", "Off", "OFF", "oFF", "y", "Y", "n", "N", "null", "Null",
        "NULL", "nULL", "nul", "nulls", "None", "none", "2025-04-01T09:30:15.0000000+10:00", "2026-02-03T04:05:06.0000000Z",
        "12:30", "1:2", "a:b", "x:", "value:", "http://x.y/z?q=1#frag", "a#b", "C#", "a#", "a::b", "a :b", "a,b", "a[b]",
        "a{b}", "a'b", "a\"b", "a&b", "a*b", "a!b", "a|b", "a>b", "a%b", "a@b", "a`b", "rec-000123", "data-platform",
        "ap-southeast-2", "9876543210", "638000000000000000", "42", "3", "17", "12", "42405",
    ];

    /// <summary>The quoted scalars a value or item is drawn from: empty, looking like other types, holding indicators, with every escape and doubled apostrophes, and some that do not close on their line or hold an escape the decoding rejects.</summary>
    private static readonly string[] s_quotedScalars =
    [
        "\"\"", "''", "\"a\"", "'a'", "\"true\"", "\"123\"", "\"1.0\"", "\"null\"", "'yes'", "\"~\"", "\"a: b\"", "'a # b'",
        "\"- a\"", "\"a\\tb\"", "\"\\\"q\\\"\"", "'it''s'", "''''", "\"\\\\\"", "\"\\u263A\"", "\"\\x41\\x7f\\xFF\"",
        "\"\\uD83D\\uDE00\"", "\"\\U0001F600\"", "\"\\U0010FFFF\"", "\"\\0\\a\\b\\v\\f\\r\\e\\ \\/\\N\\_\\L\\P\\n\"",
        "\"\\q\"", "\"\\uDC00\"", "\"a\\\"", "\"open", "'open", "\"a\" b", "\"a\"#c", "'a'#c", "\"a\"  ", "'tail' ",
    ];

    /// <summary>The flow collections a value or item is drawn from: mostly empty, and some with spaces or content in them, or followed by more than a comment.</summary>
    private static readonly string[] s_flowCollections =
    [
        "[]", "{}", "[]", "{}", "[]", "{}", "[] # c", "{}  #", "[ ]", "{ }", "[v]", "{a: 1}", "[]x", "{} x", "[]#c", "[]]",
    ];

    /// <summary>The stems a key is drawn from.</summary>
    private static readonly string[] s_keyStems =
    [
        "a", "b", "key", "Key", "KEY", "key1", "key2", "k_1", "Name", "name", "Sku", "Quantity", "PriceCents", "x", "y", "z",
        "_", "_a", "1", "12", "007", "true", "null", "my key", "a-b", "a.b", "a/b", "longer key with spaces",
        "key_with_a_long_name_000000", "key_with_a_long_name_000001", "prefix_middle_one_suffix", "prefix_middle_two_suffix",
        "aaaaaaaabbbbbbbb", "aaaaaaaabbbbbbbc",
    ];

    /// <summary>The fragments a mutation inserts, each outside the simple block form or at its edge.</summary>
    private static readonly string[] s_insertions =
    [
        "\t", "\r", "#", " #c", "&a ", "*a", "!t ", "|", ">", "? ", "%", "[", "{", "'", "\"", "é", "---", "...", ": ", "- ",
        "  ", "\n", "<<: x\n", "\n  x\n", "[]", "{}", "]", "}", "\r\n", "\r\r",
    ];

    /// <summary>The line templates a line soup is drawn from.</summary>
    private static readonly string[] s_soupLines =
    [
        "k: v", "k:", "- v", "-", "- k: v", "- k:", "k: 1", "k: true", "k: null", "- 1", "k:  v", "k: v  ", "-  v", "k :v",
        "k: - v", "- - v", "k: v: w", "k: v #c", "#c", "k#: v", "k: a:b", "- a:b", "- a: b", "k:v", "v", "- ", "k: ", "k2: v",
        "k3: v", "k: k: v", "---", "--- ", "--- v", "---v", "...", "... ", "... v", "....", "# k: v", "- # c", "k: # c",
        "- v # c", "- k: v # c", "- k: # c", "k: v#c", "k: v # c: d", "--- # c", "... # c", "...# c", "\"k\": v", "k: \"v\"",
        "'k': 'v'", "- \"v\"", "- 'v'", "- \"k\": v", "- 'k':", "k: \"v\" # c", "k: \"open", "\"k\":v", "\"k\\t\": \"v\\n\"",
        "k: 'it''s'", "\"k\" : v", "k: \"\"", "- \"\"", "k: []", "k: {}", "- []", "- {}", "k: [] # c", "- k: {}", "\"k\": []",
        "k: [ ]", "k: [v]", "k: {}x", "k: [] v", "[]: v", "- []: v", "k: a[]b",
    ];

    /// <summary>The comments a line may hold or end with: empty, glued to their number sign or not, holding colons, number signs and dashes, and holding bytes the one-pass reading's prescan rejects.</summary>
    private static readonly string[] s_comments =
    [
        "#", "# c", "#c", "#  c ", "# a: b", "#a:b", "# a # b", "#: x", "# - x", "# key: value # more", "#---", "# ...",
        "# it's", "# \"q\"", "# [x]", "# {x}", "# a\\b", "# !x", "# &x", "# x > y",
    ];

    /// <summary>The document start markers a document may begin with, each alone on its line or not.</summary>
    private static readonly string[] s_startMarkers = ["---\n", "--- \n", "---\n\n", "--- v\n", "---v\n", "...\n"];

    /// <summary>The lines a document may end with, from a document marker on: markers alone, markers with content after them, and markers another document follows.</summary>
    private static readonly string[] s_endMarkers =
    [
        "---\n", "---", "--- \n", "--- v\n", "---\nk: v\n", "...\n", "...", "...  \n", "... v\n", "...\n---\n- v\n", "---v\n",
        " ---\n", "....\n",
    ];

    /// <summary>
    /// Generates a document that is mostly in the simple block form.
    /// </summary>
    /// <param name="random">The source of the document's choices.</param>
    /// <returns>The document's text.</returns>
    public static string Document(Random random)
    {
        var text = new StringBuilder();
        int unit = random.Next(4) switch { 0 => 1, 1 => 2, 2 => 2, _ => random.Next(1, 5) };
        int rootIndent = random.Next(10) == 0 ? random.Next(1, 4) : 0;
        int budget = random.Next(10) == 0 ? random.Next(200, 2000) : random.Next(1, 60);
        if (random.Next(2) == 0)
            AppendMapping(text, random, rootIndent, unit, 1, ref budget, null);
        else
            AppendSequence(text, random, rootIndent, unit, 1, ref budget);

        string document = text.ToString();
        if (random.Next(8) == 0)
            document = document.TrimEnd('\n');

        if (random.Next(12) == 0)
            document += new string(' ', random.Next(1, 4));

        // Comment lines before the first line and after the last, which may end the input without a line feed.
        if (random.Next(10) == 0)
            document = new string(' ', random.Next(0, 3)) + Comment(random) + "\n" + document;

        if (random.Next(10) == 0)
            document += (document.EndsWith('\n') ? string.Empty : "\n") + new string(' ', random.Next(0, 5)) + Comment(random) + (random.Next(2) == 0 ? "\n" : string.Empty);

        // Document markers: a start marker before the root, and a marker that ends the document, which another document
        // may follow.
        if (random.Next(8) == 0)
            document = s_startMarkers[random.Next(s_startMarkers.Length)] + document;

        if (random.Next(8) == 0)
            document = document.TrimEnd(' ') + (document.EndsWith('\n') ? string.Empty : "\n") + s_endMarkers[random.Next(s_endMarkers.Length)];

        if (random.Next(6) == 0)
            document = Mutate(random, document);

        // Line breaks of a carriage return and line feed, on every line or some.
        if (random.Next(8) == 0)
            document = WithCarriageReturns(document, random.Next(1, 4));

        return document;
    }

    /// <summary>
    /// Puts a carriage return before line feeds of a document, so that its lines end in a carriage return and line
    /// feed.
    /// </summary>
    /// <param name="document">The document's text.</param>
    /// <param name="every">The number of line feeds from one that gains a carriage return to the next, one for every line feed.</param>
    /// <returns>The changed text.</returns>
    public static string WithCarriageReturns(string document, int every)
    {
        var text = new StringBuilder(document.Length + (document.Length / 8));
        int lineFeeds = 0;
        foreach (char c in document)
        {
            if (c == '\n' && lineFeeds++ % every == 0)
                text.Append('\r');

            text.Append(c);
        }

        return text.ToString();
    }

    /// <summary>
    /// Generates a soup of lines drawn from templates at random columns, mostly near the simple block form.
    /// </summary>
    /// <param name="random">The source of the soup's choices.</param>
    /// <returns>The document's text.</returns>
    public static string Soup(Random random)
    {
        var text = new StringBuilder();
        int lines = random.Next(1, 14);
        for (int i = 0; i < lines; i++)
        {
            int column = random.Next(5) switch { 0 => 0, 1 => 2, 2 => 4, 3 => random.Next(0, 7), _ => 0 };
            string line = s_soupLines[random.Next(s_soupLines.Length)];
            if (line.StartsWith('k'))
                line = line.Replace("k", "k" + random.Next(4).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

            text.Append(' ', column).Append(line);
            if (i < lines - 1 || random.Next(2) == 0)
                text.Append('\n');

            if (random.Next(10) == 0)
                text.Append('\n');
        }

        return random.Next(6) == 0 ? WithCarriageReturns(text.ToString(), random.Next(1, 3)) : text.ToString();
    }

    /// <summary>
    /// Changes one place of a document: removes a byte, or inserts a fragment outside the simple block form or at its
    /// edge.
    /// </summary>
    /// <param name="random">The source of the change's choices.</param>
    /// <param name="document">The document's text.</param>
    /// <returns>The changed text.</returns>
    private static string Mutate(Random random, string document)
    {
        int at = random.Next(document.Length + 1);
        string insertion = s_insertions[random.Next(s_insertions.Length)];
        if (random.Next(3) == 0 && document.Length > 0)
            return document.Remove(at == document.Length ? at - 1 : at, 1);

        return document.Insert(at, insertion);
    }

    /// <summary>
    /// Draws a mapping's next key: mostly a fresh one, sometimes one that nearly repeats a key already drawn, and
    /// sometimes one that repeats it.
    /// </summary>
    /// <param name="random">The source of the key's choices.</param>
    /// <param name="used">The keys the mapping already holds.</param>
    /// <returns>The key.</returns>
    private static string Key(Random random, List<string> used)
    {
        int pick = random.Next(40);
        if (pick == 0 && used.Count > 0)
            return used[random.Next(used.Count)];

        if (pick == 1 && used.Count > 0)
            return used[random.Next(used.Count)] + (random.Next(2) == 0 ? "x" : "0");

        string stem = s_keyStems[random.Next(s_keyStems.Length)];
        string key = random.Next(3) == 0 ? stem : stem + used.Count.ToString(CultureInfo.InvariantCulture);

        // A quoted key, sometimes one whose text must be decoded, which may repeat a plain key by its text.
        return random.Next(10) switch
        {
            0 => "\"" + key + "\"",
            1 => "'" + key + "'",
            2 when random.Next(3) == 0 => "\"" + key + "\\t\"",
            3 when random.Next(3) == 0 => "'" + key + "''x'",
            4 when random.Next(3) == 0 => "\"" + key[..^1] + "\\x" + ((int)key[^1]).ToString("X2", CultureInfo.InvariantCulture) + "\"",
            _ => key,
        };
    }

    /// <summary>
    /// Draws a scalar: mostly plain, sometimes quoted, and sometimes a flow collection, mostly an empty one.
    /// </summary>
    /// <param name="random">The source of the scalar's choices.</param>
    /// <returns>The scalar.</returns>
    private static string Scalar(Random random) =>
        random.Next(6) switch
        {
            0 => "v" + random.Next(100000).ToString(CultureInfo.InvariantCulture),
            1 => s_quotedScalars[random.Next(s_quotedScalars.Length)],
            2 when random.Next(4) == 0 => s_flowCollections[random.Next(s_flowCollections.Length)],
            _ => s_scalars[random.Next(s_scalars.Length)],
        };

    /// <summary>
    /// Draws a comment.
    /// </summary>
    /// <param name="random">The source of the comment's choices.</param>
    /// <returns>The comment, from its number sign.</returns>
    private static string Comment(Random random) =>
        s_comments[random.Next(s_comments.Length)];

    /// <summary>
    /// Ends a line, sometimes with a comment after it.
    /// </summary>
    /// <param name="text">The document being built.</param>
    /// <param name="random">The source of the line's choices.</param>
    private static void EndLine(StringBuilder text, Random random)
    {
        if (random.Next(12) == 0)
            text.Append(' ', random.Next(1, 4)).Append(Comment(random));

        text.Append('\n');
    }

    /// <summary>
    /// Sometimes appends a blank line, empty or of spaces, or a comment line at any indentation.
    /// </summary>
    /// <param name="text">The document being built.</param>
    /// <param name="random">The source of the line's choices.</param>
    private static void AppendBlank(StringBuilder text, Random random)
    {
        if (random.Next(25) == 0)
            text.Append(' ', random.Next(0, 9)).Append('\n');
        else if (random.Next(25) == 0)
            text.Append(' ', random.Next(0, 9)).Append(Comment(random)).Append('\n');
    }

    /// <summary>
    /// Draws the number of entries of a mapping or items of a sequence, mostly a few, sometimes around the limits up to
    /// which the parse scans a mapping's keys, and sometimes many.
    /// </summary>
    /// <param name="random">The source of the count's choices.</param>
    /// <returns>The count.</returns>
    private static int EntryCount(Random random) =>
        random.Next(12) switch
        {
            0 => random.Next(11, 15),
            1 => random.Next(30, 36),
            2 => random.Next(60, 130),
            _ => random.Next(1, 6),
        };

    /// <summary>
    /// Appends a block mapping.
    /// </summary>
    /// <param name="text">The document being built.</param>
    /// <param name="random">The source of the mapping's choices.</param>
    /// <param name="indent">The column of the mapping's keys.</param>
    /// <param name="unit">The number of spaces each nesting level adds.</param>
    /// <param name="depth">The mapping's nesting depth, the root's being one.</param>
    /// <param name="budget">The number of entries the document may still hold.</param>
    /// <param name="compactPrefix">
    /// The spaces after the dash when the mapping begins on a sequence item's line, or <see langword="null" />.
    /// </param>
    private static void AppendMapping(StringBuilder text, Random random, int indent, int unit, int depth, ref int budget, string? compactPrefix)
    {
        int keys = EntryCount(random);
        var used = new List<string>();
        for (int i = 0; i < keys && budget > 0; i++)
        {
            budget--;
            AppendBlank(text, random);
            string key = Key(random, used);
            used.Add(key);
            if (i == 0 && compactPrefix is not null)
                text.Append(compactPrefix);
            else
                text.Append(' ', indent);

            text.Append(key);
            if (random.Next(20) == 0)
                text.Append(' ', random.Next(1, 3));

            text.Append(':');
            int kind = depth >= 66 ? 0 : random.Next(10);
            if (kind < 6)
            {
                text.Append(' ', random.Next(8) == 0 ? random.Next(2, 4) : 1).Append(Scalar(random));
                if (random.Next(20) == 0)
                    text.Append(' ', random.Next(1, 3));

                EndLine(text, random);
            }
            else if (kind == 6)
            {
                if (random.Next(5) == 0)
                    text.Append(' ', random.Next(1, 3));

                EndLine(text, random);
            }
            else if (kind == 7)
            {
                EndLine(text, random);
                AppendMapping(text, random, indent + unit, unit, depth + 1, ref budget, null);
            }
            else
            {
                EndLine(text, random);
                AppendSequence(text, random, indent + (kind == 8 && random.Next(3) == 0 ? 0 : unit), unit, depth + 1, ref budget);
            }
        }
    }

    /// <summary>
    /// Appends a block sequence.
    /// </summary>
    /// <param name="text">The document being built.</param>
    /// <param name="random">The source of the sequence's choices.</param>
    /// <param name="indent">The column of the sequence's dashes.</param>
    /// <param name="unit">The number of spaces each nesting level adds.</param>
    /// <param name="depth">The sequence's nesting depth, the root's being one.</param>
    /// <param name="budget">The number of entries the document may still hold.</param>
    private static void AppendSequence(StringBuilder text, Random random, int indent, int unit, int depth, ref int budget)
    {
        int items = EntryCount(random);
        for (int i = 0; i < items && budget > 0; i++)
        {
            budget--;
            AppendBlank(text, random);
            text.Append(' ', indent).Append('-');
            int kind = depth >= 66 ? 0 : random.Next(10);
            if (kind < 5)
            {
                text.Append(' ', random.Next(8) == 0 ? random.Next(2, 4) : 1).Append(Scalar(random));
                EndLine(text, random);
            }
            else if (kind == 5)
            {
                if (random.Next(4) == 0)
                    text.Append(' ', random.Next(1, 3));

                EndLine(text, random);
            }
            else if (kind == 6)
            {
                EndLine(text, random);
                AppendMapping(text, random, indent + unit + (random.Next(4) == 0 ? 1 : 0), unit, depth + 1, ref budget, null);
            }
            else if (kind == 7)
            {
                EndLine(text, random);
                AppendSequence(text, random, indent + unit, unit, depth + 1, ref budget);
            }
            else
            {
                int spaces = random.Next(6) == 0 ? random.Next(2, 4) : 1;
                AppendMapping(text, random, indent + 1 + spaces, unit, depth + 1, ref budget, new string(' ', spaces));
            }
        }
    }
}
