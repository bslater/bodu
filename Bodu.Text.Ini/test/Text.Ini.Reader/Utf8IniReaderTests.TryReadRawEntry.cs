// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniReaderTests.TryReadRawEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Ini.Reader;

public partial class Utf8IniReaderTests
{
    /// <summary>
    /// Verifies that a raw reader that reads each entry it can in one step, and every other line as a token, reads each
    /// edge, entry-line and seeded random document as the reader that returns strings does: the same keys and values,
    /// at the same lines and offsets, the same section headers, and the same exceptions, with the comments, which it
    /// skips, left out, and that most entries are read in one step.
    /// </summary>
    [TestMethod]
    public void TryReadRawEntry_WhenDocumentIsRead_ShouldReadWhatTheStringReaderReads()
    {
        var failures = new List<string>();
        int readInOneStep = 0;
        IEnumerable<byte[]> documents = IniEntryTableTests.EdgeDocuments
            .Concat(IniEntryTableTests.CreateEntryLineDocuments())
            .Concat(IniEntryTableTests.CreateRandomDocuments(300));
        foreach (byte[] document in documents)
        {
            string expected = DescribeStrings(document, new IniReaderOptions { SkipComments = true });
            string actual = DescribeEntries(document, out int entries);
            readInOneStep += entries;
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                failures.Add($"{Convert.ToHexString(document)}: {actual}, expected {expected}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
        Assert.IsGreaterThan(2000, readInOneStep);
    }

    /// <summary>
    /// Verifies that an entry is read in one step, with its key and value as ranges of the input, its line, and the
    /// reader left at the next line, and that a comment, a blank line and a section header are not, so that they are read
    /// as tokens.
    /// </summary>
    [TestMethod]
    public void TryReadRawEntry_WhenLineIsAnEntry_ShouldReadItAndNothingElse()
    {
        byte[] document = "; c\n\n[s]\n k \t= v w \r\nnext=1"u8.ToArray();
        var reader = new Utf8IniReader(document, IniReaderOptions.Default, raw: true);

        bool atComment = reader.TryReadRawEntry(out _, out _, out _, out _, out _);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(IniTokenType.SectionHeader, reader.TokenType);
        bool atEntry = reader.TryReadRawEntry(out int keyStart, out int keyLength, out int valueStart, out int valueLength, out int line);

        Assert.IsFalse(atComment);
        Assert.IsTrue(atEntry);
        Assert.AreEqual("k", Encoding.UTF8.GetString(document, keyStart, keyLength));
        Assert.AreEqual("v w", Encoding.UTF8.GetString(document, valueStart, valueLength));
        Assert.AreEqual(4, line);
        Assert.IsTrue(reader.TryReadRawEntry(out keyStart, out keyLength, out valueStart, out valueLength, out line));
        Assert.AreEqual("next", Encoding.UTF8.GetString(document, keyStart, keyLength));
        Assert.AreEqual("1", Encoding.UTF8.GetString(document, valueStart, valueLength));
        Assert.AreEqual(5, line);
        Assert.IsFalse(reader.TryReadRawEntry(out _, out _, out _, out _, out _));
        Assert.IsFalse(reader.Read());
    }

    /// <summary>
    /// Verifies that a reader that returns strings, and a raw reader whose key has been read and whose value is still to
    /// come, read nothing in one step, and go on to read what they would have.
    /// </summary>
    [TestMethod]
    public void TryReadRawEntry_WhenReaderIsNotRawOrAValueIsPending_ShouldReadNothing()
    {
        byte[] document = "a=1\nb=2\n"u8.ToArray();
        var strings = new Utf8IniReader(document);
        var raw = new Utf8IniReader(document, IniReaderOptions.Default, raw: true);

        bool readByStrings = strings.TryReadRawEntry(out _, out _, out _, out _, out _);
        Assert.IsTrue(strings.Read());
        Assert.AreEqual("a", strings.GetString());
        Assert.IsTrue(raw.Read());
        Assert.AreEqual(IniTokenType.PropertyName, raw.TokenType);
        bool readWhilePending = raw.TryReadRawEntry(out _, out _, out _, out _, out _);
        Assert.IsTrue(raw.Read());

        Assert.IsFalse(readByStrings);
        Assert.IsFalse(readWhilePending);
        Assert.AreEqual(IniTokenType.String, raw.TokenType);
        Assert.AreEqual("1", Encoding.UTF8.GetString(raw.RawSpan));
    }

    /// <summary>
    /// Describes what a raw reader reads when each entry it can is read in one step, as <see cref="IniEntryTable" />
    /// reads, in the form of <see cref="DescribeStrings" />, or the exception it throws.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The number of entries read in one step.</param>
    /// <returns>The description.</returns>
    private static string DescribeEntries(byte[] document, out int entries)
    {
        entries = 0;
        var text = new StringBuilder();
        try
        {
            var reader = new Utf8IniReader(document, IniReaderOptions.Default, raw: true);
            while (true)
            {
                if (reader.TryReadRawEntry(out int keyStart, out int keyLength, out int valueStart, out int valueLength, out int line))
                {
                    entries++;
                    text.Append(CultureInfo.InvariantCulture, $"{IniTokenType.PropertyName} {line} {keyStart} {Encoding.UTF8.GetString(document, keyStart, keyLength)}|");
                    text.Append(CultureInfo.InvariantCulture, $"{IniTokenType.String} {line} {valueStart} {Encoding.UTF8.GetString(document, valueStart, valueLength)}|");
                    continue;
                }

                if (!reader.Read())
                    break;

                text.Append(CultureInfo.InvariantCulture, $"{reader.TokenType} {reader.LineNumber} {reader.TokenStartIndex} {Encoding.UTF8.GetString(reader.RawSpan)}|");
            }
        }
        catch (IniFormatException ex)
        {
            text.Append(CultureInfo.InvariantCulture, $"{ex.Message} {ex.LineNumber} {ex.Offset}");
        }

        return text.ToString();
    }
}
