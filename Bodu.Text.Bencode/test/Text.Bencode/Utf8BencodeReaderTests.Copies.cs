// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReaderTests.Copies.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Bencode.Reader;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that a copy of a <see cref="Utf8BencodeReader" /> reads independently of the reader it was copied from, as
/// a copy of <see cref="System.Text.Json.Utf8JsonReader" /> does: a copy read ahead, or read in turn with the original,
/// leaves each of them reading exactly as a fresh reader does, under every key leniency (bslater/bodu#1398).
/// </summary>
public partial class Utf8BencodeReaderTests
{
    /// <summary>
    /// Describes a document that a reader and its copies read under one key leniency.
    /// </summary>
    /// <param name="Name">The short label that identifies the row in failure diagnostics.</param>
    /// <param name="Document">The document, as Latin-1 text.</param>
    /// <param name="AllowUnsortedKeys">Whether the reader accepts dictionary keys out of order.</param>
    /// <param name="AllowDuplicateKeys">Whether the reader accepts a repeated dictionary key.</param>
    public sealed record ReaderCopyKat(string Name, string Document, bool AllowUnsortedKeys, bool AllowDuplicateKeys) : IKat
    {
        /// <summary>
        /// Gets the reader options the row reads its document with.
        /// </summary>
        /// <value>The options, with the row's key leniency and the default maximum depth.</value>
        public BencodeReaderOptions Options =>
            new() { AllowUnsortedKeys = AllowUnsortedKeys, AllowDuplicateKeys = AllowDuplicateKeys };
    }

    /// <summary>
    /// Describes one entry of a reader's transcript: a token, the end of the document, or the failure the reader threw.
    /// </summary>
    /// <param name="TokenType">The token's type; <see cref="BencodeTokenType.None" /> for the end or a failure.</param>
    /// <param name="TokenStartIndex">The token's offset.</param>
    /// <param name="CurrentDepth">The depth after the token.</param>
    /// <param name="BytesConsumed">The bytes consumed after the token.</param>
    /// <param name="ValueLength">The length of the token's value.</param>
    /// <param name="Failure">The failure's message and offset, or <see langword="null" /> for a token or the end.</param>
    private readonly record struct TranscriptEntry(
        BencodeTokenType TokenType,
        int TokenStartIndex,
        int CurrentDepth,
        int BytesConsumed,
        int ValueLength,
        string? Failure);

    /// <summary>
    /// Provides the documents the copy tests read, each under the four key leniencies: dictionaries and lists nested to
    /// the maximum depth, sibling dictionaries at one depth whose keys repeat between them, keys out of order and
    /// repeated, and dictionaries with more keys than the reader compares one by one.
    /// </summary>
    /// <returns>The copy rows.</returns>
    public static IEnumerable<object[]> ReaderCopyCases()
    {
        (string Name, string Document)[] documents =
        [
            ("one dictionary", "d1:ai1e1:bi2ee"),
            ("nested dictionaries and lists", "d1:ad1:xi1e1:yd1:pi1e1:qi2eee1:bli1ed1:ki2eee1:cd1:zi3eee"),
            ("sibling dictionaries in a list", "ld1:ai1e1:bi2eed1:ai3e1:bi4eed1:ci5eee"),
            ("keys out of order", "d1:bi1e1:ai2e1:cd1:zi1e1:yi2eee"),
            ("key names repeated between sibling dictionaries", "d1:bld1:bi1e1:ai2eed1:ai3e1:bi4eee1:ad1:ci5e1:bi6eee"),
            ("a repeated key after a nested dictionary", "d1:bi1e1:ad1:ai1ee1:bi2ee"),
            ("a repeated key in sorted position", "d1:ai1e1:ai2ee"),
            ("dictionaries nested to the maximum depth", NestedDictionaries(BencodeSerializerOptions.DefaultMaxDepth)),
            ("lists nested to the maximum depth around a dictionary", NestedLists(BencodeSerializerOptions.DefaultMaxDepth)),
            ("a dictionary of a hundred keys out of order", ManyKeys(100, 37, endWithRepeat: false)),
            ("sibling dictionaries of eighty keys out of order", "l" + ManyKeys(80, 31, endWithRepeat: false) + ManyKeys(80, 47, endWithRepeat: false) + "e"),
            ("a dictionary of a hundred keys whose last repeats one", ManyKeys(100, 37, endWithRepeat: true)),
        ];

        foreach ((string name, string document) in documents)
        {
            foreach ((bool unsorted, bool duplicates) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                string leniency = (unsorted, duplicates) switch
                {
                    (false, false) => "strict",
                    (true, false) => "unsorted keys",
                    (false, true) => "duplicate keys",
                    _ => "unsorted and duplicate keys",
                };

                yield return [new ReaderCopyKat(name + ", " + leniency, document, unsorted, duplicates)];
            }
        }
    }

