// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.WriteString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that <see cref="Utf8YamlWriter.WriteString" /> emits the expected output and enforces its contract.
/// </summary>
public partial class Utf8YamlWriterTests
{
    /// <summary>
    /// Verifies that a root string scalar resembling a document marker is emitted quoted, so parsing the output yields
    /// the original string rather than a document marker.
    /// </summary>
    /// <param name="value">The string scalar to write at the document root.</param>
    [TestMethod]
    [DataRow("...")]
    [DataRow("---")]
    [DataRow("... n")]
    [DataRow("--- n")]
    public void WriteString_WhenResemblesDocumentMarker_ShouldQuoteSoItRoundTrips(string value)
    {
        string yaml = Write((Utf8YamlWriter w) => w.WriteString(value));

        using var doc = YamlDocument.Parse(yaml);
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.ValueKind, yaml);
        Assert.AreEqual(value, doc.RootElement.GetString(), yaml);
    }

    /// <summary>Verifies that a string which would resolve to another type is quoted.</summary>
    [TestMethod]
    public void WriteString_WhenAmbiguous_ShouldQuote()
    {
        string yaml = Write((Utf8YamlWriter w) =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("a");
            w.WriteString("123");
            w.WritePropertyName("b");
            w.WriteString("true");
            w.WritePropertyName("c");
            w.WriteString("no");
            w.WriteEndMapping();
        });

        Assert.AreEqual("a: \"123\"\nb: \"true\"\nc: \"no\"\n", yaml);
    }

    /// <summary>Verifies that a value containing special characters is double-quoted with escapes.</summary>
    [TestMethod]
    public void WriteString_WhenSpecialCharacters_ShouldEscape()
    {
        string yaml = Write((Utf8YamlWriter w) =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("text");
            w.WriteString("line1\nline2\ttab");
            w.WriteEndMapping();
        });

        Assert.AreEqual("text: \"line1\\nline2\\ttab\"\n", yaml);
    }

    /// <summary>
    /// Verifies that writing a second root value throws <see cref="InvalidOperationException" />.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenSecondRootValue_ShouldThrowInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new Utf8YamlWriter(buffer);
            writer.WriteString("first");
            writer.WriteString("second");
        });
    }

    /// <summary>
    /// Verifies that writing a string containing an unpaired surrogate throws <see cref="ArgumentException" />.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenUnpairedSurrogate_ShouldThrowArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new Utf8YamlWriter(buffer);
            writer.WriteString("\uD800");
        });
    }

    /// <summary>
    /// Verifies that the first and the later entries of mappings and sequences, nested in each other and at the root,
    /// are each written under their key or dash, the first after its container's lead.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenEntriesFollowTheFirst_ShouldWriteEachUnderItsKeyOrDash()
    {
        string yaml = Write(w =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("a");
            w.WriteString("one");
            w.WritePropertyName("b");
            w.WriteString("two");
            w.WritePropertyName("list");
            w.WriteStartSequence();
            w.WriteString("x");
            w.WriteString("q");
            w.WriteStartMapping();
            w.WritePropertyName("k");
            w.WriteString("v");
            w.WritePropertyName("l");
            w.WriteString("w");
            w.WriteEndMapping();
            w.WriteString("z");
            w.WriteEndSequence();
            w.WritePropertyName("c");
            w.WriteString("three");
            w.WriteEndMapping();
        });

        Assert.AreEqual("a: one\nb: two\nlist:\n  - x\n  - q\n  -\n    k: v\n    l: w\n  - z\nc: three\n", yaml);
    }

    /// <summary>
    /// Verifies that writing a value in a mapping whose entries have begun but which has no key pending throws
    /// <see cref="InvalidOperationException" /> and writes nothing of the line.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenStartedMappingHasNoPendingKey_ShouldThrowInvalidOperationException()
    {
        var buffer = new ArrayBufferWriter<byte>();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var writer = new Utf8YamlWriter(buffer);
            writer.WriteStartMapping();
            writer.WritePropertyName("a");
            writer.WriteString("one");
            writer.WriteString("two");
        });

        Assert.AreEqual("a: one\n", System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that writing a string whose unpaired surrogate follows printable ASCII, a colon or a number sign throws
    /// <see cref="ArgumentException" /> naming the <c>value</c> parameter before anything of the line is written.
    /// </summary>
    /// <param name="before">The printable text before the surrogate.</param>
    /// <param name="surrogate">The unpaired surrogate.</param>
    /// <param name="after">The text after the surrogate.</param>
    [TestMethod]
    [DataRow("ab", 0xD800, "")]
    [DataRow("a:", 0xD800, "")]
    [DataRow("a: ", 0xDC00, "b")]
    [DataRow("a#", 0xD800, "")]
    [DataRow("a #b", 0xDFFF, "")]
    [DataRow("\u00E9:", 0xD800, "")]
    public void WriteString_WhenUnpairedSurrogateFollowsPrintableAscii_ShouldThrowArgumentException(string before, int surrogate, string after)
    {
        string value = before + (char)surrogate + after;
        var buffer = new ArrayBufferWriter<byte>();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8YamlWriter(buffer);
            writer.WriteStartMapping();
            writer.WritePropertyName("k");
            writer.WriteString(value);
        });

        Assert.AreEqual("value", exception.ParamName);
        Assert.AreEqual(0, buffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a non-printable control character is emitted as a hex escape within a double-quoted scalar.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenControlCharacter_ShouldEscapeAsHex()
    {
        string value = "a" + (char)0x01 + "b";
        string yaml = Write((Utf8YamlWriter w) =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("c");
            w.WriteString(value);
            w.WriteEndMapping();
        });

        Assert.AreEqual("c: \"a\\x01b\"\n", yaml);
    }

    /// <summary>
    /// Verifies that a string that a YAML 1.2 or YAML 1.1 reader would read as another value when written plain is
    /// written quoted: a leading-zero decimal (an integer under YAML 1.2), a YAML 1.1 sexagesimal number, and the merge
    /// key <c>&lt;&lt;</c>.
    /// </summary>
    /// <param name="value">The string to write.</param>
    [TestMethod]
    [DataRow("019", DisplayName = "019")]
    [DataRow("08", DisplayName = "08")]
    [DataRow("0019", DisplayName = "0019")]
    [DataRow("-09", DisplayName = "-09")]
    [DataRow("1:1", DisplayName = "1:1")]
    [DataRow("190:20:30", DisplayName = "190:20:30")]
    [DataRow("-1:30", DisplayName = "-1:30")]
    [DataRow("1:30.5", DisplayName = "1:30.5")]
    [DataRow("<<", DisplayName = "<<")]
    public void WriteString_WhenPlainTextReadsAsAnotherValue_ShouldQuote(string value)
    {
        string yaml = Write((Utf8YamlWriter w) =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("a");
            w.WriteString(value);
            w.WriteEndMapping();
        });

        Assert.AreEqual("a: \"" + value + "\"\n", yaml);
    }

    /// <summary>
    /// Verifies that strings that begin with each character the plain test treats apart - a digit, a sign, a point,
    /// the null and boolean spellings' first letters, and the tilde - and strings that hold each character it searches
    /// for, are written as the replaced formatting wrote them, as mapping values, sequence entries and root scalars.
    /// </summary>
    /// <param name="value">The string to write.</param>
    [TestMethod]
    [DataRow("null")]
    [DataRow("Null")]
    [DataRow("nULL")]
    [DataRow("nul")]
    [DataRow("no")]
    [DataRow("No")]
    [DataRow("nope")]
    [DataRow("n")]
    [DataRow("N")]
    [DataRow("y")]
    [DataRow("yes")]
    [DataRow("YES")]
    [DataRow("yES")]
    [DataRow("on")]
    [DataRow("ON")]
    [DataRow("off")]
    [DataRow("Off")]
    [DataRow("ofF")]
    [DataRow("true")]
    [DataRow("TRUE")]
    [DataRow("tRUE")]
    [DataRow("false")]
    [DataRow("False")]
    [DataRow("fal")]
    [DataRow("~")]
    [DataRow("~x")]
    [DataRow("1")]
    [DataRow("1x")]
    [DataRow("+1")]
    [DataRow("+")]
    [DataRow(".5")]
    [DataRow(".inf")]
    [DataRow(".nan")]
    [DataRow(".")]
    [DataRow("0x1F")]
    [DataRow("1e3")]
    [DataRow("1_000")]
    [DataRow("12:30:45")]
    [DataRow("a: b")]
    [DataRow("a:b")]
    [DataRow("trailing:")]
    [DataRow("a #b")]
    [DataRow("a#b")]
    [DataRow("tab\tin")]
    [DataRow("del\u007F")]
    [DataRow("nel\u0085")]
    [DataRow(" nbsp")]
    [DataRow("quote\"in")]
    [DataRow("back\\slash")]
    [DataRow("\U0001F600")]
    [DataRow("")]
    public void WriteString_WhenFirstCharacterIsTreatedApart_ShouldWriteReferenceScalar(string value)
    {
        AssertWritesReferenceScalar(value);
    }

    /// <summary>
    /// Verifies that seeded random strings, drawn from the characters every rule of the plain test and of the escaping
    /// turns on, are written as the replaced formatting wrote them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteString_WhenSeededRandomStrings_ShouldWriteReferenceScalars()
    {
        var random = new Random(20261129);
        string[] pieces =
        [
            "a", "Z", "n", "y", "t", "f", "o", "N", "~", "0", "1", "9", "+", "-", ".", "_", ":", "#", " ", "\t", "\n", "\r",
            "\0", "\u0001", "\u001F", "\u007F", "\u0085", "\u009F", " ", "\"", "\\", "'", "<", "?", "!", "&", "*",
            "é", "", "￿", "\U0001F600", "ull", "es", "rue", "alse", "ff", "inf", "nan",
        ];

        for (int i = 0; i < 20_000; i++)
        {
            var text = new System.Text.StringBuilder();
            int count = random.Next(6);
            for (int j = 0; j < count; j++)
                text.Append(pieces[random.Next(pieces.Length)]);

            AssertWritesReferenceScalar(text.ToString());
        }
    }

    /// <summary>
    /// Verifies that strings either side of the printable ASCII range, U+0020 to U+007E, which the writer decides
    /// without searching for surrogates or controls, and printable ASCII strings holding each character the plain test
    /// turns on, are written as the replaced formatting wrote them.
    /// </summary>
    /// <param name="value">The string to write.</param>
    [TestMethod]
    [DataRow("a\u001Fb")]
    [DataRow("\u001Fab")]
    [DataRow("ab\u001F")]
    [DataRow("a b")]
    [DataRow("a~b")]
    [DataRow("~ab")]
    [DataRow("ab~")]
    [DataRow("a\u007Fb")]
    [DataRow("ab\u007F")]
    [DataRow("a\u0080b")]
    [DataRow("a b")]
    [DataRow("a ")]
    [DataRow(" a")]
    [DataRow("a😀b")]
    [DataRow("a:b")]
    [DataRow("a: b")]
    [DataRow("a:")]
    [DataRow("a:: b")]
    [DataRow("a#b")]
    [DataRow("a #b")]
    [DataRow("a# b")]
    [DataRow("#a")]
    [DataRow("a ")]
    [DataRow(" a")]
    [DataRow("...")]
    [DataRow("... a")]
    [DataRow("...a")]
    [DataRow(".a")]
    [DataRow("--- a")]
    [DataRow("<<")]
    [DataRow("<<a")]
    [DataRow("a<<")]
    [DataRow("1:30")]
    [DataRow("1:30:a")]
    [DataRow("http://example.com/a#b")]
    [DataRow("a:\u0080")]
    [DataRow("a:\u00E9 b")]
    [DataRow("a#\u001F")]
    [DataRow("a #\u007F")]
    [DataRow("a: \uD83D\uDE00")]
    [DataRow("\u00E9:a")]
    [DataRow("\u00E9 #a")]
    [DataRow("a:b\u0085")]
    [DataRow("a#b:c d")]
    [DataRow("a#b: c")]
    public void WriteString_WhenPrintableAsciiBoundary_ShouldWriteReferenceScalar(string value)
    {
        AssertWritesReferenceScalar(value);
    }

    /// <summary>
    /// Verifies that strings beginning with a digit, a sign or a decimal point and holding a character just inside or
    /// just outside the characters of every numeric form, which decide whether the scalar must be resolved, are
    /// written as the replaced formatting wrote them.
    /// </summary>
    /// <param name="value">The string to write.</param>
    [TestMethod]
    [DataRow("1g")]
    [DataRow("1G")]
    [DataRow("1h")]
    [DataRow("1z")]
    [DataRow("1T")]
    [DataRow("1X")]
    [DataRow("1O")]
    [DataRow("1B")]
    [DataRow("1x")]
    [DataRow("1o")]
    [DataRow("1i")]
    [DataRow("1n")]
    [DataRow("1I")]
    [DataRow("1N")]
    [DataRow("1a")]
    [DataRow("1F")]
    [DataRow("1_")]
    [DataRow("1/2")]
    [DataRow("1,2")]
    [DataRow("1é")]
    [DataRow("+.inf")]
    [DataRow("-.Inf")]
    [DataRow("+.INF")]
    [DataRow(".NaN")]
    [DataRow(".NAN")]
    [DataRow("-.nan")]
    [DataRow(".nAn")]
    [DataRow("0o17")]
    [DataRow("0O17")]
    [DataRow("0o18")]
    [DataRow("-0o17")]
    [DataRow("0x1F")]
    [DataRow("0X1F")]
    [DataRow("0x1g")]
    [DataRow("-0x1F")]
    [DataRow("0b101")]
    [DataRow("0B101")]
    [DataRow("0b102")]
    [DataRow("+0b1_0")]
    [DataRow("1e5")]
    [DataRow("1E5")]
    [DataRow("1.5e-3")]
    [DataRow("1.5f")]
    [DataRow("1_000.5")]
    [DataRow("._5")]
    [DataRow("-_1")]
    [DataRow("9223372036854775807")]
    [DataRow("9223372036854775808")]
    [DataRow("-9223372036854775808")]
    [DataRow("2024-01-02")]
    [DataRow("2024-01-02T03:04:05Z")]
    [DataRow("12345678-1234-1234-1234-123456789012")]
    [DataRow("1e123456-1234-1234-1234-123456789abc")]
    [DataRow("0.0.0.0")]
    [DataRow("1-2")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow(".")]
    [DataRow("..")]
    public void WriteString_WhenNumericFormBoundary_ShouldWriteReferenceScalar(string value)
    {
        AssertWritesReferenceScalar(value);
    }

    /// <summary>
    /// Verifies that seeded random strings of printable ASCII characters only, drawn from the characters and spellings
    /// every rule of the plain test turns on, are written as the replaced formatting wrote them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteString_WhenSeededPrintableAsciiStrings_ShouldWriteReferenceScalars()
    {
        var random = new Random(20261130);
        string[] pieces =
        [
            "a", "Z", "n", "y", "t", "f", "o", "N", "Y", "T", "F", "O", "~", "0", "1", "5", "6", "9", "+", "-", ".", "_",
            ":", "#", " ", "\"", "\\", "'", "<", "?", "!", "&", "*", "%", "@", "`", "|", ">", ",", "[", "]", "{", "}",
            "e", "E", "x", "X", "b", "B", "g", "G", "i", "I", "inf", "Inf", "nan", "NaN", "ull", "ULL", "es", "ES", "rue",
            "alse", "ff", "FF", "0x", "0o", "0b", "...", "---", "<<", ":0", ":5", ":59", ":60", "e+", "e-", "2024-01-02",
            "T12", "Z",
        ];

        for (int i = 0; i < 40_000; i++)
        {
            var text = new System.Text.StringBuilder();
            int count = random.Next(7);
            for (int j = 0; j < count; j++)
                text.Append(pieces[random.Next(pieces.Length)]);

            AssertWritesReferenceScalar(text.ToString());
        }
    }

    /// <summary>
    /// Verifies that a double-quoted value written a piece at a time - longer than the 4,096 characters written through
    /// one span - is written as the replaced formatting wrote it, with a surrogate pair or an escape either side of the
    /// boundary.
    /// </summary>
    /// <param name="length">The length of the text before the character at the boundary.</param>
    /// <param name="boundary">The character, or pair, written at the boundary.</param>
    [TestMethod]
    [DataRow(4094, "\U0001F600")]
    [DataRow(4095, "\U0001F600")]
    [DataRow(4096, "\U0001F600")]
    [DataRow(4095, "\n")]
    [DataRow(4096, "\n")]
    [DataRow(4097, "\u0001")]
    [DataRow(8191, "\U0001F600")]
    [DataRow(8192, "\"")]
    [DataRow(12_000, "")]
    public void WriteString_WhenQuotedValueIsWrittenInPieces_ShouldWriteReferenceScalar(int length, string boundary)
    {
        AssertWritesReferenceScalar("\"" + new string('q', length - 1) + boundary + new string('r', 10) + "\U0001F600");
    }

    /// <summary>
    /// Asserts that a string is written as <see cref="YamlScalarReference" /> formats it, as a mapping value, a sequence
    /// entry, a root scalar and a mapping key, and formatted so by <see cref="Utf8YamlWriter.TryFormatStringScalar" />.
    /// </summary>
    /// <param name="value">The string.</param>
    private static void AssertWritesReferenceScalar(string value)
    {
        string scalar = YamlScalarReference.Format(value);
        bool implicitKey = scalar.Count(c => !char.IsLowSurrogate(c)) <= YamlLimits.MaxImplicitKeyLength;

        Assert.AreEqual(implicitKey ? scalar + ": 1\n" : "? " + scalar + "\n: 1\n", Write(w =>
        {
            w.WriteStartMapping();
            w.WritePropertyName(value);
            w.WriteInteger(1);
            w.WriteEndMapping();
        }), value);

        Assert.AreEqual("k: " + scalar + "\n", Write(w =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("k");
            w.WriteString(value);
            w.WriteEndMapping();
        }), value);

        Assert.AreEqual("- " + scalar + "\n", Write(w =>
        {
            w.WriteStartSequence();
            w.WriteString(value);
            w.WriteEndSequence();
        }), value);

        Assert.AreEqual(scalar + "\n", Write(w => w.WriteString(value)), value);
        Assert.IsTrue(Utf8YamlWriter.TryFormatStringScalar(value, out string? formatted));
        Assert.AreEqual(scalar, formatted, value);
    }
}
