// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.ScannedRuns.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reader's classification of each byte in the runs it scans many bytes at a time - string content,
/// comment text and bare keys - by moving one byte through a run of plain characters long enough to span the widest
/// vector, so that every byte value is seen at every position of a vector and of the scalar tail after it.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>The number of plain characters around the byte moved through a scanned run.</summary>
    private const int ScannedRunLength = 72;

    /// <summary>
    /// Verifies that each byte that is not part of a context's syntax is classified as the TOML specification says at
    /// every position of a string or comment: tab and printable ASCII are read as content, a control character and a
    /// byte that is not valid UTF-8 on its own are rejected at that byte's offset.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="suffix">The text after the run.</param>
    /// <param name="syntax">The bytes the context gives a meaning to, which are left to the offset-invariance test.</param>
    /// <param name="expected">The token transcript of a document whose run is read as content, with <c>{0}</c> for the run.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("a = \"", "\"\n", "\"\\", "Key:a|String:{0}|", DisplayName = "basic string")]
    [DataRow("a = '", "'\n", "'", "Key:a|String:{0}|", DisplayName = "literal string")]
    [DataRow("a = \"\"\"", "\"\"\"\n", "\"\\", "Key:a|String:{0}|", DisplayName = "multi-line basic string")]
    [DataRow("a = '''", "'''\n", "'", "Key:a|String:{0}|", DisplayName = "multi-line literal string")]
    [DataRow("a = 1 #", "\n", "", "Key:a|Integer:1|Comment:{0}|", DisplayName = "comment")]
    public void Read_WhenAContentByteIsScannedAtAnyOffset_ShouldClassifyItAsTheSpecificationDoes(string prefix, string suffix, string syntax, string expected)
    {
        for (int value = 0; value < 256; value++)
        {
            if (value is '\n' or '\r' || syntax.Contains((char)value, StringComparison.Ordinal))
                continue;

            for (int offset = 0; offset <= ScannedRunLength; offset++)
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
    [DataRow("a = \"", "\"\n", DisplayName = "basic string")]
    [DataRow("a = '", "'\n", DisplayName = "literal string")]
    [DataRow("a = \"\"\"", "\"\"\"\n", DisplayName = "multi-line basic string")]
    [DataRow("a = '''", "'''\n", DisplayName = "multi-line literal string")]
    [DataRow("a = 1 #", "\n", DisplayName = "comment")]
    [DataRow("", " = 1\n", DisplayName = "bare key")]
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
    /// Verifies that a character of two, three or four UTF-8 bytes is read unchanged at every position of a string or
    /// comment, whichever part of it falls on a vector boundary.
    /// </summary>
    /// <param name="prefix">The text before the run.</param>
    /// <param name="suffix">The text after the run.</param>
    /// <param name="expected">The token transcript, with <c>{0}</c> for the run.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("a = \"", "\"\n", "Key:a|String:{0}|", DisplayName = "basic string")]
    [DataRow("a = '", "'\n", "Key:a|String:{0}|", DisplayName = "literal string")]
    [DataRow("a = \"\"\"", "\"\"\"\n", "Key:a|String:{0}|", DisplayName = "multi-line basic string")]
    [DataRow("a = '''", "'''\n", "Key:a|String:{0}|", DisplayName = "multi-line literal string")]
    [DataRow("a = 1 #", "\n", "Key:a|Integer:1|Comment:{0}|", DisplayName = "comment")]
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
    /// Verifies that each character a bare key may hold is read as part of the key at every position of a long key.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenABareKeyCharacterIsScannedAtAnyOffset_ShouldReadTheWholeKey()
    {
        const string BareKeyCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";
        foreach (char character in BareKeyCharacters)
        {
            for (int offset = 0; offset <= ScannedRunLength; offset++)
            {
                byte[] input = BuildScannedRun(string.Empty, offset, [(byte)character], " = 1\n");
                string key = new string('x', offset) + character + new string('x', ScannedRunLength - offset);

                Assert.AreEqual($"Key:{key}|Integer:1|", ReadScannedRun(input).Transcript, $"'{character}' at offset {offset}");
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
            var reader = new Utf8TomlReader(input);
            while (reader.Read())
            {
                transcript.Append(reader.TokenType).Append(':');
                switch (reader.TokenType)
                {
                    case TomlTokenType.Key:
                    case TomlTokenType.String:
                        transcript.Append(reader.GetString());
                        break;
                    case TomlTokenType.Comment:
                        transcript.Append(reader.GetComment());
                        break;
                    case TomlTokenType.Integer:
                        transcript.Append(reader.GetInt64());
                        break;
                }

                transcript.Append('|');
            }

            return (transcript.ToString(), null);
        }
        catch (TomlFormatException exception)
        {
            return (transcript.Append('!').Append(exception.Message).ToString(), exception.Offset);
        }
    }
}
