// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.Copies.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that a copy of a <see cref="Utf8YamlReader" /> reads independently of the reader it was copied from, as a
/// copy of <see cref="System.Text.Json.Utf8JsonReader" /> does: a copy read ahead, or read in turn with the original,
/// leaves each of them reading exactly as a fresh reader does, through aliases that nest the walk deeper than the
/// parser's maximum depth too (bslater/bodu#1398).
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Describes a document that a reader and its copies read.
    /// </summary>
    /// <param name="Name">The short label that identifies the row in failure diagnostics.</param>
    /// <param name="Document">The YAML document.</param>
    public sealed record ReaderCopyKat(string Name, string Document) : IKat;

    /// <summary>
    /// Describes one entry of a reader's transcript: a token, or the end of the document.
    /// </summary>
    /// <param name="TokenType">The token's type; <see cref="YamlTokenType.None" /> for the end.</param>
    /// <param name="CurrentDepth">The depth after the token.</param>
    /// <param name="CurrentRow">The row the token was read from, which fixes its value.</param>
    private readonly record struct TranscriptEntry(YamlTokenType TokenType, int CurrentDepth, int CurrentRow);

    /// <summary>
    /// Provides the documents the copy tests read: mappings and sequences nested in each other and side by side, empty
    /// containers, aliases and merge keys, a scalar document, containers nested near the parser's maximum depth, and
    /// aliases that nest the walk past it.
    /// </summary>
    /// <returns>The copy rows.</returns>
    public static IEnumerable<object[]> ReaderCopyCases()
    {
        yield return [new ReaderCopyKat("a mapping of two entries", "a: 1\nb: 2\n")];
        yield return [new ReaderCopyKat(
            "nested mappings and sequences",
            "a:\n  x: 1\n  y:\n    p: true\n    q: [1, 2.5]\nb:\n  - 1\n  - k: two\n    j: [3, {m: 4}]\n  - []\n  - {}\nc: {z: null}\n")];
        yield return [new ReaderCopyKat("sibling mappings in a sequence", "- a: 1\n  b: 2\n- a: 3\n  b: 4\n- c: 5\n")];
        yield return [new ReaderCopyKat(
            "aliases to containers",
            "base: &b {x: 1, y: [1, 2]}\nlist: &l [*b, *b]\nmore: [*l, *b, *l]\nlast: *b\n")];
        yield return [new ReaderCopyKat("a merge key", "base: &b {x: 1, y: 2}\nderived:\n  <<: *b\n  z: 3\n")];
        yield return [new ReaderCopyKat("a scalar document", "42\n")];
        yield return [new ReaderCopyKat("flow mappings nested near the maximum depth", NestedFlowMappings(60))];
        yield return [new ReaderCopyKat("aliases that nest the walk past the maximum depth", DeepAliases(40))];
    }

    /// <summary>
    /// Verifies that the original reader reads every entry of a mapping after a copy of it, taken at the mapping's
    /// start, has read the first entry's key and value: the reproduction of bslater/bodu#1398, where the original
    /// instead went on from where the copy stopped, losing the first entry.
    /// </summary>
    [TestMethod]
    public void Read_WhenACopyReadsTheFirstEntry_ShouldLeaveTheOriginalReadingEveryEntry()
    {
        var reader = new Utf8YamlReader("a: 1\nb: 2\n"u8);
        Assert.IsTrue(reader.Read());
        Utf8YamlReader copy = reader;
        Assert.IsTrue(copy.Read());
        Assert.IsTrue(copy.Read());

        var rest = new List<string>();
        while (reader.Read())
            rest.Add(reader.TokenType is YamlTokenType.PropertyName ? "PropertyName " + reader.GetString() : reader.TokenType.ToString());

        CollectionAssert.AreEqual(
            new[] { "PropertyName a", "Integer", "PropertyName b", "Integer", "EndMapping" },
            rest);
    }

    /// <summary>
    /// Verifies that a copy taken at any token and read ahead by any number of tokens leaves the reader it was copied
    /// from reading the rest of the document as a fresh reader does: the same tokens, rows and depths.
    /// </summary>
    /// <param name="kat">The document.</param>
    [TestMethod]
    [DynamicData(
        nameof(ReaderCopyCases),
        DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName),
        DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Read_WhenACopyReadsAhead_ShouldLeaveTheOriginalReadingAsAFreshReaderDoes(ReaderCopyKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = Encoding.UTF8.GetBytes(kat.Document);
        List<TranscriptEntry> fresh = ReadEntireTranscript(data);
        for (int before = 0; before < fresh.Count; before++)
        {
            foreach (int ahead in CopyLookaheadCounts(fresh.Count - before))
            {
                var reader = new Utf8YamlReader(data);
                _ = ReadTranscript(ref reader, before);
                Utf8YamlReader copy = reader;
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
    /// <param name="kat">The document.</param>
    [TestMethod]
    [DynamicData(
        nameof(ReaderCopyCases),
        DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName),
        DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Read_WhenACopyAndTheOriginalReadInTurn_ShouldEachReadAsAFreshReaderDoes(ReaderCopyKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = Encoding.UTF8.GetBytes(kat.Document);
        List<TranscriptEntry> fresh = ReadEntireTranscript(data);
        for (int before = 0; before < fresh.Count; before++)
        {
            List<TranscriptEntry> expected = fresh.GetRange(before, fresh.Count - before);
            for (int stride = 1; stride <= 3; stride++)
            {
                var reader = new Utf8YamlReader(data);
                _ = ReadTranscript(ref reader, before);
                Utf8YamlReader copy = reader;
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
    /// Verifies that a copy that skips a mapping or sequence, read on the container's start, leaves the reader it was
    /// copied from reading the container and every token after it as a fresh reader does.
    /// </summary>
    /// <param name="kat">The document.</param>
    [TestMethod]
    [DynamicData(
        nameof(ReaderCopyCases),
        DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName),
        DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Skip_WhenACopySkipsAContainer_ShouldLeaveTheOriginalReadingAsAFreshReaderDoes(ReaderCopyKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = Encoding.UTF8.GetBytes(kat.Document);
        List<TranscriptEntry> fresh = ReadEntireTranscript(data);
        for (int before = 1; before < fresh.Count; before++)
        {
            if (fresh[before - 1].TokenType is not (YamlTokenType.StartMapping or YamlTokenType.StartSequence))
                continue;

            var reader = new Utf8YamlReader(data);
            _ = ReadTranscript(ref reader, before);
            Utf8YamlReader copy = reader;
            copy.Skip();
            _ = ReadTranscript(ref copy, 1);
            List<TranscriptEntry> rest = ReadTranscript(ref reader, int.MaxValue);

            CollectionAssert.AreEqual(
                fresh.GetRange(before, fresh.Count - before),
                rest,
                string.Create(CultureInfo.InvariantCulture, $"{kat.Name}: a copy that skipped the container after {before} tokens"));
        }
    }

    /// <summary>
    /// Returns the numbers of tokens a copy reads ahead: every number up to sixteen, then each about half as large again
    /// as the one before, and always every token that remains.
    /// </summary>
    /// <param name="remaining">The number of transcript entries after the copy is taken.</param>
    /// <returns>The lookahead counts, ascending.</returns>
    private static IEnumerable<int> CopyLookaheadCounts(int remaining)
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
    /// Determines whether a transcript has reached the end of the document.
    /// </summary>
    /// <param name="transcript">The transcript.</param>
    /// <returns><see langword="true" /> when the transcript's last entry is the end.</returns>
    private static bool HasEnded(List<TranscriptEntry> transcript) =>
        transcript.Count > 0 && transcript[^1].TokenType == YamlTokenType.None;

    /// <summary>
    /// Reads a document with a fresh reader, returning its whole transcript.
    /// </summary>
    /// <param name="data">The UTF-8 document.</param>
    /// <returns>The transcript, ending in the end of the document.</returns>
    private static List<TranscriptEntry> ReadEntireTranscript(byte[] data)
    {
        var reader = new Utf8YamlReader(data);
        return ReadTranscript(ref reader, int.MaxValue);
    }

    /// <summary>
    /// Reads up to a number of transcript entries from a reader: one per token, describing its type, depth and row, then
    /// one for the end of the document.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="limit">The most entries to read.</param>
    /// <returns>The entries read.</returns>
    private static List<TranscriptEntry> ReadTranscript(ref Utf8YamlReader reader, int limit)
    {
        var entries = new List<TranscriptEntry>();
        while (entries.Count < limit)
        {
            if (!reader.Read())
            {
                entries.Add(new TranscriptEntry(YamlTokenType.None, reader.CurrentDepth, -1));
                break;
            }

            entries.Add(new TranscriptEntry(reader.TokenType, reader.CurrentDepth, reader.CurrentRow));
        }

        return entries;
    }

    /// <summary>
    /// Builds flow mappings nested to a depth, each holding the next as the value of its first key and an integer after
    /// it.
    /// </summary>
    /// <param name="depth">The nesting depth.</param>
    /// <returns>The YAML document.</returns>
    private static string NestedFlowMappings(int depth)
    {
        string document = "{a: 1, b: 2}";
        for (int level = 1; level < depth; level++)
            document = "{a: " + document + ", b: [1]}";

        return document + "\n";
    }

    /// <summary>
    /// Builds a document whose aliases nest the walk about three times as deep as the containers written: an anchored
    /// run of mappings and sequences in turn, a second run that holds the first through aliases, and a value that holds
    /// the second through aliases in a sequence and a mapping.
    /// </summary>
    /// <param name="depth">The nesting depth of each run.</param>
    /// <returns>The YAML document.</returns>
    private static string DeepAliases(int depth)
    {
        string inner = "{k: 1, j: [2]}";
        for (int level = 1; level < depth; level++)
            inner = level % 2 == 0 ? "{k: " + inner + ", j: 2}" : "[" + inner + ", 2]";

        string outer = "[*a0, {m: *a0}]";
        for (int level = 1; level < depth; level++)
            outer = level % 2 == 0 ? "{k: " + outer + ", j: 2}" : "[" + outer + ", 2]";

        return "a0: &a0 " + inner + "\na1: &a1 " + outer + "\na2: [*a1, {m: *a1}, 3]\nlast: 4\n";
    }
}
