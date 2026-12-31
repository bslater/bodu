// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.BeginSerialization.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that a writer prepared by <see cref="Utf8TomlWriter.BeginSerialization" />, which renders each value as it
/// is written, writes the document a writer that buffers its document writes, with the same exceptions at the same
/// operations, and delivers it at the same point.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// The number of seeded random documents the build verification run compares.
    /// </summary>
    private const int RandomDocumentCount = 300;

    /// <summary>
    /// The number of seeded random documents the regression run compares.
    /// </summary>
    private const int RegressionRandomDocumentCount = 20_000;

    /// <summary>
    /// The keys random documents are written with: bare, quoted, escaped, non-ASCII, empty, dotted, and two holding an
    /// unpaired surrogate.
    /// </summary>
    private static readonly string[] RandomKeys =
    [
        "a", "b", "c", "key", "Key", "k-1", "k_2", "123", "-", "_", "with space", "", "dot.ted", "q\"uote", "back\\slash",
        "tab\tk", "line\nk", "é", "中", "\U0001F600", "a=b", "[k]", "\u007f", "\ud800", "x\udc00y",
    ];

    /// <summary>
    /// The strings random documents are written with, including escapes, non-ASCII text, surrogate pairs and unpaired
    /// surrogates.
    /// </summary>
    private static readonly string[] RandomStrings =
    [
        "", "plain", "with space", "q\"uote", "back\\slash", "tab\there", "\b\f\n\r", "\u0000\u0001\u001f\u007f", "é",
        "中文", "\U0001F600", "a\U0001F680b", "#", "'", "=", "nan", "1", "\ud800", "a\udc00",
    ];

    /// <summary>
    /// Gets the layout rows: documents whose layout depends on where each value is written, with the text both writers
    /// write for them.
    /// </summary>
    /// <value>One row per layout.</value>
    public static IEnumerable<object[]> LayoutRows
    {
        get
        {
            yield return [new LayoutKat("value after the first section, which began the document", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("a");
                w.WriteInteger("b", 2);
                w.WriteEndTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
            }, "x = 1\n\n[a]\nb = 2\n")];
            yield return [new LayoutKat("values before and after a section", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("x", 1);
                w.WriteStartTable("a");
                w.WriteEndTable();
                w.WriteString("y", "s");
                w.WriteBoolean("z", true);
                w.WriteEndTable();
            }, "x = 1\ny = \"s\"\nz = true\n\n[a]\n")];
            yield return [new LayoutKat("late values at two levels", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("a");
                w.WriteStartTable("b");
                w.WriteInteger("c", 3);
                w.WriteEndTable();
                w.WriteInteger("late", 2);
                w.WriteEndTable();
                w.WriteInteger("root", 1);
                w.WriteEndTable();
            }, "root = 1\n\n[a]\nlate = 2\n\n[a.b]\nc = 3\n")];
            yield return [new LayoutKat("late inline array, inline table and empty array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteStartArray("arr");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteInteger("k", 2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteStartArray("empty");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "arr = [1, { k = 2 }]\nempty = []\n\n[t]\n")];
            yield return [new LayoutKat("array of tables, unhinted, with a sub-table and an array inside", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("items");
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WriteStartTable("sub");
                w.WriteInteger("b", 2);
                w.WriteEndTable();
                w.WriteStartArray("inner");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteInteger("after", 3);
                w.WriteEndTable();
            }, "after = 3\n\n[[items]]\na = 1\n\n[items.sub]\nb = 2\n\n[[items.inner]]\n\n[[items]]\n")];
            yield return [new LayoutKat("array of tables, hinted", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("items");
                w.WriteStartArrayOfTables();
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WriteEndTable();
                w.WriteStartTable();
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteInteger("late", 2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "[[items]]\na = 1\n\n[[items]]\nlate = 2\n\n[items.t]\n")];
            yield return [new LayoutKat("hinted array left empty", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("items");
                w.WriteStartArrayOfTables();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "items = []\n")];
            yield return [new LayoutKat("hinted array whose first element is a scalar", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("items");
                w.WriteStartArrayOfTables();
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "items = [1]\n")];
            yield return [new LayoutKat("table first, then a scalar, in an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("mixed");
                w.WriteStartTable();
                w.WriteStartTable("deep");
                w.WriteEndTable();
                w.WriteEndTable();
                w.WriteString("s");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "mixed = [{ deep = {} }, \"s\"]\n")];
            yield return [new LayoutKat("nested inline containers", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("n");
                w.WriteStartArray();
                w.WriteStartArray();
                w.WriteEndArray();
                w.WriteFloat(1.5);
                w.WriteEndArray();
                w.WriteStartTable();
                w.WriteStartArray("in");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteStartTable("t");
                w.WriteLocalDate("d", new DateOnly(2024, 2, 29));
                w.WriteEndTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "n = [[[], 1.5], { in = [{}], t = { d = 2024-02-29 } }]\n")];
            yield return [new LayoutKat("empty root", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteEndTable();
            }, string.Empty)];
            yield return [new LayoutKat("quoted keys in a header path", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("a b");
                w.WriteStartTable("é");
                w.WriteString("q\"k", "v");
                w.WriteEndTable();
                w.WriteEndTable();
                w.WriteEndTable();
            }, "[\"a b\"]\n\n[\"a b\".\"é\"]\n\"q\\\"k\" = \"v\"\n")];
        }
    }

    /// <summary>
    /// Verifies that each layout row is written as its expected text by a writer that renders the document and by one
    /// that buffers it.
    /// </summary>
    /// <param name="kat">The layout row under test.</param>
    [TestMethod]
    [DynamicData(nameof(LayoutRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void BeginSerialization_WhenLayoutDependsOnPosition_ShouldWriteWhatTheBufferedWriterWrites(LayoutKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        string buffered = WriteDocument(build: (ref Utf8TomlWriter w) => kat.Build(ref w));
        string rendered = WriteRenderedDocument(kat.Build);

        Assert.AreEqual(kat.Expected, buffered, "The buffered writer wrote an unexpected layout.");
        Assert.AreEqual(buffered, rendered);
    }

    /// <summary>
    /// Verifies that seeded random documents, which mix valid and invalid operations of every kind, give the same
    /// outcome for each operation, the same bytes and the same byte counts from a writer that renders them and from
    /// one that buffers them.
    /// </summary>
    [TestMethod]
    public void BeginSerialization_WhenRandomDocumentsAreWritten_ShouldMatchTheBufferedWriter() =>
        AssertRandomDocumentsMatch(0, RandomDocumentCount);

    /// <summary>
    /// Verifies, over many more seeded random documents, that a writer that renders them and one that buffers them give
    /// the same outcome for each operation, the same bytes and the same byte counts.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BeginSerialization_WhenManyRandomDocumentsAreWritten_ShouldMatchTheBufferedWriter() =>
        AssertRandomDocumentsMatch(RandomDocumentCount, RegressionRandomDocumentCount);

    /// <summary>
    /// Verifies that seeded random documents with comments at random places come out the same from a writer that renders
    /// them and from one that buffers them, hold every comment written, and hold the values the same documents hold
    /// without the comments.
    /// </summary>
    [TestMethod]
    public void BeginSerialization_WhenRandomDocumentsHoldComments_ShouldMatchTheBufferedWriterAndLoseNone() =>
        AssertRandomCommentsMatch(0, RandomDocumentCount);

    /// <summary>
    /// Verifies, over many more seeded random documents with comments at random places, that both writers write the same
    /// documents, with every comment and unchanged values.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BeginSerialization_WhenManyRandomDocumentsHoldComments_ShouldMatchTheBufferedWriterAndLoseNone() =>
        AssertRandomCommentsMatch(RandomDocumentCount, RegressionRandomDocumentCount);

    /// <summary>
    /// Verifies that a rendering writer whose document fails before the root table closes leaves the destination as it
    /// was, as a buffering writer does, with no bytes counted.
    /// </summary>
    [TestMethod]
    public void BeginSerialization_WhenTheDocumentFailsBeforeTheRootCloses_ShouldLeaveTheDestinationUntouched()
    {
        var buffer = new ArrayBufferWriter<byte>();
        buffer.Write("before"u8);
        long[] counts = [-1, -1];

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var writer = new Utf8TomlWriter(buffer);
            writer.BeginSerialization(new TomlWriteStack());
            try
            {
                writer.WriteStartTable();
                writer.WriteInteger("a", 1);
                writer.WriteStartTable("t");
                writer.WriteString("s", "x");
                writer.WriteInteger(2);
            }
            finally
            {
                counts[0] = writer.BytesCommitted;
                counts[1] = writer.BytesPending;
                writer.EndSerialization();
            }
        });

        Assert.AreEqual("before", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.AreEqual(0, counts[0]);
        Assert.AreEqual(0, counts[1]);
    }

    /// <summary>
    /// Verifies that a rendering writer delivers its document to the destination when the root table closes, and
    /// counts its bytes only then, as a buffering writer does.
    /// </summary>
    [TestMethod]
    public void BeginSerialization_WhenTheRootCloses_ShouldCommitTheDocument()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(buffer);
        writer.BeginSerialization(new TomlWriteStack());
        try
        {
            writer.WriteStartTable();
            writer.WriteInteger("a", 1);
            Assert.AreEqual(0, buffer.WrittenCount);
            Assert.AreEqual(0, writer.BytesCommitted);

            writer.WriteEndTable();

            Assert.AreEqual("a = 1\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
            Assert.AreEqual(6, writer.BytesCommitted);
            Assert.AreEqual(0, writer.BytesPending);
        }
        finally
        {
            writer.EndSerialization();
        }
    }

    /// <summary>
    /// Verifies that a rendering writer's documents either side of the size of the buffer it keeps between writes, and
    /// a document written after a larger one, are the documents a buffering writer writes.
    /// </summary>
    /// <param name="length">The length of the one string value, which sets the document's size.</param>
    [TestMethod]
    [DataRow(10)]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 9)]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 8)]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 7)]
    [DataRow(TomlWriterBuffer.RetainedCapacity * 3)]
    public void BeginSerialization_WhenTheDocumentCrossesTheRetainedBuffer_ShouldWriteWhatTheBufferedWriterWrites(int length)
    {
        string value = new('v', length);
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WriteString("k", value);
            w.WriteEndTable();
        };

        string expected = WriteDocument((ref Utf8TomlWriter w) => build(ref w));

        // The first document sizes the buffer the next one starts from; both must come out whole.
        Assert.AreEqual(expected, WriteRenderedDocument(build));
        Assert.AreEqual(expected, WriteRenderedDocument(build));
        Assert.AreEqual("k = \"v\"\n", WriteRenderedDocument((ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WriteString("k", "v");
            w.WriteEndTable();
        }));
    }

    /// <summary>
    /// Verifies that strings either side of the length the writer encodes in one chunk, with an escape and a surrogate
    /// pair at the chunk boundary, are written as a buffering writer writes them.
    /// </summary>
    /// <param name="length">The number of characters before the escape and the pair.</param>
    [TestMethod]
    [DataRow(1022)]
    [DataRow(1023)]
    [DataRow(1024)]
    [DataRow(2047)]
    [DataRow(2048)]
    public void BeginSerialization_WhenAStringCrossesAnEncodingChunk_ShouldWriteWhatTheBufferedWriterWrites(int length)
    {
        string value = "é" + new string('x', length - 1) + "\"\U0001F600\u0001" + new string('y', length);
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WriteString("k", value);
            w.WriteEndTable();
        };

        Assert.AreEqual(WriteDocument((ref Utf8TomlWriter w) => build(ref w)), WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that scalars of every kind, at their edges and over seeded values, are written by a rendering writer as
    /// a buffering writer writes them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BeginSerialization_WhenScalarsOfEveryKindAreWritten_ShouldWriteWhatTheBufferedWriterWrites()
    {
        var random = new Random(4711);
        var doubles = new List<double> { 0.0, -0.0, 1.0, double.NaN, -double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon, double.MaxValue, double.MinValue, 1e21, 1e-7, 123456789012345680.0 };
        for (int i = 0; i < 4000; i++)
            doubles.Add(BitConverter.Int64BitsToDouble(random.NextInt64()));

        foreach (double value in doubles)
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteFloat(value), value.ToString("R", CultureInfo.InvariantCulture));

        foreach (long value in new long[] { 0, 1, -1, long.MaxValue, long.MinValue, 10, -10, 999_999_999_999 })
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteInteger(value), value.ToString(CultureInfo.InvariantCulture));

        for (int i = 0; i < 2000; i++)
        {
            long ticks = random.NextInt64(DateTime.MinValue.Ticks + TimeSpan.TicksPerDay, DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay);
            var offset = TimeSpan.FromMinutes(random.Next(-14 * 60, (14 * 60) + 1));
            DateTimeOffset when = new(ticks - (i % 2 == 0 ? ticks % TimeSpan.TicksPerSecond : 0), offset);
            DateTime local = new(ticks, (DateTimeKind)(i % 3));
            var date = DateOnly.FromDayNumber(random.Next(DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));
            var time = new TimeOnly(random.NextInt64(TimeOnly.MaxValue.Ticks));
            string label = ticks.ToString(CultureInfo.InvariantCulture);

            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteOffsetDateTime(when), label);
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteLocalDateTime(local), label);
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteLocalDate(date), label);
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteLocalTime(time), label);
        }

        DateTimeOffset[] offsetEdges =
        [
            DateTimeOffset.MinValue,
            DateTimeOffset.MaxValue,
            new(DateTime.MinValue.AddHours(14), TimeSpan.FromHours(14)),
            new(DateTime.MaxValue.AddHours(-14), TimeSpan.FromHours(-14)),
            new(2000, 1, 2, 3, 4, 5, TimeSpan.FromMinutes(1)),
            new(2000, 1, 2, 3, 4, 5, TimeSpan.FromMinutes(-1)),
            new(2000, 1, 2, 3, 4, 5, new TimeSpan(5, 45, 0)),
            new(2000, 1, 2, 3, 4, 5, new TimeSpan(-9, -30, 0)),
            new(new DateTime(999, 12, 31, 23, 59, 59).AddTicks(1), TimeSpan.Zero),
            new(new DateTime(1000, 1, 1).AddTicks(1_000_000), TimeSpan.FromHours(1)),
        ];
        foreach (DateTimeOffset value in offsetEdges)
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteOffsetDateTime(value), value.ToString("O", CultureInfo.InvariantCulture));

        DateTime[] localEdges =
        [
            DateTime.MinValue,
            DateTime.MaxValue,
            new DateTime(1, 1, 1).AddTicks(1),
            new DateTime(999, 12, 31, 23, 59, 59, DateTimeKind.Local).AddTicks(9_000_000),
            new DateTime(2024, 2, 29, 12, 0, 0, DateTimeKind.Utc).AddTicks(10),
        ];
        foreach (DateTime value in localEdges)
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteLocalDateTime(value), value.Ticks.ToString(CultureInfo.InvariantCulture));

        foreach (DateOnly value in new DateOnly[] { DateOnly.MinValue, DateOnly.MaxValue, new(9, 9, 9), new(999, 12, 31), new(1000, 1, 1), new(2024, 2, 29) })
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteLocalDate(value), value.DayNumber.ToString(CultureInfo.InvariantCulture));

        foreach (TimeOnly value in new TimeOnly[] { TimeOnly.MinValue, TimeOnly.MaxValue, new(1), new(TimeSpan.TicksPerSecond - 1), new(23, 59, 59), new(12, 34, 56, 789) })
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteLocalTime(value), value.Ticks.ToString(CultureInfo.InvariantCulture));

        for (int i = 0; i < 3000; i++)
        {
            string value = RandomText(random, random.Next(0, 40));
            AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteString(value), Convert.ToHexString(Encoding.Unicode.GetBytes(value)));
        }

        AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteBoolean(true), "true");
        AssertScalarMatches((ref Utf8TomlWriter w) => w.WriteBoolean(false), "false");
    }

    /// <summary>
    /// Verifies that seeded random documents whose values and containers take random styles come out of a rendering
    /// writer exactly as they come out of a buffering one, with and without comments, and hold the values they hold
    /// without a style.
    /// </summary>
    /// <param name="commented">Whether the documents have comments.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BeginSerialization_WhenRandomDocumentHasStyles_ShouldWriteWhatTheBufferedWriterWrites(bool commented) =>
        AssertRandomStylesMatch(0, RandomDocumentCount, commented);

    /// <summary>
    /// Verifies that many more seeded random documents whose values and containers take random styles come out of a
    /// rendering writer exactly as they come out of a buffering one, and hold the values they hold without a style.
    /// </summary>
    /// <param name="commented">Whether the documents have comments.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow(false)]
    [DataRow(true)]
    public void BeginSerialization_WhenManyRandomDocumentsHaveStyles_ShouldWriteWhatTheBufferedWriterWrites(bool commented) =>
        AssertRandomStylesMatch(RandomDocumentCount, RegressionRandomDocumentCount, commented);

    /// <summary>
    /// Writes a document through a writer that renders it as the serializer's writer does.
    /// </summary>
    /// <param name="build">The callback that drives the writer.</param>
    /// <returns>The decoded document text.</returns>
    private static string WriteRenderedDocument(DocumentBuild build)
    {
        ArrayBufferWriter<byte> buffer = new();
        Utf8TomlWriter writer = new(buffer);
        writer.BeginSerialization(new TomlWriteStack());
        try
        {
            build(ref writer);
        }
        finally
        {
            writer.EndSerialization();
        }

        return s_utf8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Asserts that one scalar, written as the value of a key in the root table, an element of an inline array, and a
    /// value of an inline table, comes out the same from a rendering writer and from a buffering one.
    /// </summary>
    /// <param name="write">The callback that writes the scalar.</param>
    /// <param name="label">The value's description, for the failure message.</param>
    private static void AssertScalarMatches(DocumentBuild write, string label)
    {
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WritePropertyName("v");
            write(ref w);
            w.WriteStartArray("a");
            write(ref w);
            write(ref w);
            w.WriteStartTable();
            w.WritePropertyName("t");
            write(ref w);
            w.WriteEndTable();
            w.WriteEndArray();
            w.WriteEndTable();
        };

        Assert.AreEqual(WriteDocument((ref Utf8TomlWriter w) => build(ref w)), WriteRenderedDocument(build), label);
    }

    /// <summary>
    /// Asserts that a run of seeded random documents gives the same transcript from a rendering writer as from a
    /// buffering one.
    /// </summary>
    /// <param name="firstSeed">The first seed.</param>
    /// <param name="count">The number of documents.</param>
    private static void AssertRandomDocumentsMatch(int firstSeed, int count)
    {
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            List<string> buffered = WriteRandomDocument(seed, render: false);
            List<string> rendered = WriteRandomDocument(seed, render: true);
            for (int i = 0; i < Math.Min(buffered.Count, rendered.Count); i++)
            {
                if (!string.Equals(buffered[i], rendered[i], StringComparison.Ordinal))
                    Assert.Fail($"Seed {seed}, step {i}: the buffered writer gave '{buffered[i]}' but the rendering writer gave '{rendered[i]}'.");
            }

            Assert.HasCount(buffered.Count, rendered, $"Seed {seed}: the transcripts differ in length.");
        }
    }

    /// <summary>
    /// Writes a seeded random document with comments at random places.
    /// </summary>
    /// <param name="seed">The seed that chooses the operations.</param>
    /// <param name="comments">The list that receives the comments the document holds.</param>
    /// <returns>The document, which is empty when the operations did not complete one.</returns>
    internal static byte[] CreateRandomCommentedDocument(int seed, List<string> comments) =>
        GetDocument(WriteRandomDocument(seed, render: false, comments, firstDocumentOnly: true));

    /// <summary>
    /// Reads the comments of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="version">The TOML version of the document.</param>
    /// <returns>The text of each comment, in order.</returns>
    internal static List<string> ReadComments(byte[] document, TomlSpecVersion version = TomlSpecVersion.V1_0)
    {
        List<string> comments = [];
        var reader = new Utf8TomlReader(document, new TomlReaderOptions { SpecVersion = version });
        while (reader.Read())
        {
            if (reader.TokenType == TomlTokenType.Comment)
                comments.Add(reader.GetComment());
        }

        return comments;
    }

    /// <summary>
    /// Gets the document a transcript of a random document ends with.
    /// </summary>
    /// <param name="transcript">The transcript.</param>
    /// <returns>The bytes written.</returns>
    private static byte[] GetDocument(List<string> transcript) =>
        Convert.FromHexString(transcript[^3]["bytes ".Length..]);

    /// <summary>
    /// Asserts that a run of seeded random documents with comments gives the same transcript from a rendering writer as
    /// from a buffering one, that each document holds the comments written to it and no other, and that its values are
    /// those of the same document written without them.
    /// </summary>
    /// <param name="firstSeed">The first seed.</param>
    /// <param name="count">The number of documents.</param>
    private static void AssertRandomCommentsMatch(int firstSeed, int count)
    {
        int documents = 0;
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            var comments = new List<string>();
            List<string> buffered = WriteRandomDocument(seed, render: false, comments, firstDocumentOnly: true);
            List<string> rendered = WriteRandomDocument(seed, render: true, [], firstDocumentOnly: true);
            Assert.AreEqual(string.Join('\n', buffered), string.Join('\n', rendered), $"Seed {seed}: the writers differ.");

            byte[] document = GetDocument(buffered);
            byte[] plain = GetDocument(WriteRandomDocument(seed, render: false, firstDocumentOnly: true));
            if (document.Length == 0 && comments.Count == 0)
                continue;

            documents++;
            CollectionAssert.AreEquivalent(comments, ReadComments(document), $"Seed {seed}: the comments differ.");
            Assert.IsTrue(TomlNode.DeepEquals(TomlNode.Parse(plain), TomlNode.Parse(document)), $"Seed {seed}: the values differ.");
        }

        Assert.IsGreaterThan(count / 10, documents, "Too few of the random documents were completed.");
    }

    /// <summary>
    /// Asserts that a run of seeded random documents with styles gives the same transcript from a rendering writer as
    /// from a buffering one, and that each document holds the comments and the values of the same document written
    /// without styles.
    /// </summary>
    /// <param name="firstSeed">The first seed.</param>
    /// <param name="count">The number of documents.</param>
    /// <param name="commented">Whether the documents have comments.</param>
    private static void AssertRandomStylesMatch(int firstSeed, int count, bool commented)
    {
        int restyled = 0;
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            List<string>? comments = commented ? [] : null;
            List<string> buffered = WriteRandomDocument(seed, render: false, comments, firstDocumentOnly: true, styled: true);
            List<string> rendered = WriteRandomDocument(seed, render: true, commented ? [] : null, firstDocumentOnly: true, styled: true);
            byte[] document = GetDocument(buffered);
            if (!buffered.SequenceEqual(rendered))
                Assert.Fail($"Seed {seed}: the buffered writer gave\n{s_utf8.GetString(document)}\nbut the rendering writer gave\n{s_utf8.GetString(GetDocument(rendered))}");

            byte[] plain = GetDocument(WriteRandomDocument(seed, render: false, firstDocumentOnly: true));
            if (document.Length == 0 && plain.Length == 0)
                continue;

            if (!document.AsSpan().SequenceEqual(plain))
                restyled++;

            Assert.IsTrue(TomlNode.DeepEquals(TomlNode.Parse(plain), TomlNode.Parse(document)), $"Seed {seed}: the values of\n{s_utf8.GetString(plain)}\ndiffer in\n{s_utf8.GetString(document)}");
            if (comments is not null)
                CollectionAssert.AreEquivalent(comments, ReadComments(document), $"Seed {seed}: the comments differ.");
        }

        Assert.IsGreaterThan(count / 10, restyled, "Too few of the random documents took a style.");
    }

    /// <summary>
    /// Writes up to two random comments, recording the outcome of each.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="random">The source of randomness.</param>
    /// <param name="transcript">The transcript the outcomes are added to.</param>
    /// <param name="comments">The comments the document holds so far, to which each comment written is added.</param>
    private static void WriteRandomComments(ref Utf8TomlWriter writer, Random random, List<string> transcript, List<string> comments)
    {
        while (random.Next(4) == 0)
        {
            string text = random.Next(12) switch
            {
                0 => string.Empty,
                1 => " \"] = { # \U0001F600",
                2 => " bad\u0001",
                _ => " c" + comments.Count.ToString(CultureInfo.InvariantCulture),
            };

            bool inline = random.Next(2) == 0;
            string outcome;
            try
            {
                if (inline)
                    writer.WriteInlineComment(text);
                else
                    writer.WriteComment(text);

                comments.Add(text);
                outcome = "ok";
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                outcome = exception.GetType().Name + ": " + exception.Message;
            }

            transcript.Add((inline ? "inline comment " : "comment ") + outcome);
        }
    }

    /// <summary>
    /// Writes a seeded random document, recording the outcome of each operation, then the bytes and the byte counts.
    /// </summary>
    /// <param name="seed">The seed that chooses the operations.</param>
    /// <param name="render">Whether the writer renders the document, as the serializer's writer does.</param>
    /// <param name="comments">
    /// The list that receives the comments of a document written with comments, those of an unfinished document left out,
    /// or <see langword="null" /> for a document without them. Either way the other operations are the same.
    /// </param>
    /// <param name="firstDocumentOnly">Whether to stop when the root table first closes.</param>
    /// <param name="styled">
    /// Whether values, containers and members take random styles. The operations are the same either way.
    /// </param>
    /// <returns>The transcript.</returns>
    /// <remarks>
    /// The operations are chosen from a model of the writer's state that advances only when an operation succeeds, so
    /// two writers that behave alike are given the same operations. The model never writes anything but tables into an
    /// array started with <see cref="Utf8TomlWriter.WriteStartArrayOfTables" /> once it holds an element, as the
    /// method's contract requires.
    /// </remarks>
    private static List<string> WriteRandomDocument(int seed, bool render, List<string>? comments = null, bool firstDocumentOnly = false, bool styled = false)
    {
        var random = new Random(seed);
        var buffer = new ArrayBufferWriter<byte>(seed % 3 == 0 ? 1 : 256);
        int maxDepth = random.Next(5) == 0 ? random.Next(1, 6) : 0;
        var writer = new Utf8TomlWriter(buffer, new TomlWriterOptions { MaxDepth = maxDepth });
        if (render)
            writer.BeginSerialization(new TomlWriteStack());

        var transcript = new List<string>();
        try
        {
            var model = new RandomDocumentModel(random, wide: seed % 11 == 0);
            var commentRandom = new Random(~seed);
            RandomStyler? styler = styled ? new RandomStyler(new Random(seed ^ 0x5A5A)) : null;
            int steps = random.Next(1, 160);
            for (int step = 0; step < steps && !(firstDocumentOnly && model.IsComplete); step++)
            {
                if (comments is not null)
                    WriteRandomComments(ref writer, commentRandom, transcript, comments);

                RandomOperation operation = model.Next();
                string outcome;
                try
                {
                    if (styler is null)
                        Apply(ref writer, operation);
                    else
                        styler.Apply(ref writer, operation, model.IsInArrayOfTables);

                    model.Applied(operation);
                    outcome = "ok";
                    if (operation.Kind == RandomOperationKind.Reset)
                        comments?.Clear();
                }
                catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or TomlSerializationException)
                {
                    outcome = exception.GetType().Name + ": " + exception.Message + " | " + (exception as ArgumentException)?.ParamName;
                }

                transcript.Add(operation.Kind + " " + outcome);
            }

            if (!model.IsComplete)
                comments?.Clear();

            transcript.Add("bytes " + Convert.ToHexString(buffer.WrittenSpan));
            transcript.Add("counts " + writer.BytesCommitted.ToString(CultureInfo.InvariantCulture) + " " + writer.BytesPending.ToString(CultureInfo.InvariantCulture));
            transcript.Add("depth " + writer.Depth.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            if (render)
                writer.EndSerialization();
        }

        return transcript;
    }

    /// <summary>
    /// Applies one random operation to a writer.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operation.</param>
    private static void Apply(ref Utf8TomlWriter writer, RandomOperation operation)
    {
        switch (operation.Kind)
        {
            case RandomOperationKind.StartTable: writer.WriteStartTable(); break;
            case RandomOperationKind.EndTable: writer.WriteEndTable(); break;
            case RandomOperationKind.StartArray: writer.WriteStartArray(); break;
            case RandomOperationKind.StartArrayOfTables: writer.WriteStartArrayOfTables(); break;
            case RandomOperationKind.EndArray: writer.WriteEndArray(); break;
            case RandomOperationKind.PropertyName: writer.WritePropertyName(operation.Text!); break;
            case RandomOperationKind.UseKeys: writer.UsePropertyKeys(operation.Keys!); break;
            case RandomOperationKind.String: writer.WriteString(operation.Text!); break;
            case RandomOperationKind.Integer: writer.WriteInteger(operation.Integer); break;
            case RandomOperationKind.Float: writer.WriteFloat(operation.Float); break;
            case RandomOperationKind.Boolean: writer.WriteBoolean(operation.Integer != 0); break;
            case RandomOperationKind.OffsetDateTime: writer.WriteOffsetDateTime(new DateTimeOffset(operation.Integer, TimeSpan.FromMinutes(operation.Offset))); break;
            case RandomOperationKind.LocalDateTime: writer.WriteLocalDateTime(new DateTime(operation.Integer)); break;
            case RandomOperationKind.LocalDate: writer.WriteLocalDate(DateOnly.FromDayNumber((int)operation.Integer)); break;
            case RandomOperationKind.LocalTime: writer.WriteLocalTime(new TimeOnly(operation.Integer)); break;
            case RandomOperationKind.Reset: writer.Reset(); break;
            case RandomOperationKind.Flush: writer.Flush(); break;
            default: throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    /// <summary>
    /// Builds random text from every class of character the writer encodes differently.
    /// </summary>
    /// <param name="random">The source of randomness.</param>
    /// <param name="length">The number of pieces.</param>
    /// <returns>The text.</returns>
    private static string RandomText(Random random, int length)
    {
        var text = new StringBuilder();
        for (int i = 0; i < length; i++)
        {
            switch (random.Next(9))
            {
                case 0: text.Append((char)random.Next(0, 0x20)); break;
                case 1: text.Append((char)random.Next(0x80, 0x800)); break;
                case 2: text.Append((char)random.Next(0x800, 0xD800)); break;
                case 3: text.Append("\U0001F680"); break;
                case 4: text.Append(random.Next(2) == 0 ? '"' : '\\'); break;
                case 5: text.Append('\u007f'); break;
                case 6: text.Append((char)random.Next(0xE000, 0x10000)); break;
                default: text.Append((char)random.Next(0x20, 0x7F)); break;
            }
        }

        return text.ToString();
    }
}
