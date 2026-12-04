// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReaderTests.Release.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentReader.Release" /> and the pooled reader it ends: a pooled reader reads exactly what
/// a reader that owns its store reads, allocates nothing for the parse once the pools hold its buffers, and leaves
/// nothing behind for the next reader, whether its parse succeeded or failed.
/// </summary>
public sealed partial class TomlDocumentReaderTests
{
    /// <summary>
    /// Verifies that a pooled reader produces the same tokens, names, values and positions as a reader that owns its
    /// store, over a document that exercises every kind of row.
    /// </summary>
    [TestMethod]
    public void Release_WhenReaderIsPooled_ShouldHaveReadWhatAnOwningReaderReads()
    {
        byte[] source = Encoding.UTF8.GetBytes(
            "title = \"t\\u00e9\"\n[owner]\nname = 'n'\ndob = 1979-05-27T07:32:00-08:00\n[[items]]\nid = 1\nf = 2.5\n"
            + "[[items]]\nid = 2\nok = true\nd = 1979-05-27\nt = 07:32:00\nl = 1979-05-27T07:32:00\n\"\\u0071uoted\".x = [1, [2], {a = 3}]\n");

        string owned = Transcript(new TomlDocumentReader(source));
        var pooled = new TomlDocumentReader(source, default, recordKeyOffsets: false, pooled: true);
        string transcript;
        try
        {
            transcript = Transcript(pooled);
        }
        finally
        {
            pooled.Release();
        }

        Assert.AreEqual(owned, transcript);
    }

    /// <summary>
    /// Verifies that a pooled reader read to its end and released allocates nothing for its parse once the pools hold
    /// its buffers, whatever the size of the document: the reader's own share of a deserialization.
    /// </summary>
    [TestMethod]
    public void Release_WhenPooledReaderIsReusedOnTheThread_ShouldAllocateNothing()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 2_000; i++)
            toml.Append("[[rows]]\nid = ").Append(i).Append("\nname = \"row\"\nnested.flag = true\nlist = [1, 2]\n");

        byte[] source = Encoding.UTF8.GetBytes(toml.ToString());
        static void ReadAll(byte[] bytes)
        {
            var reader = new TomlDocumentReader(bytes, default, recordKeyOffsets: false, pooled: true);
            try
            {
                while (reader.Read())
                {
                    if (reader.TokenType == TomlTokenType.PropertyName)
                        _ = reader.TryGetPropertyNameUtf8(out _);
                }
            }
            finally
            {
                reader.Release();
            }
        }

        ReadAll(source);
        long before = GC.GetAllocatedBytesForCurrentThread();
        ReadAll(source);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
    }

    /// <summary>
    /// Verifies that releasing a pooled reader twice, or releasing a reader that owns its store, has no further effect,
    /// and that the owning reader reads on regardless.
    /// </summary>
    [TestMethod]
    public void Release_WhenCalledTwiceOrOnAnOwningReader_ShouldHaveNoFurtherEffect()
    {
        var pooled = new TomlDocumentReader("a = 1\n"u8, default, recordKeyOffsets: false, pooled: true);
        pooled.Release();
        pooled.Release();

        TomlDocumentReader owning = Create("b = 2\n");
        Assert.IsTrue(owning.Read());
        owning.Release();
        owning.Release();

        Assert.IsTrue(owning.Read());
        Assert.AreEqual("b", owning.GetString());
        Assert.IsTrue(owning.Read());
        Assert.AreEqual(2L, owning.GetInt64());
    }

    /// <summary>
    /// Verifies that a pooled reader whose parse fails part of the way through throws the error an owning reader throws,
    /// and leaves the next pooled reader on the thread to read its own document intact.
    /// </summary>
    [TestMethod]
    public void Release_WhenPooledParseFails_ShouldLeaveTheNextReaderIntact()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 300; i++)
            toml.Append('k').Append(i).Append(" = \"v").Append(i).Append("\"\n");

        byte[] broken = Encoding.UTF8.GetBytes(toml + "k7 = 1\n");
        TomlFormatException owned = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentReader(broken);
        });
        TomlFormatException pooled = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentReader(broken, default, recordKeyOffsets: true, pooled: true);
        });

        Assert.AreEqual(owned.Message, pooled.Message);
        Assert.AreEqual(owned.LineNumber, pooled.LineNumber);
        Assert.AreEqual(owned.ColumnNumber, pooled.ColumnNumber);
        Assert.AreEqual(owned.Offset, pooled.Offset);

        var next = new TomlDocumentReader("only = 'one'\n"u8, default, recordKeyOffsets: true, pooled: true);
        try
        {
            Assert.AreEqual("StartTable PropertyName:only String:one EndTable ", Transcript(next));
        }
        finally
        {
            next.Release();
        }
    }

    /// <summary>
    /// Verifies that pooled readers on many threads at once, each reading its own document, read exactly their own
    /// documents.
    /// </summary>
    [TestMethod]
    public void Release_WhenPooledReadersRunOnManyThreads_ShouldEachReadTheirOwnDocument()
    {
        string[] documents = new string[16];
        string[] expected = new string[documents.Length];
        for (int d = 0; d < documents.Length; d++)
        {
            var toml = new StringBuilder();
            for (int i = 0; i < 200 + (d * 37); i++)
                toml.Append("[[t").Append(d).Append("]]\nv = ").Append(i).Append("\n\"k\\u00e9").Append(d).Append("\" = 'x'\n");

            documents[d] = toml.ToString();
            expected[d] = Transcript(Create(documents[d]));
        }

        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int d = i % documents.Length;
            var reader = new TomlDocumentReader(Encoding.UTF8.GetBytes(documents[d]), default, recordKeyOffsets: i % 2 == 0, pooled: true);
            try
            {
                if (Transcript(reader) != expected[d])
                    failures.Add($"Iteration {i} read document {d} wrongly.");
            }
            finally
            {
                reader.Release();
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>
    /// Reads a reader to its end, recording every token, with each property name and scalar's value and the token's
    /// depth.
    /// </summary>
    /// <param name="reader">The reader, positioned before its first token.</param>
    /// <returns>The transcript of the tokens.</returns>
    private static string Transcript(TomlDocumentReader reader)
    {
        var text = new StringBuilder();
        while (reader.Read())
        {
            text.Append(reader.TokenType);
            switch (reader.TokenType)
            {
                case TomlTokenType.PropertyName:
                case TomlTokenType.String:
                    text.Append(':').Append(reader.GetString());
                    break;
                case TomlTokenType.Integer:
                    text.Append(':').Append(reader.GetInt64());
                    break;
                case TomlTokenType.Float:
                    text.Append(':').Append(BitConverter.DoubleToInt64Bits(reader.GetDouble()));
                    break;
                case TomlTokenType.Boolean:
                    text.Append(':').Append(reader.GetBoolean());
                    break;
                case TomlTokenType.OffsetDateTime:
                    text.Append(':').Append(reader.GetDateTimeOffset().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case TomlTokenType.LocalDateTime:
                    text.Append(':').Append(reader.GetDateTime().Ticks);
                    break;
                case TomlTokenType.LocalDate:
                    text.Append(':').Append(reader.GetDateOnly().DayNumber);
                    break;
                case TomlTokenType.LocalTime:
                    text.Append(':').Append(reader.GetTimeOnly().Ticks);
                    break;
            }

            text.Append(reader.CurrentDepth > 1 ? "@" + reader.CurrentDepth : string.Empty).Append(' ');
        }

        return text.ToString();
    }
}
