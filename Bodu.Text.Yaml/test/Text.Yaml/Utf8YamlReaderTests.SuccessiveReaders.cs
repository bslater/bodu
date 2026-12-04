// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.SuccessiveReaders.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that a reader reads every token as it would alone when other readers are made on the same thread while it
/// is in use: before it is read, part way through it, between its copies, around a reader that fails to parse, under a
/// document that views it, and on several threads at once. The documents are large enough that a reader's rows are
/// written into a buffer allocated for them.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>The number of items in each document these tests read, enough for its rows to need an allocated buffer.</summary>
    private const int SuccessiveReaderItems = 420;

    /// <summary>
    /// Verifies that a reader made before another reader on the same thread, and read only after it, reads every token
    /// as it reads them alone, as does the later reader.
    /// </summary>
    /// <param name="rich">Whether the documents hold quoted scalars, anchors, aliases and tags.</param>
    [TestMethod]
    [DataRow(false, DisplayName = "documents in the simple block form")]
    [DataRow(true, DisplayName = "documents with quoted scalars, anchors, aliases and tags")]
    public void Read_WhenAnotherReaderIsMadeBeforeAReaderIsRead_ShouldReadEveryTokenAsAlone(bool rich)
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 1, rich);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 2, rich);
        List<string> firstAlone = ReadAllTokens(first);
        List<string> secondAlone = ReadAllTokens(second);

        var firstReader = new Utf8YamlReader(first);
        var secondReader = new Utf8YamlReader(second);
        List<string> firstTokens = ReadTokens(ref firstReader, int.MaxValue);
        List<string> secondTokens = ReadTokens(ref secondReader, int.MaxValue);

        CollectionAssert.AreEqual(firstAlone, firstTokens);
        CollectionAssert.AreEqual(secondAlone, secondTokens);
    }

    /// <summary>
    /// Verifies that a reader read part way, then left while another reader is made and read on the same thread, goes
    /// on from where it was and reads every remaining token as it reads them alone.
    /// </summary>
    /// <param name="rich">Whether the documents hold quoted scalars, anchors, aliases and tags.</param>
    [TestMethod]
    [DataRow(false, DisplayName = "documents in the simple block form")]
    [DataRow(true, DisplayName = "documents with quoted scalars, anchors, aliases and tags")]
    public void Read_WhenAnotherReaderIsMadePartWayThroughAReader_ShouldGoOnFromWhereItWas(bool rich)
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 3, rich);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 4, rich);
        List<string> firstAlone = ReadAllTokens(first);

        var firstReader = new Utf8YamlReader(first);
        List<string> firstTokens = ReadTokens(ref firstReader, 997);
        var secondReader = new Utf8YamlReader(second);
        _ = ReadTokens(ref secondReader, int.MaxValue);
        firstTokens.AddRange(ReadTokens(ref firstReader, int.MaxValue));

        CollectionAssert.AreEqual(firstAlone, firstTokens);
    }

    /// <summary>
    /// Verifies that a copy of a reader read part way, taken before another reader is made on the same thread, goes on
    /// from where the reader was.
    /// </summary>
    [TestMethod]
    public void Read_WhenACopyOfAReaderIsReadAfterAnotherReaderIsMade_ShouldGoOnFromWhereTheReaderWas()
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 5, rich: true);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 6, rich: true);
        List<string> firstAlone = ReadAllTokens(first);

        var original = new Utf8YamlReader(first);
        List<string> tokens = ReadTokens(ref original, 301);
        Utf8YamlReader copy = original;
        var secondReader = new Utf8YamlReader(second);
        _ = ReadTokens(ref secondReader, int.MaxValue);
        tokens.AddRange(ReadTokens(ref copy, int.MaxValue));

        CollectionAssert.AreEqual(firstAlone, tokens);
    }

    /// <summary>
    /// Verifies that a reader made on the same thread between two others that fails to parse its document throws
    /// <see cref="YamlFormatException" />, and leaves the reader before it and the reader after it reading every token
    /// as they read them alone.
    /// </summary>
    /// <param name="rich">Whether the documents hold quoted scalars, anchors, aliases and tags.</param>
    [TestMethod]
    [DataRow(false, DisplayName = "documents in the simple block form")]
    [DataRow(true, DisplayName = "documents with quoted scalars, anchors, aliases and tags")]
    public void Ctor_WhenAReaderBetweenTwoOthersFailsToParse_ShouldLeaveTheOthersReadingAsAlone(bool rich)
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 7, rich);
        byte[] malformed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(BuildSuccessiveDocument(SuccessiveReaderItems, 8, rich)) + "- [unclosed\n");
        byte[] third = BuildSuccessiveDocument(SuccessiveReaderItems, 9, rich);
        List<string> firstAlone = ReadAllTokens(first);
        List<string> thirdAlone = ReadAllTokens(third);

        var firstReader = new Utf8YamlReader(first);
        List<string> firstTokens = ReadTokens(ref firstReader, 499);
        _ = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            _ = new Utf8YamlReader(malformed);
        });
        var thirdReader = new Utf8YamlReader(third);
        firstTokens.AddRange(ReadTokens(ref firstReader, int.MaxValue));
        List<string> thirdTokens = ReadTokens(ref thirdReader, int.MaxValue);

        CollectionAssert.AreEqual(firstAlone, firstTokens);
        CollectionAssert.AreEqual(thirdAlone, thirdTokens);
    }

    /// <summary>
    /// Verifies that the decoded text of a quoted scalar a reader returned as a span stays as it was after other readers
    /// are made and read on the same thread, and after the reader itself is read on.
    /// </summary>
    [TestMethod]
    public void TryGetStringUtf8_WhenOtherReadersAreMadeAfterwards_ShouldKeepTheSpanItReturned()
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 10, rich: true);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 11, rich: true);

        var firstReader = new Utf8YamlReader(first);
        Utf8YamlReader fromStart = firstReader;
        ReadOnlySpan<byte> quoted = default;
        while (firstReader.Read())
        {
            if (firstReader.TokenType == YamlTokenType.String && firstReader.TryGetStringUtf8(out ReadOnlySpan<byte> utf8) && utf8.IndexOf((byte)'"') >= 0)
            {
                quoted = utf8;
                break;
            }
        }

        byte[] expected = quoted.ToArray();
        _ = ReadTokens(ref firstReader, int.MaxValue);
        var secondReader = new Utf8YamlReader(second);
        _ = ReadTokens(ref secondReader, int.MaxValue);
        var thirdReader = new Utf8YamlReader(second);
        _ = ReadTokens(ref thirdReader, int.MaxValue);
        List<string> again = ReadTokens(ref fromStart, int.MaxValue);

        Assert.IsNotEmpty(expected, "The document holds no decoded scalar with a quotation mark.");
        Assert.IsTrue(quoted.SequenceEqual(expected), "The span the first reader returned changed.");
        CollectionAssert.AreEqual(ReadAllTokens(first), again);
    }

    /// <summary>
    /// Verifies that a copy of a reader taken before the reader read to the end, read after another reader on the same
    /// thread took the reader's rows, reads its source again and every token as the reader read them alone.
    /// </summary>
    /// <param name="rich">Whether the documents hold quoted scalars, anchors, aliases and tags.</param>
    [TestMethod]
    [DataRow(false, DisplayName = "documents in the simple block form")]
    [DataRow(true, DisplayName = "documents with quoted scalars, anchors, aliases and tags")]
    public void Read_WhenACopyIsReadAfterTheReaderReadToTheEndAndAnotherReaderWasMade_ShouldReadEveryTokenAsAlone(bool rich)
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 14, rich);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 15, rich);
        List<string> firstAlone = ReadAllTokens(first);

        var firstReader = new Utf8YamlReader(first);
        Utf8YamlReader copy = firstReader;
        _ = ReadTokens(ref firstReader, int.MaxValue);
        var secondReader = new Utf8YamlReader(second);
        List<string> copyTokens = ReadTokens(ref copy, int.MaxValue);
        List<string> secondTokens = ReadTokens(ref secondReader, int.MaxValue);

        CollectionAssert.AreEqual(firstAlone, copyTokens);
        CollectionAssert.AreEqual(ReadAllTokens(second), secondTokens);
    }

    /// <summary>
    /// Verifies that a copy of a reader made with options other than the defaults, read after another reader on the
    /// same thread took the reader's rows, reads its source again under the reader's own options, and so reads every
    /// token as the reader reads them alone with those options: Booleans and octal integers of YAML 1.1, the duplicate
    /// key the policy keeps, the merge key as the policy reads it, and a document as deep as the maximum depth.
    /// </summary>
    /// <param name="version">The specification version.</param>
    /// <param name="duplicates">The duplicate-key policy.</param>
    /// <param name="merge">The merge-key policy.</param>
    /// <param name="maxDepth">The maximum depth, three being the documents' own depth.</param>
    [TestMethod]
    [DataRow(YamlSpecVersion.V1_1, YamlDuplicateKeyBehavior.UseLast, YamlMergeKeyBehavior.PreserveAsNormalKey, 3)]
    [DataRow(YamlSpecVersion.V1_1, YamlDuplicateKeyBehavior.UseFirst, YamlMergeKeyBehavior.Disabled, 0)]
    [DataRow(YamlSpecVersion.V1_2, YamlDuplicateKeyBehavior.UseLast, YamlMergeKeyBehavior.Expand, 3)]
    [DataRow(YamlSpecVersion.V1_2, YamlDuplicateKeyBehavior.UseFirst, YamlMergeKeyBehavior.PreserveAsNormalKey, 64)]
    public void Read_WhenAReaderMadeWithOptionsGaveItsRowsUp_ShouldReadItsSourceAgainUnderThoseOptions(
        YamlSpecVersion version,
        YamlDuplicateKeyBehavior duplicates,
        YamlMergeKeyBehavior merge,
        int maxDepth)
    {
        var options = new YamlReaderOptions { SpecVersion = version, DuplicateKeyBehavior = duplicates, MergeKeyBehavior = merge, MaxDepth = maxDepth };
        byte[] first = BuildOptionSensitiveDocument(SuccessiveReaderItems, 31);
        byte[] second = BuildOptionSensitiveDocument(SuccessiveReaderItems, 32);
        List<string> firstAlone = ReadAllTokens(first, options);
        List<string> secondAlone = ReadAllTokens(second, options);

        var firstReader = new Utf8YamlReader(first, options);
        Utf8YamlReader copy = firstReader;
        _ = ReadTokens(ref firstReader, int.MaxValue);
        var secondReader = new Utf8YamlReader(second, options);
        Assert.IsEmpty(copy.Store.Rows, "The later reader did not take the first reader's rows.");
        List<string> copyTokens = ReadTokens(ref copy, int.MaxValue);
        List<string> secondTokens = ReadTokens(ref secondReader, int.MaxValue);

        CollectionAssert.AreEqual(firstAlone, copyTokens);
        CollectionAssert.AreEqual(secondAlone, secondTokens);
    }

    /// <summary>
    /// Verifies that a reader made with option values beyond the defined ones keeps its rows when another reader is
    /// made on the same thread if the store cannot hold those values while it has no rows, and gives them up and reads
    /// its source again under exactly those values if it can, reading every token as it reads them alone either way.
    /// </summary>
    /// <param name="version">The specification version's value.</param>
    /// <param name="duplicates">The duplicate-key policy's value.</param>
    /// <param name="merge">The merge-key policy's value.</param>
    /// <param name="givesRowsUp">Whether the store can hold the values, and so gives its rows up.</param>
    [TestMethod]
    [DataRow(0, 2, 127, true)]
    [DataRow(255, 2, 1, true)]
    [DataRow(0, 2, 128, false)]
    [DataRow(256, 2, 0, false)]
    [DataRow(1, 256, 0, false)]
    [DataRow(1, 255, 0, true)]
    [DataRow(-1, 2, 0, false)]
    public void Read_WhenAReaderIsMadeWithUndefinedOptionValues_ShouldReadItsSourceAgainOnlyUnderThoseValues(int version, int duplicates, int merge, bool givesRowsUp)
    {
        var options = new YamlReaderOptions
        {
            SpecVersion = (YamlSpecVersion)version,
            DuplicateKeyBehavior = (YamlDuplicateKeyBehavior)duplicates,
            MergeKeyBehavior = (YamlMergeKeyBehavior)merge,
        };
        // A duplicate-key policy beyond the defined ones rejects a duplicate key, so its documents hold none.
        bool duplicateKeys = (uint)duplicates <= (uint)YamlDuplicateKeyBehavior.UseLast && duplicates != 0;
        byte[] first = BuildOptionSensitiveDocument(SuccessiveReaderItems, 33, duplicateKeys);
        byte[] second = BuildOptionSensitiveDocument(SuccessiveReaderItems, 34, duplicateKeys);
        List<string> firstAlone = ReadAllTokens(first, options);

        var firstReader = new Utf8YamlReader(first, options);
        Utf8YamlReader copy = firstReader;
        _ = ReadTokens(ref firstReader, int.MaxValue);
        var secondReader = new Utf8YamlReader(second, options);
        Assert.AreEqual(givesRowsUp, copy.Store.Rows.Length == 0, "Whether the first reader gave its rows up.");
        List<string> copyTokens = ReadTokens(ref copy, int.MaxValue);
        _ = ReadTokens(ref secondReader, int.MaxValue);

        CollectionAssert.AreEqual(firstAlone, copyTokens);
    }

    /// <summary>
    /// Verifies that a document viewing a reader's value, made after another reader was made on the same thread, and a
    /// document viewing the later reader's value, read their values as they are after further readers are made.
    /// </summary>
    [TestMethod]
    public void ParseValue_WhenReadersAreMadeAroundTheDocuments_ShouldViewTheirOwnValues()
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 12, rich: false);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 13, rich: false);

        var firstReader = new Utf8YamlReader(first);
        var secondReader = new Utf8YamlReader(second);
        Assert.IsTrue(firstReader.Read());
        Assert.IsTrue(secondReader.Read());
        YamlDocument firstDocument = YamlDocument.ParseValue(ref firstReader);
        YamlDocument secondDocument = YamlDocument.ParseValue(ref secondReader);
        var thirdReader = new Utf8YamlReader(first);
        _ = ReadTokens(ref thirdReader, int.MaxValue);
        var fourthReader = new Utf8YamlReader(second);
        _ = ReadTokens(ref fourthReader, int.MaxValue);

        AssertSuccessiveDocument(firstDocument, 12);
        AssertSuccessiveDocument(secondDocument, 13);
    }

    /// <summary>
    /// Verifies that readers made and read in turn on several threads at once each read every token as they read them
    /// alone.
    /// </summary>
    [TestMethod]
    public void Read_WhenReadersAreMadeOnSeveralThreads_ShouldReadEveryTokenAsAlone()
    {
        byte[][] documents = [.. Enumerable.Range(20, 4).Select(seed => BuildSuccessiveDocument(SuccessiveReaderItems, seed, rich: seed % 2 == 0))];
        List<string>[] alone = [.. documents.Select(ReadAllTokens)];
        int mismatches = 0;

        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 4 }, worker =>
        {
            for (int round = 0; round < 6; round++)
            {
                int a = (worker + round) % documents.Length;
                int b = (worker + round + 1) % documents.Length;
                var first = new Utf8YamlReader(documents[a]);
                List<string> firstTokens = ReadTokens(ref first, 211);
                var second = new Utf8YamlReader(documents[b]);
                firstTokens.AddRange(ReadTokens(ref first, int.MaxValue));
                List<string> secondTokens = ReadTokens(ref second, int.MaxValue);
                if (!firstTokens.SequenceEqual(alone[a]) || !secondTokens.SequenceEqual(alone[b]))
                    Interlocked.Increment(ref mismatches);
            }
        });

        Assert.AreEqual(0, mismatches);
    }

    /// <summary>
    /// Builds a sequence of mappings, each item seven lines or more, in the simple block form or with quoted scalars,
    /// anchors, aliases and tags, written so that the rows of documents of the same number of items fit the same
    /// buffer.
    /// </summary>
    /// <param name="items">The number of items.</param>
    /// <param name="seed">The value that varies the document's scalars.</param>
    /// <param name="rich">Whether the document holds quoted scalars, anchors, aliases and tags.</param>
    /// <returns>The UTF-8 YAML bytes.</returns>
    private static byte[] BuildSuccessiveDocument(int items, int seed, bool rich)
    {
        var yaml = new StringBuilder();
        for (int i = 0; i < items; i++)
        {
            string n = (i + (seed * 1000)).ToString(CultureInfo.InvariantCulture);
            yaml.Append("- id: ").Append(n).Append('\n');
            if (rich)
                yaml.Append("  name: \"item \\\"").Append(n).Append("\\\" \\t done\"\n");
            else
                yaml.Append("  name: item ").Append(n).Append('\n');

            yaml.Append("  price: ").Append(n).Append(".25\n");
            yaml.Append("  active: ").Append(i % 3 == 0 ? "true" : "false").Append('\n');
            if (rich)
            {
                yaml.Append("  tags: &t").Append(n).Append('\n');
                yaml.Append("    - a\n    - 'b c'\n    - !!str ").Append(n).Append('\n');
                yaml.Append("  again: *t").Append(n).Append('\n');
            }
            else
            {
                yaml.Append("  tags:\n    - a\n    - b").Append(n).Append('\n');
            }
        }

        return Encoding.UTF8.GetBytes(yaml.ToString());
    }

    /// <summary>
    /// Builds a sequence of mappings, three containers deep, whose tokens depend on the reader's options: Booleans and
    /// an octal integer of YAML 1.1, a duplicate key, unless left out, and a merge key, written so that the rows of
    /// documents of the same number of items fit the same buffer.
    /// </summary>
    /// <param name="items">The number of items.</param>
    /// <param name="seed">The value that varies the document's scalars.</param>
    /// <param name="duplicateKeys">Whether each item repeats a key.</param>
    /// <returns>The UTF-8 YAML bytes.</returns>
    private static byte[] BuildOptionSensitiveDocument(int items, int seed, bool duplicateKeys = true)
    {
        var yaml = new StringBuilder();
        for (int i = 0; i < items; i++)
        {
            string n = (i + (seed * 1000)).ToString(CultureInfo.InvariantCulture);
            yaml.Append("- id: ").Append(n).Append('\n');
            yaml.Append("  flag: ").Append(i % 2 == 0 ? "yes" : "off").Append('\n');
            yaml.Append("  octal: 0").Append(i % 8).Append("17\n");
            yaml.Append("  dup: first").Append(n).Append('\n');
            yaml.Append(duplicateKeys ? "  dup: last" : "  pud: last").Append(n).Append('\n');
            yaml.Append("  base: &b").Append(n).Append('\n');
            yaml.Append("    x: ").Append(n).Append('\n');
            yaml.Append("  merged:\n");
            yaml.Append("    <<: *b").Append(n).Append('\n');
            yaml.Append("    y: 2\n");
        }

        return Encoding.UTF8.GetBytes(yaml.ToString());
    }

    /// <summary>
    /// Asserts that a document is the simple sequence <see cref="BuildSuccessiveDocument" /> builds for a seed.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="seed">The seed the document was built with.</param>
    private static void AssertSuccessiveDocument(YamlDocument document, int seed)
    {
        YamlElement root = document.RootElement;
        Assert.AreEqual(SuccessiveReaderItems, root.GetSequenceLength());
        int i = 0;
        foreach (YamlElement item in root.EnumerateSequence())
        {
            long n = i + (seed * 1000L);
            Assert.AreEqual(n, item.GetProperty("id").GetInt64());
            Assert.AreEqual("item " + n.ToString(CultureInfo.InvariantCulture), item.GetProperty("name").GetString());
            Assert.AreEqual("b" + n.ToString(CultureInfo.InvariantCulture), item.GetProperty("tags").EnumerateSequence().Last().GetString());
            i++;
        }
    }

    /// <summary>
    /// Reads every token of a document with a reader of its own.
    /// </summary>
    /// <param name="document">The document's UTF-8 bytes.</param>
    /// <returns>A description of each token.</returns>
    private static List<string> ReadAllTokens(byte[] document)
    {
        var reader = new Utf8YamlReader(document);
        return ReadTokens(ref reader, int.MaxValue);
    }

    /// <summary>
    /// Reads every token of a document with a reader of its own, made with options.
    /// </summary>
    /// <param name="document">The document's UTF-8 bytes.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>A description of each token.</returns>
    private static List<string> ReadAllTokens(byte[] document, YamlReaderOptions options)
    {
        var reader = new Utf8YamlReader(document, options);
        return ReadTokens(ref reader, int.MaxValue);
    }

    /// <summary>
    /// Reads up to a number of tokens, describing each by its type and value.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="limit">The most tokens to read.</param>
    /// <returns>A description of each token read.</returns>
    private static List<string> ReadTokens(ref Utf8YamlReader reader, int limit)
    {
        var tokens = new List<string>();
        while (tokens.Count < limit && reader.Read())
        {
            string value = reader.TokenType switch
            {
                YamlTokenType.PropertyName or YamlTokenType.String => reader.GetString(),
                YamlTokenType.Integer => reader.GetInt64().ToString(CultureInfo.InvariantCulture),
                YamlTokenType.Float => reader.GetDouble().ToString("R", CultureInfo.InvariantCulture),
                YamlTokenType.Boolean => reader.GetBoolean() ? "true" : "false",
                _ => string.Empty,
            };
            tokens.Add(string.Create(CultureInfo.InvariantCulture, $"{reader.TokenType} {value} {reader.CurrentDepth}"));
        }

        return tokens;
    }
}
