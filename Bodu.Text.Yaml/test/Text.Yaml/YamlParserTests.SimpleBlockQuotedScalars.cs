// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.SimpleBlockQuotedScalars.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Holds the one-pass reading of quoted scalars, as keys, values and items, to the general parse: every shape it reads
/// is read into the general parse's rows and decoded text, every escape the general parse's decoding accepts is read,
/// and every scalar it cannot read on its line, or whose escape the decoding rejects, is declined with nothing left
/// behind.
/// </summary>
public partial class YamlParserTests
{
    /// <summary>
    /// Verifies that a document holding quoted scalars on one line, double-quoted and single-quoted, as keys, values,
    /// items and the keys of mappings that begin on a dash's line, empty and not, with escapes and doubled apostrophes
    /// that must be decoded and without, with indicators inside them, and with spaces and comments after them, is read
    /// in one pass, under every option set, into the rows and decoded text the general parse produces for it.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: \"b\"\n")]
    [DataRow("a: 'b'\n")]
    [DataRow("a: \"\"\nb: ''\n")]
    [DataRow("a: \"true\"\nb: \"123\"\nc: \"1.0\"\nd: \"null\"\ne: \"\"\nf: 'yes'\n")]
    [DataRow("a: \"x: y # z\"\nb: 'x: y # z'\n")]
    [DataRow("a: \"b\\tc\\nd\\\"e\\\\f\"\n")]
    [DataRow("a: 'it''s'\nb: ''''\nc: 'a''''b'\n")]
    [DataRow("\"a\": 1\n'b': 2\n\"\": 3\n'c': 4\n")]
    [DataRow("a: ''\n'': 1\nb:\n  - \"\": 2\n    c: \"\"\n")]
    [DataRow("\"a b\": \"c d\"\n")]
    [DataRow("\"a\"   : 1\n'b'  :\n  - 2\n")]
    [DataRow("\"k\\x41\": 1\n'k''q': 2\n\"k\\u00e9\": 3\n")]
    [DataRow("\"k\\tq\":\n  \"n\\nm\": \"v\\tw\"\n  'o''p':\n    - '1''2'\n")]
    [DataRow("a: \"b\" # c\nb: 'c'   #d\n\"e\": \"f\"  # g: h\n")]
    [DataRow("a: \"b\"   \nc: 'd'  \n")]
    [DataRow("- \"a\"\n- 'b'\n- \"\"\n- \"\\u263A\"\n- 'c''d'\n")]
    [DataRow("- \"a\" # c\n- 'b'  #\n")]
    [DataRow("- \"k\": v\n  'l': \"w\"\n- 'm' : 1\n")]
    [DataRow("- \"k\":\n    - 1\n- \"k\\x2B\": # c\n    a: b\n")]
    [DataRow("- \"a: b\"\n- 'c # d'\n- \"e\" \n")]
    [DataRow("\"<<\": a\nb: c\n")]
    [DataRow("a:\n  '<<': b\n  c: d\n")]
    [DataRow("a:\n  \"b\": 1\n  c: \"d\"\n")]
    [DataRow("---\n\"a\": \"b\"\n...\n")]
    [DataRow("a: b\"c\nd: e'f\ng: h\\i\n'j': k\"\n")]
    [DataRow("a: \"x\"\nb: 'x'\nc: x\n")]
    [DataRow("k1: \"v\\\\\"\nk2: \"\\\\\"\nk3: \"\\\"\"\n")]
    public void TryParseSimpleBlockDocument_WhenTheDocumentHoldsQuotedScalars_ShouldReadTheRowsOfTheGeneralParse(string document)
    {
        Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, document), "The document was declined.");
        _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
    }

    /// <summary>
    /// Verifies that every escape of a double-quoted scalar, written in a key and in a value, is read in one pass into
    /// the rows and decoded text the general parse produces for it.
    /// </summary>
    /// <param name="escape">The escape, from its backslash.</param>
    [TestMethod]
    [DataRow("\\0")]
    [DataRow("\\a")]
    [DataRow("\\b")]
    [DataRow("\\t")]
    [DataRow("\\n")]
    [DataRow("\\v")]
    [DataRow("\\f")]
    [DataRow("\\r")]
    [DataRow("\\e")]
    [DataRow("\\ ")]
    [DataRow("\\\"")]
    [DataRow("\\/")]
    [DataRow("\\\\")]
    [DataRow("\\N")]
    [DataRow("\\_")]
    [DataRow("\\L")]
    [DataRow("\\P")]
    [DataRow("\\x00")]
    [DataRow("\\x41")]
    [DataRow("\\x7F")]
    [DataRow("\\xFF")]
    [DataRow("\\xaB")]
    [DataRow("\\u0000")]
    [DataRow("\\u0041")]
    [DataRow("\\u00E9")]
    [DataRow("\\u263A")]
    [DataRow("\\uD7FF")]
    [DataRow("\\uE000")]
    [DataRow("\\uFFFF")]
    [DataRow("\\uD83D\\uDE00")]
    [DataRow("\\uDBFF\\uDFFF")]
    [DataRow("\\U00000041")]
    [DataRow("\\U0001F600")]
    [DataRow("\\U0010FFFF")]
    public void TryParseSimpleBlockDocument_WhenADoubleQuotedScalarHoldsAnEscape_ShouldReadTheRowsOfTheGeneralParse(string escape)
    {
        foreach (string document in EscapeDocuments(escape))
        {
            Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), default, document), $"{document}: declined");
            _ = AssertReadsAsGeneralParseUnderEveryOption(document, document);
        }
    }

    /// <summary>
    /// Verifies that a 32-bit escape from <c>\U80000000</c> to <c>\UFFFFFFFF</c>, whose value is not a Unicode scalar
    /// value, in a key, a value and an item, is rejected by the general parse's decoding and declined by the one-pass
    /// reading under every option set with nothing left behind, rather than read as the character of its lowest byte
    /// (bslater/bodu#1405).
    /// </summary>
    /// <param name="escape">The escape, from its backslash.</param>
    [TestMethod]
    [DataRow("\\U80000000")]
    [DataRow("\\U80000041")]
    [DataRow("\\UFFFFFF41")]
    [DataRow("\\Uffffff41")]
    [DataRow("\\UFFFFFFFF")]
    public void TryParseSimpleBlockDocument_WhenA32BitEscapeIsPast7FFFFFFF_ShouldDeclineAsTheGeneralParseRejectsIt(string escape)
    {
        foreach (string document in EscapeDocuments(escape))
        {
            byte[] source = Encoding.UTF8.GetBytes(document);
            Assert.ThrowsExactly<YamlFormatException>(() =>
            {
                YamlParser.ParseGeneralDocument(CreateStore(source), YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);
            });

            foreach (YamlReaderOptions options in CrossCheckOptions)
            {
                YamlReaderStore store = CreateStore(source);
                bool read = YamlParser.TryParseSimpleBlockDocument(
                    store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

                Assert.IsFalse(read, $"{document}: read in one pass under options with maximum depth {options.EffectiveMaxDepth}.");
                Assert.AreEqual(0, store.RowCount, document);
                Assert.AreEqual(0, store.TextLength, document);
            }
        }
    }

    /// <summary>
    /// Verifies that the one-pass reading accepts a backslash followed by each byte value exactly when the general
    /// parse's decoding accepts the escape, and reads it into the general parse's rows, in a key and in a value.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenABackslashPrecedesAnyByte_ShouldReadExactlyTheEscapesTheGeneralParseAccepts()
    {
        for (int value = 0x20; value < 0x7F; value++)
        {
            string escape = "\\" + (char)value;
            if ((char)value is 'x' or 'u' or 'U')
                escape += new string('A', (char)value switch { 'x' => 2, 'u' => 4, _ => 8 });

            foreach (string document in EscapeDocuments(escape))
                AssertDecidedAsGeneralParse(document);
        }
    }

    /// <summary>
    /// Verifies that the one-pass reading accepts every 16-bit escape, every surrogate pair written as two of them, and
    /// every hexadecimal digit and non-digit in each digit position of the 8-bit, 16-bit and 32-bit escapes exactly
    /// when the general parse's decoding accepts them, and reads each it accepts into the general parse's rows.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseSimpleBlockDocument_WhenHexadecimalEscapesAreSwept_ShouldReadExactlyTheEscapesTheGeneralParseAccepts()
    {
        for (int unit = 0; unit <= 0xFFFF; unit++)
            AssertDecidedAsGeneralParse(string.Create(CultureInfo.InvariantCulture, $"k: \"a\\u{unit:X4}b\"\n"));

        for (int high = 0xD800; high <= 0xDBFF; high += 0x3F)
        {
            for (int low = 0xDB00; low <= 0xE100; low += 0x1F)
                AssertDecidedAsGeneralParse(string.Create(CultureInfo.InvariantCulture, $"k: \"\\u{high:x4}\\u{low:x4}\"\n"));
        }

        foreach (string escape in (string[])["\\x41", "\\u0041", "\\U00000041"])
        {
            for (int position = 2; position < escape.Length; position++)
            {
                for (int value = 0x20; value < 0x7F; value++)
                {
                    char[] chars = escape.ToCharArray();
                    chars[position] = (char)value;
                    foreach (string document in EscapeDocuments(new string(chars)))
                        AssertDecidedAsGeneralParse(document);
                }
            }
        }

        foreach (uint codePoint in (uint[])[0, 0x7F, 0x80, 0xD7FF, 0xD800, 0xDBFF, 0xDC00, 0xDFFF, 0xE000, 0x10FFFF, 0x110000, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, 0xFFFFFFFE, 0x0010FFFE])
            AssertDecidedAsGeneralParse(string.Create(CultureInfo.InvariantCulture, $"k: \"\\U{codePoint:X8}\"\n"));
    }

    /// <summary>
    /// Verifies that a document holding a quoted scalar the one-pass reading cannot read on its line, or one the general
    /// parse reads otherwise or rejects, is declined with neither rows nor decoded text left in the store: a scalar
    /// that spans lines, one not closed, one followed on its line by more than a comment, a comment glued to it, a key
    /// without a value indicator after it, an implicit key longer than YAML allows, a key that repeats another by its
    /// text, and an escape the decoding rejects.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    [TestMethod]
    [DataRow("a: \"b\n  c\"\n")]
    [DataRow("a: 'b\n  c'\n")]
    [DataRow("a: \"b\\\n  c\"\n")]
    [DataRow("a: \"b\n")]
    [DataRow("a: 'b''\n")]
    [DataRow("a: \"b\" c\n")]
    [DataRow("a: \"b\"\"c\"\n")]
    [DataRow("a: 'b' 'c'\n")]
    [DataRow("a: \"b\"#c\n")]
    [DataRow("a: 'b'#c\n")]
    [DataRow("\"a\":b\n")]
    [DataRow("\"a\" b: c\n")]
    [DataRow("\"a\"\n")]
    [DataRow("- \"a\" b\n")]
    [DataRow("- \"a\":b\n")]
    [DataRow("a: 1\n\"a\": 2\n")]
    [DataRow("\"a\": 1\na: 2\n")]
    [DataRow("'a': 1\n\"a\": 2\n")]
    [DataRow("\"k\\x41\": 1\nkA: 2\n")]
    [DataRow("kA: 1\n\"k\\x41\": 2\n")]
    [DataRow("'k''': 1\n\"k'\": 2\n")]
    [DataRow("\"\": 1\n'': 2\n")]
    [DataRow("a:\n  '': 1\n  b: 2\n  \"\": 3\n")]
    [DataRow("a: \"\\q\"\n")]
    [DataRow("a: \"\\x4\"\n")]
    [DataRow("a: \"\\uD800\"\n")]
    [DataRow("a: \"\\uDC00\"\n")]
    [DataRow("a: \"\\uD800\\u0041\"\n")]
    [DataRow("a: \"\\U00110000\"\n")]
    [DataRow("a: \"\\U0000D800\"\n")]
    [DataRow("\"\\q\": 1\n")]
    [DataRow("a: \"b\\\"\n")]
    public void TryParseSimpleBlockDocument_WhenAQuotedScalarIsReadOtherwise_ShouldDeclineAndLeaveNothing(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        foreach (YamlReaderOptions options in CrossCheckOptions)
        {
            YamlReaderStore store = CreateStore(source);
            bool read = YamlParser.TryParseSimpleBlockDocument(
                store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);

            Assert.IsFalse(read, $"The document was read under options with maximum depth {options.EffectiveMaxDepth}.");
            Assert.AreEqual(0, store.RowCount);
            Assert.AreEqual(0, store.TextLength);
        }
    }

    /// <summary>
    /// Verifies that a quoted key as long as an implicit key may be is read in one pass into the general parse's rows,
    /// and that one a byte longer is declined, for the general parse to reject.
    /// </summary>
    [TestMethod]
    public void TryParseSimpleBlockDocument_WhenAQuotedKeyIsAsLongAsAnImplicitKeyMayBe_ShouldReadItAndDeclineALongerOne()
    {
        foreach (char quote in (char[])['"', '\''])
        {
            // The key's characters are counted from its opening quote to its value indicator, spaces before it included.
            string atLimit = quote + new string('k', YamlLimits.MaxImplicitKeyLength - 3) + quote + " : v\n";
            string pastLimit = quote + new string('k', YamlLimits.MaxImplicitKeyLength - 2) + quote + " : v\n";
            Assert.IsTrue(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(atLimit), default, "at the limit"), $"{quote}: the key at the limit was declined.");
            Assert.IsFalse(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(pastLimit), default, "past the limit"), $"{quote}: the key past the limit was read.");
            Assert.IsFalse(AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes("- " + pastLimit), default, "item past the limit"), $"{quote}: the item key past the limit was read.");
        }
    }

    /// <summary>
    /// Verifies that a document whose early lines hold decoded quoted scalars and whose late line the one-pass reading
    /// declines is read by the general parse from its start, with the decoded text the general parse alone writes, and
    /// that a document read after it on the thread is read as the general parse reads it.
    /// </summary>
    [TestMethod]
    public void ParseDocument_WhenTheOnePassReadingDeclinesAfterDecodingQuotedScalars_ShouldReadAsTheGeneralParse()
    {
        string[] documents =
        [
            "\"k\\ta\": \"v\\nb\"\nc: 'd''e'\nf: g\n  h\n",
            "- \"\\u263A\"\n- 'it''s'\n- a: [1]\n",
            "\"k\\x41\": 1\nkA: 2\n",
            "a: \"b\\tc\"\nd: \"e\\q\"\n",
            "a: \"b\\tc\"\nd: \"e\n  f\"\n",
        ];

        foreach (string document in documents)
        {
            for (int round = 0; round < 3; round++)
            {
                byte[] source = Encoding.UTF8.GetBytes(document);
                YamlReaderStore both = CreateStore(source);
                YamlReaderStore general = CreateStore(source);
                Exception? bothError = null;
                Exception? generalError = null;
                try
                {
                    YamlParser.ParseDocument(both, YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);
                }
                catch (YamlFormatException exception)
                {
                    bothError = exception;
                }

                try
                {
                    YamlParser.ParseGeneralDocument(general, YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);
                }
                catch (YamlFormatException exception)
                {
                    generalError = exception;
                }

                Assert.AreEqual(generalError?.Message, bothError?.Message, document);
                if (generalError is YamlFormatException expected && bothError is YamlFormatException actual)
                {
                    Assert.AreEqual(expected.LineNumber, actual.LineNumber, document);
                    Assert.AreEqual(expected.ColumnNumber, actual.ColumnNumber, document);
                }
                else
                {
                    AssertStoresEqual(general, both, document);
                }

                // A document in the form, read after the declined one on the same thread.
                _ = AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes("\"x\\ty\": 'z'\n"), default, "after " + document);
            }
        }
    }

    /// <summary>
    /// Builds the documents an escape is read in: a double-quoted value, a double-quoted key, and a double-quoted item,
    /// each with text on both sides of the escape.
    /// </summary>
    /// <param name="escape">The escape, from its backslash.</param>
    /// <returns>The documents.</returns>
    private static string[] EscapeDocuments(string escape) =>
    [
        "k: \"a" + escape + "b\"\nl: 1\n",
        "\"a" + escape + "b\": 1\n\"c\": \"" + escape + "\"\n",
        "- \"" + escape + "\"\n- x\n",
    ];

    /// <summary>
    /// Asserts that the one-pass reading reads a document exactly when the general parse reads it without error, into
    /// the general parse's rows, and declines it otherwise.
    /// </summary>
    /// <param name="document">The document, a single line or two of simple lines but for an escape.</param>
    private static void AssertDecidedAsGeneralParse(string document)
    {
        byte[] source = Encoding.UTF8.GetBytes(document);
        bool generalReads = true;
        try
        {
            YamlParser.ParseGeneralDocument(CreateStore(source), YamlSpecVersion.V1_2, 64, YamlDuplicateKeyBehavior.Throw, YamlMergeKeyBehavior.Expand);
        }
        catch (YamlFormatException)
        {
            generalReads = false;
        }

        bool read = AssertReadsAsGeneralParse(source, default, document);
        Assert.AreEqual(generalReads, read, $"{document}: the general parse {(generalReads ? "reads" : "rejects")} it.");
    }
}
