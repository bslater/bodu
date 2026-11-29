// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.ScannedRuns.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the reader's classification of each byte in the runs it scans many bytes at a time - the source it
/// validates, plain and quoted scalars in block and flow context, block keys and comments - by moving one byte through
/// a run of plain characters long enough to span the widest vector, so that every byte value is seen at every position
/// of a vector and of the scalar tail after it.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>The number of plain characters around the byte moved through a scanned run.</summary>
    private const int ScannedRunLength = 72;

    /// <summary>
    /// Verifies that each byte that is not part of a context's syntax is classified as YAML 1.2 says at every position
    /// of a scalar or comment: tab and printable ASCII are read as content, a control character and a byte that is not
    /// valid UTF-8 on its own are rejected at that byte's offset.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="suffix">The text after the run.</param>
    /// <param name="syntax">The bytes the context gives a meaning to, which are left to the offset-invariance test.</param>
    /// <param name="expected">The token transcript of a document whose run is read as content, with <c>{0}</c> for the run.</param>
    /// <param name="edges">
    /// Whether the byte is also placed first and last in the run, which a plain scalar excludes: there a space or tab
    /// separates the scalar from its neighbors, and an indicator such as <c>&amp;</c>, <c>#</c> or <c>:</c> takes its
    /// syntactic meaning.
    /// </param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("a: ", "\n", "", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", false, DisplayName = "plain scalar")]
    [DataRow("- ", "\n", "", "StartSequence:|String:{0}|EndSequence:|", false, DisplayName = "block sequence entry")]
    [DataRow("a: '", "'\n", "'", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", true, DisplayName = "single-quoted scalar")]
    [DataRow("a: \"", "\"\n", "\"\\", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", true, DisplayName = "double-quoted scalar")]
    [DataRow("a: 1 #", "\n", "", "StartMapping:|PropertyName:a|Integer:1|EndMapping:|", true, DisplayName = "comment")]
    [DataRow("[", "]\n", ",[]{}", "StartSequence:|String:{0}|EndSequence:|", false, DisplayName = "flow sequence")]
    [DataRow("{a: ", "}\n", ",[]{}", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", false, DisplayName = "flow mapping value")]
    [DataRow("{", ": 1}\n", ",[]{}", "StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|", false, DisplayName = "flow mapping key")]
    [DataRow("[", ": 1]\n", ",[]{}", "StartSequence:|StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|EndSequence:|", false, DisplayName = "flow sequence implicit key")]
    [DataRow("[x\n  ", "]\n", ",[]{}", "StartSequence:|String:x {0}|EndSequence:|", false, DisplayName = "flow scalar continuation line")]
    [DataRow("a: [", "]\n", ",[]{}", "StartMapping:|PropertyName:a|StartSequence:|String:{0}|EndSequence:|EndMapping:|", false, DisplayName = "flow sequence in a block mapping")]
    [DataRow("[a, #", "\n]\n", "", "StartSequence:|String:a|EndSequence:|", true, DisplayName = "flow comment")]
    public void Read_WhenAContentByteIsScannedAtAnyOffset_ShouldClassifyItAsTheSpecificationDoes(string prefix, string suffix, string syntax, string expected, bool edges)
    {
        int first = edges ? 0 : 1;
        int last = edges ? ScannedRunLength : ScannedRunLength - 1;
        for (int value = 0; value < 256; value++)
        {
            if (value is '\n' or '\r' || syntax.Contains((char)value, StringComparison.Ordinal))
                continue;

            for (int offset = first; offset <= last; offset++)
            {
                byte[] input = BuildScannedRun(prefix, offset, [(byte)value], suffix);
                (string transcript, int? errorOffset) = ReadScannedRun(input);
                string label = string.Create(CultureInfo.InvariantCulture, $"byte 0x{value:X2} at offset {offset}");

                if (value == '\t' || value is >= 0x20 and < 0x7F)
                {
                    string run = new string('x', offset) + (char)value + new string('x', ScannedRunLength - offset);
                    Assert.AreEqual(string.Format(CultureInfo.InvariantCulture, expected, run), transcript, label);
                }
                else
                {
                    Assert.AreEqual(prefix.Length + offset, errorOffset, $"{label}: {transcript}");
                }
            }
        }
    }

    /// <summary>
    /// Verifies that every byte, including those a context gives a meaning to, gives the same outcome wherever it
    /// stands in a scanned run, apart from the plain characters around it: the same tokens, or the same error at the
    /// same distance from the byte or at the same place in the document.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="suffix">The text after the run.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("a: ", "\n", DisplayName = "plain scalar")]
    [DataRow("a: '", "'\n", DisplayName = "single-quoted scalar")]
    [DataRow("a: \"", "\"\n", DisplayName = "double-quoted scalar")]
    [DataRow("a: 1 #", "\n", DisplayName = "comment")]
    [DataRow("", ": 1\n", DisplayName = "block key")]
    [DataRow("- ", "\n", DisplayName = "block sequence entry")]
    [DataRow("\"", "\": 1\n", DisplayName = "double-quoted block key")]
    [DataRow("'", "': 1\n", DisplayName = "single-quoted block key")]
    [DataRow("a: &", " 1\n", DisplayName = "anchor name")]
    [DataRow("a: &x 1\nb: *", "\n", DisplayName = "alias name")]
    [DataRow("a: !", " 1\n", DisplayName = "shorthand tag")]
    [DataRow("a: !<", "> 1\n", DisplayName = "verbatim tag")]
    [DataRow("[", "]\n", DisplayName = "flow sequence")]
    [DataRow("{a: ", "}\n", DisplayName = "flow mapping value")]
    [DataRow("{k", ": 1}\n", DisplayName = "flow mapping key")]
    [DataRow("[", ": 1]\n", DisplayName = "flow sequence implicit key")]
    [DataRow("[x\n  ", "]\n", DisplayName = "flow scalar continuation line")]
    [DataRow("a: [", "]\n", DisplayName = "flow sequence in a block mapping")]
    [DataRow("- {a: ", "}\n", DisplayName = "flow mapping in a block sequence")]
    [DataRow("[a, #", "\n]\n", DisplayName = "flow comment")]
    public void Read_WhenAnyByteMovesThroughAScannedRun_ShouldGiveTheSameOutcomeAtEveryOffset(string prefix, string suffix)
    {
        for (int value = 0; value < 256; value++)
        {
            if (value == 'x')
                continue;

            string? reference = null;
            int? referenceRelative = null;
            int? referenceAbsolute = null;
            bool relative = true;
            bool absolute = true;
            for (int offset = 1; offset < ScannedRunLength; offset++)
            {
                byte[] input = BuildScannedRun(prefix, offset, [(byte)value], suffix);
                (string transcript, int? errorOffset) = ReadScannedRun(input);
                string outcome = transcript.Replace("x", string.Empty, StringComparison.Ordinal);
                int? fromByte = errorOffset - (prefix.Length + offset);

                if (reference is null)
                {
                    reference = outcome;
                    referenceRelative = fromByte;
                    referenceAbsolute = errorOffset;
                    continue;
                }

                string label = string.Create(CultureInfo.InvariantCulture, $"byte 0x{value:X2} at offset {offset}");
                Assert.AreEqual(reference, outcome, label);
                relative &= fromByte == referenceRelative;
                absolute &= errorOffset == referenceAbsolute;
            }

            Assert.IsTrue(relative || absolute, string.Create(CultureInfo.InvariantCulture, $"byte 0x{value:X2}: the error moved by other than the byte's own offset"));
        }
    }

    /// <summary>
    /// Verifies that a character of two, three or four UTF-8 bytes is read unchanged at every position of a scalar or
    /// key, whichever part of it falls on a vector boundary.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="suffix">The text after the run.</param>
    /// <param name="expected">The token transcript, with <c>{0}</c> for the run.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("a: ", "\n", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", DisplayName = "plain scalar")]
    [DataRow("a: '", "'\n", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", DisplayName = "single-quoted scalar")]
    [DataRow("a: \"", "\"\n", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", DisplayName = "double-quoted scalar")]
    [DataRow("a: 1 #", "\n", "StartMapping:|PropertyName:a|Integer:1|EndMapping:|", DisplayName = "comment")]
    [DataRow("", ": 1\n", "StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|", DisplayName = "block key")]
    [DataRow("[", "]\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "flow sequence")]
    [DataRow("{a: ", "}\n", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", DisplayName = "flow mapping value")]
    [DataRow("{", ": 1}\n", "StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|", DisplayName = "flow mapping key")]
    [DataRow("[", ": 1]\n", "StartSequence:|StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|EndSequence:|", DisplayName = "flow sequence implicit key")]
    [DataRow("[x\n  ", "]\n", "StartSequence:|String:x {0}|EndSequence:|", DisplayName = "flow scalar continuation line")]
    public void Read_WhenAMultiByteCharacterIsScannedAtAnyOffset_ShouldReadItUnchanged(string prefix, string suffix, string expected)
    {
        foreach (string character in (string[])["é", " ", "€", "あ", "\U0001D11E"])
        {
            for (int offset = 0; offset <= ScannedRunLength; offset++)
            {
                byte[] input = BuildScannedRun(prefix, offset, Encoding.UTF8.GetBytes(character), suffix);
                string run = new string('x', offset) + character + new string('x', ScannedRunLength - offset);

                Assert.AreEqual(string.Format(CultureInfo.InvariantCulture, expected, run), ReadScannedRun(input).Transcript, $"U+{char.ConvertToUtf32(character, 0):X4} at offset {offset}");
            }
        }
    }

    /// <summary>
    /// Verifies that each letter, digit, underscore and hyphen is read as part of a block key or a flow scalar at every
    /// position of a long one.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="suffix">The text after the run.</param>
    /// <param name="expected">The token transcript, with <c>{0}</c> for the run.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("", ": 1\n", "StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|", DisplayName = "block key")]
    [DataRow("[", "]\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "flow sequence")]
    [DataRow("{a: ", "}\n", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", DisplayName = "flow mapping value")]
    [DataRow("{", ": 1}\n", "StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|", DisplayName = "flow mapping key")]
    public void Read_WhenAWordCharacterIsScannedAtAnyOffset_ShouldReadTheWholeScalar(string prefix, string suffix, string expected)
    {
        const string WordCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";
        foreach (char character in WordCharacters)
        {
            for (int offset = 0; offset <= ScannedRunLength; offset++)
            {
                byte[] input = BuildScannedRun(prefix, offset, [(byte)character], suffix);
                string run = new string('x', offset) + character + new string('x', ScannedRunLength - offset);

                Assert.AreEqual(string.Format(CultureInfo.InvariantCulture, expected, run), ReadScannedRun(input).Transcript, $"'{character}' at offset {offset}");
            }
        }
    }

    /// <summary>
    /// Verifies that each sequence of bytes that ends a plain scalar in flow context ends it wherever it stands in a
    /// long one - a flow indicator, a colon followed by a separator or a flow indicator, a space or tab followed by a
    /// comment, and a line break, after which the scalar folds - and that a line break ends a comment inside a flow
    /// collection wherever the comment ends.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="stop">The bytes moved through the run.</param>
    /// <param name="suffix">The text after the run.</param>
    /// <param name="expected">
    /// The token transcript, with <c>{0}</c> for the run before the moved bytes and <c>{1}</c> for the run after them.
    /// </param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("[", ",", "]\n", "StartSequence:|String:{0}|String:{1}|EndSequence:|", DisplayName = "comma")]
    [DataRow("{k", ",", "}\n", "StartMapping:|PropertyName:k{0}|Null:|PropertyName:{1}|Null:|EndMapping:|", DisplayName = "comma between keys")]
    [DataRow("[", "] #", "\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "closing bracket")]
    [DataRow("[", ", [", "]]\n", "StartSequence:|String:{0}|StartSequence:|String:{1}|EndSequence:|EndSequence:|", DisplayName = "opening bracket")]
    [DataRow("[", ", {", "}]\n", "StartSequence:|String:{0}|StartMapping:|PropertyName:{1}|Null:|EndMapping:|EndSequence:|", DisplayName = "opening brace")]
    [DataRow("{", ":} #", "\n", "StartMapping:|PropertyName:{0}|Null:|EndMapping:|", DisplayName = "colon before a closing brace")]
    [DataRow("[", ":] #", "\n", "StartSequence:|StartMapping:|PropertyName:{0}|Null:|EndMapping:|EndSequence:|", DisplayName = "colon before a closing bracket")]
    [DataRow("[", ":,", "]\n", "StartSequence:|StartMapping:|PropertyName:{0}|Null:|EndMapping:|String:{1}|EndSequence:|", DisplayName = "colon before a comma")]
    [DataRow("[", ":[", "]]\n", "StartSequence:|StartMapping:|PropertyName:{0}|StartSequence:|String:{1}|EndSequence:|EndMapping:|EndSequence:|", DisplayName = "colon before an opening bracket")]
    [DataRow("[", ":{", "}]\n", "StartSequence:|StartMapping:|PropertyName:{0}|StartMapping:|PropertyName:{1}|Null:|EndMapping:|EndMapping:|EndSequence:|", DisplayName = "colon before an opening brace")]
    [DataRow("{", ": ", "}\n", "StartMapping:|PropertyName:{0}|String:{1}|EndMapping:|", DisplayName = "colon before a space")]
    [DataRow("{", ":\t", "}\n", "StartMapping:|PropertyName:{0}|String:{1}|EndMapping:|", DisplayName = "colon before a tab")]
    [DataRow("{", ":\n", "}\n", "StartMapping:|PropertyName:{0}|String:{1}|EndMapping:|", DisplayName = "colon before a line break")]
    [DataRow("[", ": ", "]\n", "StartSequence:|StartMapping:|PropertyName:{0}|String:{1}|EndMapping:|EndSequence:|", DisplayName = "colon before a space in a sequence")]
    [DataRow("[", " #", "\n]\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "space before a number sign")]
    [DataRow("[", "\t#", "\n]\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "tab before a number sign")]
    [DataRow("[", "\n", "]\n", "StartSequence:|String:{0} {1}|EndSequence:|", DisplayName = "line feed")]
    [DataRow("[", "\r\n", "]\n", "StartSequence:|String:{0} {1}|EndSequence:|", DisplayName = "carriage return and line feed")]
    [DataRow("[", "\r", "]\n", "StartSequence:|String:{0} {1}|EndSequence:|", DisplayName = "carriage return")]
    [DataRow("[", " \t\n", "]\n", "StartSequence:|String:{0} {1}|EndSequence:|", DisplayName = "blanks before a line feed")]
    [DataRow("[", "\n\n", "]\n", "StartSequence:|String:{0}\n{1}|EndSequence:|", DisplayName = "blank line")]
    [DataRow("[a, #", "\n", "]\n", "StartSequence:|String:a|String:{1}|EndSequence:|", DisplayName = "line feed after a comment")]
    [DataRow("[a, #", "\r\n", "]\n", "StartSequence:|String:a|String:{1}|EndSequence:|", DisplayName = "carriage return and line feed after a comment")]
    [DataRow("[a, #", "\r", "]\n", "StartSequence:|String:a|String:{1}|EndSequence:|", DisplayName = "carriage return after a comment")]
    public void Read_WhenAFlowScalarStopMovesThroughAScannedRun_ShouldEndTheScalarThereAtEveryOffset(string prefix, string stop, string suffix, string expected)
    {
        for (int offset = 1; offset < ScannedRunLength; offset++)
        {
            byte[] input = BuildScannedRun(prefix, offset, Encoding.ASCII.GetBytes(stop), suffix);
            string transcript = string.Format(CultureInfo.InvariantCulture, expected, new string('x', offset), new string('x', ScannedRunLength - offset));

            Assert.AreEqual(transcript, ReadScannedRun(input).Transcript, string.Create(CultureInfo.InvariantCulture, $"offset {offset}"));
        }
    }

    /// <summary>
    /// Verifies that the spaces and tabs before and after a plain scalar in flow context separate it from its
    /// neighbors however many of them there are, so that none of them is read as part of the scalar.
    /// </summary>
    /// <param name="prefix">The text before the blanks that precede the scalar.</param>
    /// <param name="suffix">The text after the blanks that follow the scalar.</param>
    /// <param name="expected">The token transcript, with <c>{0}</c> for the scalar.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("[", "]\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "flow sequence")]
    [DataRow("[", ", b]\n", "StartSequence:|String:{0}|String:b|EndSequence:|", DisplayName = "flow sequence entry")]
    [DataRow("{a: ", "}\n", "StartMapping:|PropertyName:a|String:{0}|EndMapping:|", DisplayName = "flow mapping value")]
    [DataRow("{", ": 1}\n", "StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|", DisplayName = "flow mapping key")]
    [DataRow("[", ": 1]\n", "StartSequence:|StartMapping:|PropertyName:{0}|Integer:1|EndMapping:|EndSequence:|", DisplayName = "flow sequence implicit key")]
    [DataRow("[", "#c\n]\n", "StartSequence:|String:{0}|EndSequence:|", DisplayName = "flow scalar before a comment")]
    public void Read_WhenBlanksSurroundAFlowScalar_ShouldReadThemAsSeparation(string prefix, string suffix, string expected)
    {
        const string Scalar = "x:y#z";
        foreach (char blank in (char[])[' ', '\t'])
        {
            for (int before = 0; before <= ScannedRunLength; before++)
            {
                for (int after = suffix.StartsWith('#') ? 1 : 0; after <= ScannedRunLength; after++)
                {
                    string document = prefix + new string(blank, before) + Scalar + new string(blank, after) + suffix;
                    string label = string.Create(CultureInfo.InvariantCulture, $"0x{(int)blank:X2}, {before} before, {after} after");

                    Assert.AreEqual(string.Format(CultureInfo.InvariantCulture, expected, Scalar), ReadScannedRun(Encoding.ASCII.GetBytes(document)).Transcript, label);
                }
            }
        }
    }

    /// <summary>
    /// Builds a document of a prefix, a run of <c>x</c> with the inserted bytes at an offset, and a suffix.
    /// </summary>
    /// <param name="prefix">The ASCII text before the run.</param>
    /// <param name="offset">The number of plain characters before the inserted bytes.</param>
    /// <param name="inserted">The bytes moved through the run.</param>
    /// <param name="suffix">The ASCII text after the run.</param>
    /// <returns>The document's UTF-8 bytes.</returns>
    private static byte[] BuildScannedRun(string prefix, int offset, byte[] inserted, string suffix)
    {
        var bytes = new List<byte>(prefix.Length + ScannedRunLength + inserted.Length + suffix.Length);
        bytes.AddRange(Encoding.ASCII.GetBytes(prefix));
        bytes.AddRange(Enumerable.Repeat((byte)'x', offset));
        bytes.AddRange(inserted);
        bytes.AddRange(Enumerable.Repeat((byte)'x', ScannedRunLength - offset));
        bytes.AddRange(Encoding.ASCII.GetBytes(suffix));
        return [.. bytes];
    }

    /// <summary>
    /// Reads a document to its end, recording each token's type and decoded text, or the error it stops at.
    /// </summary>
    /// <param name="input">The document's UTF-8 bytes.</param>
    /// <returns>
    /// The tokens read, each as <c>Type:text|</c>, followed by the error's message when one is thrown; and the error's
    /// offset, or <see langword="null" /> when the document was read to its end.
    /// </returns>
    private static (string Transcript, int? ErrorOffset) ReadScannedRun(byte[] input)
    {
        var transcript = new StringBuilder();
        try
        {
            var reader = new Utf8YamlReader(input);
            while (reader.Read())
            {
                transcript.Append(reader.TokenType).Append(':');
                switch (reader.TokenType)
                {
                    case YamlTokenType.PropertyName:
                    case YamlTokenType.String:
                        transcript.Append(reader.GetString());
                        break;
                    case YamlTokenType.Integer:
                        transcript.Append(reader.GetInt64());
                        break;
                }

                transcript.Append('|');
            }

            return (transcript.ToString(), null);
        }
        catch (YamlFormatException exception)
        {
            return (transcript.Append('!').Append(exception.Message).ToString(), exception.Offset);
        }
    }
}
