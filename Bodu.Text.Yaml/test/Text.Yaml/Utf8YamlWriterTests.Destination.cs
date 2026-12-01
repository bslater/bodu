// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.Destination.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the calls the writer makes on its destination - the size it asks each span for and the count it commits -
/// over seeded random documents holding every kind of line: to a destination that honors its contract, pinned to what
/// the writer has always done, and to one that breaks it by returning a span shorter than asked for, which has each
/// line committed a span at a time.
/// </summary>
public partial class Utf8YamlWriterTests
{
    /// <summary>The number of seeded documents each pinned transcript covers.</summary>
    private const int DestinationDocumentCount = 400;

    /// <summary>The digest of the transcripts of the seeded documents written to a destination whose spans are exactly as long as asked for.</summary>
    private const string ExactSpanTranscriptDigest = "97F45F83DC7937982DE576BC1714E1FC";

    /// <summary>The digest of the transcripts of the seeded documents written to a destination whose spans are longer than asked for.</summary>
    private const string LongerSpanTranscriptDigest = "97F45F83DC7937982DE576BC1714E1FC";

    /// <summary>The digest of the transcripts of the seeded documents written to a destination whose spans are shorter than asked for.</summary>
    private const string ShorterSpanTranscriptDigest = "53C12B14071106F1E66FA224F9BD2EC1";

    /// <summary>The digest of the transcripts of the seeded documents written to a destination whose spans are one byte shorter than asked for.</summary>
    private const string OneByteShortSpanTranscriptDigest = "AE0813FE7D3EC843F521EA329CE09FFA";

    /// <summary>The keys the seeded documents write: plain, quoted, beyond ASCII, of every length a key is copied in, and too long for an implicit key.</summary>
    private static readonly string[] DestinationKeys =
    [
        "a", "ab", "abc", "abcd", "abcde", "abcdef", "abcdefg", "abcdefgh", "abcdefghi", "abcdefghijklmno",
        "abcdefghijklmnop", "abcdefghijklmnopq", "abcdefghijklmnopqrstuvwxyz", "x:y", "x: y", "#c", "a #b", "yes", "null",
        "019", "1:30", "<<", "---", "-x", "\"q\"", "tab\tkey", "line\nbreak", "café", "\U0001F600", "été",
        string.Empty, " lead", "trail ", new string('k', 1023), new string('k', 1024), new string('k', 1025),
        "\"" + new string('q', 1022), new string('é', 1030),
    ];

    /// <summary>The strings the seeded documents write: plain, quoted, beyond ASCII, and long enough to be escaped in pieces.</summary>
    private static readonly string[] DestinationStrings =
    [
        "plain", "Primary storage bucket", "rec-000123", "a:b", "a: b", "a #b", "a#b", "true", "~", "1.5", "0x1F", "12:30",
        "<<", "...", "--- doc", "café crème", "\U0001F600 smile", "quote\"in", "back\\slash", "\u0001", "a\u0085b",
        string.Empty, " ", "  padded  ", new string('v', 4095) + "\"", new string('w', 4096) + "\u0001", "\U0001F600" + new string('s', 5000),
        new string('p', 300),
    ];

    /// <summary>
    /// Verifies that writing seeded random documents to a destination whose spans are exactly as long as the writer
    /// asks for makes the calls, writes the bytes and throws the exceptions it always has.
    /// </summary>
    [TestMethod]
    public void Writer_WhenSpansAreExactlyAsLongAsAskedFor_ShouldMakeThePinnedDestinationCalls() =>
        Assert.AreEqual(ExactSpanTranscriptDigest, DigestSeededDocuments(SpanLength.Exact));

    /// <summary>
    /// Verifies that writing seeded random documents to a destination whose spans are longer than the writer asks for
    /// makes the calls, writes the bytes and throws the exceptions it always has.
    /// </summary>
    [TestMethod]
    public void Writer_WhenSpansAreLongerThanAskedFor_ShouldMakeThePinnedDestinationCalls() =>
        Assert.AreEqual(LongerSpanTranscriptDigest, DigestSeededDocuments(SpanLength.Longer));

    /// <summary>
    /// Verifies that writing seeded random documents to a destination whose spans are shorter than the writer asks for,
    /// by a seeded number of bytes, commits each line a span at a time, asking for a span of the rest, until a span is
    /// empty and the copy fails, with the calls, bytes and exceptions pinned.
    /// </summary>
    [TestMethod]
    public void Writer_WhenSpansAreShorterThanAskedFor_ShouldCommitEachLineASpanAtATime() =>
        Assert.AreEqual(ShorterSpanTranscriptDigest, DigestSeededDocuments(SpanLength.Shorter));