    /// <summary>
    /// Verifies that the original reader reads every entry of a dictionary after a copy of it, taken at the
    /// dictionary's start, has read the first entry's key and value: the reproduction of bslater/bodu#1398, where the
    /// original instead failed on its first key as a repeat of itself.
    /// </summary>
    [TestMethod]
    public void Read_WhenACopyReadsTheFirstEntry_ShouldLeaveTheOriginalReadingEveryEntry()
    {
        var reader = new Utf8BencodeReader("d1:ai1e1:bi2ee"u8);
        Assert.IsTrue(reader.Read());
        Utf8BencodeReader copy = reader;
        Assert.IsTrue(copy.Read());
        Assert.IsTrue(copy.Read());

        var rest = new List<BencodeTokenType>();
        while (reader.Read())
            rest.Add(reader.TokenType);

        CollectionAssert.AreEqual(
            new[]
            {
                BencodeTokenType.PropertyName,
                BencodeTokenType.Integer,
                BencodeTokenType.PropertyName,
                BencodeTokenType.Integer,
                BencodeTokenType.EndDictionary,
            },
            rest);
    }

    /// <summary>
    /// Verifies that a copy taken at any token and read ahead by any number of tokens leaves the reader it was copied
    /// from reading the rest of the document as a fresh reader does: the same tokens, offsets, depths and values, and
    /// the same failure where the document has one.
    /// </summary>
    /// <param name="kat">The document and its key leniency.</param>
    [TestMethod]
    [DynamicData(
        nameof(ReaderCopyCases),
        DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName),
        DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Read_WhenACopyReadsAhead_ShouldLeaveTheOriginalReadingAsAFreshReaderDoes(ReaderCopyKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = Bytes(kat.Document);
        List<TranscriptEntry> fresh = ReadEntireTranscript(data, kat.Options);
        for (int before = 0; before < fresh.Count; before++)
        {
            foreach (int ahead in LookaheadCounts(fresh.Count - before))
            {
                var reader = new Utf8BencodeReader(data, kat.Options);
                _ = ReadTranscript(ref reader, before);
                Utf8BencodeReader copy = reader;
                _ = ReadTranscript(ref copy, ahead);
                List<TranscriptEntry> rest = ReadTranscript(ref reader, int.MaxValue);

                CollectionAssert.AreEqual(
                    fresh.GetRange(before, fresh.Count - before),
                    rest,
                    string.Create(CultureInfo.InvariantCulture, $"{kat.Name}: a copy taken after {before} tokens and read {ahead} ahead"));
            }
        }
    }

    /// <summary>
    /// Verifies that a copy and the reader it was copied from, read in turn, the copy by one, two or three tokens at a
    /// time and the original by one, each read the rest of the document as a fresh reader does.
    /// </summary>
    /// <param name="kat">The document and its key leniency.</param>
    [TestMethod]
    [DynamicData(
        nameof(ReaderCopyCases),
        DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName),
        DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Read_WhenACopyAndTheOriginalReadInTurn_ShouldEachReadAsAFreshReaderDoes(ReaderCopyKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = Bytes(kat.Document);
        List<TranscriptEntry> fresh = ReadEntireTranscript(data, kat.Options);
        for (int before = 0; before < fresh.Count; before++)
        {
            List<TranscriptEntry> expected = fresh.GetRange(before, fresh.Count - before);
            for (int stride = 1; stride <= 3; stride++)
            {
                var reader = new Utf8BencodeReader(data, kat.Options);
                _ = ReadTranscript(ref reader, before);
                Utf8BencodeReader copy = reader;
                var readerTokens = new List<TranscriptEntry>();
                var copyTokens = new List<TranscriptEntry>();
                while (!HasEnded(readerTokens) || !HasEnded(copyTokens))
                {
                    if (!HasEnded(copyTokens))
                        copyTokens.AddRange(ReadTranscript(ref copy, stride));

                    if (!HasEnded(readerTokens))
                        readerTokens.AddRange(ReadTranscript(ref reader, 1));
                }

                string message = string.Create(CultureInfo.InvariantCulture, $"{kat.Name}: a copy taken after {before} tokens and read {stride} at a time");
                CollectionAssert.AreEqual(expected, readerTokens, message + ", the original");
                CollectionAssert.AreEqual(expected, copyTokens, message + ", the copy");
            }
        }
    }

    /// <summary>
    /// Verifies that a copy that skips the value of a property, read on the property's name, leaves the reader it was
    /// copied from reading that value and every token after it as a fresh reader does.
    /// </summary>
    /// <param name="kat">The document and its key leniency.</param>
    [TestMethod]
    [DynamicData(
        nameof(ReaderCopyCases),
        DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName),
        DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Skip_WhenACopySkipsAPropertysValue_ShouldLeaveTheOriginalReadingAsAFreshReaderDoes(ReaderCopyKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = Bytes(kat.Document);
        List<TranscriptEntry> fresh = ReadEntireTranscript(data, kat.Options);
        for (int before = 1; before < fresh.Count; before++)
        {
            if (fresh[before - 1].TokenType != BencodeTokenType.PropertyName)
                continue;

            var reader = new Utf8BencodeReader(data, kat.Options);
            _ = ReadTranscript(ref reader, before);
            Utf8BencodeReader copy = reader;
            try
            {
                copy.Skip();
                _ = ReadTranscript(ref copy, 1);
            }
            catch (BencodeFormatException)
            {
                // The copy met the document's failure, which the original must meet too.
            }

            List<TranscriptEntry> rest = ReadTranscript(ref reader, int.MaxValue);

            CollectionAssert.AreEqual(
                fresh.GetRange(before, fresh.Count - before),
                rest,
                string.Create(CultureInfo.InvariantCulture, $"{kat.Name}: a copy that skipped the value after {before} tokens"));
        }
    }

    /// <summary>
    /// Returns the numbers of tokens a copy reads ahead: every number up to sixteen, then each about half as large again
    /// as the one before, and always every token that remains.
    /// </summary>
    /// <param name="remaining">The number of transcript entries after the copy is taken.</param>
    /// <returns>The lookahead counts, ascending.</returns>
    private static IEnumerable<int> LookaheadCounts(int remaining)
    {
        int count = 1;
        while (count < remaining)
        {
            yield return count;
            count = count < 16 ? count + 1 : count + (count / 2);
        }

        yield return remaining;
    }

    /// <summary>
    /// Determines whether a transcript has reached its end: the end of the document or a failure.
    /// </summary>
    /// <param name="transcript">The transcript.</param>
    /// <returns><see langword="true" /> when the transcript's last entry ends it.</returns>
    private static bool HasEnded(List<TranscriptEntry> transcript) =>
        transcript.Count > 0 && transcript[^1].TokenType == BencodeTokenType.None;

    /// <summary>
    /// Reads a document with a fresh reader, returning its whole transcript.
    /// </summary>
    /// <param name="data">The document bytes.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>The transcript, ending in its end or its failure.</returns>
    private static List<TranscriptEntry> ReadEntireTranscript(byte[] data, BencodeReaderOptions options)
    {
        var reader = new Utf8BencodeReader(data, options);
        return ReadTranscript(ref reader, int.MaxValue);
    }

    /// <summary>
    /// Reads up to a number of transcript entries from a reader: one per token, describing its type, offset, depth,
    /// the bytes consumed and its value's length, then one for the end of the document or the failure the reader
    /// throws.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="limit">The most entries to read.</param>
    /// <returns>The entries read.</returns>
    private static List<TranscriptEntry> ReadTranscript(ref Utf8BencodeReader reader, int limit)
    {
        var entries = new List<TranscriptEntry>();
        try
        {
            while (entries.Count < limit)
            {
                if (!reader.Read())
                {
                    entries.Add(default);
                    break;
                }

                entries.Add(new TranscriptEntry(reader.TokenType, reader.TokenStartIndex, reader.CurrentDepth, reader.BytesConsumed, reader.ValueSpan.Length, null));
            }
        }
        catch (BencodeFormatException ex)
        {
            entries.Add(new TranscriptEntry(BencodeTokenType.None, 0, 0, 0, 0, string.Create(CultureInfo.InvariantCulture, $"{ex.Message} at {ex.Offset}")));
        }

        return entries;
    }

    /// <summary>
    /// Builds dictionaries nested to a depth, each holding the next as the value of its first key and an integer after
    /// it, so that each dictionary's previous key matters again once the dictionary inside it ends.
    /// </summary>
    /// <param name="depth">The nesting depth.</param>
    /// <returns>The document, as Latin-1 text.</returns>
    private static string NestedDictionaries(int depth)
    {
        string document = "d1:ai1e1:bi2ee";
        for (int level = 1; level < depth; level++)
            document = "d1:a" + document + "1:bi1ee";

        return document;
    }

    /// <summary>
    /// Builds lists nested to a depth around a dictionary at the deepest level, with an integer after each list's value.
    /// </summary>
    /// <param name="depth">The nesting depth.</param>
    /// <returns>The document, as Latin-1 text.</returns>
    private static string NestedLists(int depth)
    {
        string document = "d1:bi1e1:ai2ee";
        for (int level = 1; level < depth; level++)
            document = "l" + document + "i1ee";

        return document;
    }

    /// <summary>
    /// Builds a dictionary of the keys <c>k0</c>, <c>k1</c> and so on, as many as a count, in an order a multiplier
    /// sets, with an integer value each, optionally followed by a repeat of its first key, <c>k0</c>.
    /// </summary>
    /// <param name="count">The number of distinct keys.</param>
    /// <param name="multiplier">The multiplier, prime to <paramref name="count" />, that orders the keys.</param>
    /// <param name="endWithRepeat">Whether the dictionary ends with a repeat of its first key.</param>
    /// <returns>The dictionary, as Latin-1 text.</returns>
    private static string ManyKeys(int count, int multiplier, bool endWithRepeat)
    {
        var document = new StringBuilder("d");
        for (int i = 0; i < count; i++)
        {
            string key = "k" + ((i * multiplier) % count).ToString(CultureInfo.InvariantCulture);
            document.Append(CultureInfo.InvariantCulture, $"{key.Length}:{key}i{i}e");
        }

        if (endWithRepeat)
            document.Append("2:k0i0e");

        return document.Append('e').ToString();
    }
}