    /// <summary>
    /// Verifies that writing seeded random documents to a destination whose spans are one byte shorter than the writer
    /// asks for commits each line through the span it returns, and a line of the longest form the writer allows for a
    /// span at a time, until the span asked for its last byte is empty and the copy fails, with the calls, bytes and
    /// exceptions pinned.
    /// </summary>
    [TestMethod]
    public void Writer_WhenSpansAreOneByteShorterThanAskedFor_ShouldCommitEachLineASpanAtATime() =>
        Assert.AreEqual(OneByteShortSpanTranscriptDigest, DigestSeededDocuments(SpanLength.OneByteShort));

    /// <summary>
    /// Writes the seeded documents and digests their transcripts.
    /// </summary>
    /// <param name="spans">How long the destination's spans are.</param>
    /// <returns>The first 32 hexadecimal digits of the SHA-256 digest of the transcripts.</returns>
    private static string DigestSeededDocuments(SpanLength spans)
    {
        var transcripts = new StringBuilder();
        for (int seed = 0; seed < DestinationDocumentCount; seed++)
            transcripts.Append(WriteSeededDocument(seed, spans)).Append('\u0000');

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(transcripts.ToString())))[..32];
    }

    /// <summary>
    /// Writes a seeded random document, operation by operation, and records what each operation did and every call the
    /// writer made on its destination.
    /// </summary>
    /// <param name="seed">The seed of the document.</param>
    /// <param name="spans">How long the destination's spans are.</param>
    /// <returns>The transcript: each operation's outcome, the destination's calls, and the bytes committed.</returns>
    /// <remarks>
    /// The operations mostly follow the shape of a document, so that most of them write lines: keys where a key is
    /// expected and values where a value is, containers opened and closed in order, at every indentation and with either
    /// line break. Some break it, so that the writer's own checks run too.
    /// </remarks>
    private static string WriteSeededDocument(int seed, SpanLength spans)
    {
        var random = new Random(seed);
        var destination = new SpanLengthBufferWriter(spans, random);
        var options = new YamlWriterOptions
        {
            IndentSize = random.Next(4) == 0 ? 0 : random.Next(1, 10),
            NewLine = random.Next(3) == 0 ? "\r\n" : null,
            MaxDepth = random.Next(5) == 0 ? random.Next(1, 8) : 0,
        };

        var transcript = new StringBuilder();
        var writer = new Utf8YamlWriter(destination, options);
        var open = new Stack<bool>();
        bool keyPending = false;
        int operations = 5 + random.Next(120);
        for (int i = 0; i < operations; i++)
        {
            int operation = ChooseOperation(random, open, keyPending);
            try
            {
                WriteOperation(writer, random, operation);
                transcript.Append(operation.ToString(CultureInfo.InvariantCulture)).Append(" ok\n");

                // A key is pending after a key, and taken by whatever follows it.
                keyPending = operation == 4;
                if (operation is 0 or 2)
                    open.Push(operation == 0);
                else if (operation is 1 or 3 && open.Count > 0)
                    _ = open.Pop();
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
            {
                transcript.Append(operation.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(exception.GetType().Name)
                    .Append(": ").Append(exception.Message);
                if (exception is ArgumentException argument)
                    transcript.Append(" param=").Append(argument.ParamName);

                transcript.Append('\n');
            }
        }

        return transcript.Append(destination.Calls).Append('\n').Append(Convert.ToHexString(destination.WrittenSpan)).ToString();
    }

    /// <summary>
    /// Chooses the next operation of a seeded document, mostly one the document's shape expects.
    /// </summary>
    /// <param name="random">The document's random source.</param>
    /// <param name="open">The containers opened and not closed, innermost first; <see langword="true" /> for a mapping.</param>
    /// <param name="keyPending">Whether a key was the last operation written.</param>
    /// <returns>
    /// The operation: 0 to open a mapping, 1 to close one, 2 to open a sequence, 3 to close one, 4 to write a key, and 5
    /// to 10 to write a string, an integer, a double, a Boolean, a null or a formatted key's text.
    /// </returns>
    private static int ChooseOperation(Random random, Stack<bool> open, bool keyPending)
    {
        if (random.Next(12) == 0)
            return random.Next(11);

        bool inMapping = open.Count > 0 && open.Peek();
        if (inMapping && !keyPending)
            return random.Next(4) == 0 ? 1 : 4;

        if (open.Count > 0 && !inMapping && random.Next(5) == 0)
            return 3;

        return random.Next(10) switch
        {
            0 => 0,
            1 => 2,
            _ => 5 + random.Next(6),
        };
    }

    /// <summary>
    /// Performs one operation of a seeded document.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="random">The document's random source.</param>
    /// <param name="operation">The operation, as <see cref="ChooseOperation" /> numbers them.</param>
    private static void WriteOperation(Utf8YamlWriter writer, Random random, int operation)
    {
        switch (operation)
        {
            case 0: writer.WriteStartMapping(); break;
            case 1: writer.WriteEndMapping(); break;
            case 2: writer.WriteStartSequence(); break;
            case 3: writer.WriteEndSequence(); break;
            case 4: writer.WritePropertyName(DestinationKeys[random.Next(DestinationKeys.Length)]); break;
            case 5: writer.WriteString(DestinationStrings[random.Next(DestinationStrings.Length)]); break;
            case 6: writer.WriteInteger(random.Next(4) switch { 0 => long.MinValue, 1 => long.MaxValue, 2 => -random.Next(), _ => random.Next(100) }); break;
            case 7: writer.WriteDouble(random.Next(5) switch { 0 => double.NaN, 1 => double.NegativeInfinity, 2 => random.Next(1000), 3 => -0.0, _ => random.NextDouble() * 1e6 }); break;
            case 8: writer.WriteBoolean(random.Next(2) == 0); break;
            case 9: writer.WriteNull(); break;
            default: writer.WriteString(DestinationKeys[random.Next(DestinationKeys.Length)]); break;
        }
    }

    /// <summary>
    /// How long the spans a <see cref="SpanLengthBufferWriter" /> returns are.
    /// </summary>
    private enum SpanLength
    {
        /// <summary>
        /// Exactly as long as asked for.
        /// </summary>
        Exact,

        /// <summary>
        /// As long as the destination's free space, which is at least as long as asked for.
        /// </summary>
        Longer,

        /// <summary>
        /// Shorter than asked for by a seeded number of bytes, when anything was asked for.
        /// </summary>
        Shorter,

        /// <summary>
        /// One byte shorter than asked for, when anything was asked for.
        /// </summary>
        OneByteShort,
    }

    /// <summary>
    /// A destination that returns spans of a chosen length and records every call made on it.
    /// </summary>
    private sealed class SpanLengthBufferWriter
        : IBufferWriter<byte>
    {
        /// <summary>The buffer the bytes are written to.</summary>
        private readonly ArrayBufferWriter<byte> _inner = new(16);

        /// <summary>How long the spans returned are.</summary>
        private readonly SpanLength _spans;

        /// <summary>The source of the number of bytes a shorter span lacks.</summary>
        private readonly Random _random;

        /// <summary>
        /// Initializes a new instance of the <see cref="SpanLengthBufferWriter" /> class.
        /// </summary>
        /// <param name="spans">How long the spans returned are.</param>
        /// <param name="random">The source of the number of bytes a shorter span lacks.</param>
        public SpanLengthBufferWriter(SpanLength spans, Random random)
        {
            _spans = spans;
            _random = random;
        }

        /// <summary>
        /// Gets the calls made, in order: <c>G</c> and the size asked for each span, <c>A</c> and each count committed.
        /// </summary>
        /// <value>The calls.</value>
        public StringBuilder Calls { get; } = new();

        /// <summary>
        /// Gets the bytes committed.
        /// </summary>
        /// <value>The bytes.</value>
        public ReadOnlySpan<byte> WrittenSpan => _inner.WrittenSpan;

        /// <inheritdoc />
        public void Advance(int count)
        {
            Calls.Append('A').Append(count).Append(' ');
            _inner.Advance(count);
        }

        /// <inheritdoc />
        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            Calls.Append('M').Append(sizeHint).Append(' ');
            return _inner.GetMemory(sizeHint);
        }

        /// <inheritdoc />
        public Span<byte> GetSpan(int sizeHint = 0)
        {
            Calls.Append('G').Append(sizeHint).Append(' ');
            Span<byte> span = _inner.GetSpan(sizeHint);
            return _spans switch
            {
                SpanLength.Exact => span[..sizeHint],
                SpanLength.Longer => span,
                SpanLength.OneByteShort => span[..Math.Max(0, sizeHint - 1)],
                _ => span[..Math.Max(0, sizeHint - 1 - _random.Next(Math.Max(1, sizeHint)))],
            };
        }
    }
}
