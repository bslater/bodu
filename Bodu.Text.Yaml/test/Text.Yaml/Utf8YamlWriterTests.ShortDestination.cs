// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.ShortDestination.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies how the writer writes to a destination that breaks the <see cref="IBufferWriter{T}" /> contract by
/// returning a span shorter than the writer asked for: every kind of line is committed a span at a time, so the
/// destination receives what one that honors the contract receives, and a destination that returns an empty span fails
/// the copy with an <see cref="ArgumentException" /> before anything is committed.
/// </summary>
public partial class Utf8YamlWriterTests
{
    /// <summary>The number of kinds of line <see cref="WriteLineOfKind" /> writes.</summary>
    private const int LineKindCount = 31;

    /// <summary>The number of seeds the destinations whose spans hold seeded numbers of bytes are written with.</summary>
    private const int SeededCapCount = 16;

    /// <summary>
    /// Verifies that documents holding every kind of line, at the root, in mappings and in sequences, under keys of every
    /// form, with either line break and at two indentations, are committed to a destination whose spans hold at most the
    /// given number of bytes exactly as they are committed to one whose spans hold all that is asked for.
    /// </summary>
    /// <param name="cap">The most bytes a span the destination returns holds.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(10)]
    [DataRow(16)]
    [DataRow(64)]
    public void Writer_WhenSpansHoldFewerBytesThanAskedFor_ShouldCommitWhatAnUncappedDestinationReceives(int cap) =>
        AssertCommitsWhatAnUncappedDestinationReceives(() => new CappedBufferWriter(cap, null), "cap " + cap);

    /// <summary>
    /// Verifies that the same documents are committed unchanged to destinations whose every span holds a seeded number
    /// of bytes: as many as the destination has, or from one to seventy.
    /// </summary>
    [TestMethod]
    public void Writer_WhenSpansHoldSeededNumbersOfBytes_ShouldCommitWhatAnUncappedDestinationReceives()
    {
        for (int seed = 0; seed < SeededCapCount; seed++)
        {
            var random = new Random(seed);
            AssertCommitsWhatAnUncappedDestinationReceives(() => new CappedBufferWriter(0, random), "seed " + seed);
        }
    }

    /// <summary>
    /// Verifies that a parsed document, whose keys and plain strings are written from its own bytes, is committed to
    /// destinations whose spans are too short exactly as it is committed to one whose spans hold all that is asked for.
    /// </summary>
    [TestMethod]
    public void Writer_WhenAParsedDocumentIsWrittenToShortSpans_ShouldCommitWhatAnUncappedDestinationReceives()
    {
        foreach (string? newLine in (string?[])[null, "\r\n"])
        {
            var source = new ArrayBufferWriter<byte>();
            var options = new YamlWriterOptions { NewLine = newLine };
            WriteLineDocument(source, options, -1);
            using var document = YamlDocument.Parse(source.WrittenSpan);
            var uncapped = new ArrayBufferWriter<byte>();
            document.RootElement.WriteTo(new Utf8YamlWriter(uncapped, options));

            for (int seed = 0; seed < SeededCapCount; seed++)
            {
                var capped = new CappedBufferWriter(seed + 1, seed % 2 == 0 ? null : new Random(seed));
                document.RootElement.WriteTo(new Utf8YamlWriter(capped, options));

                CollectionAssert.AreEqual(source.WrittenSpan.ToArray(), uncapped.WrittenSpan.ToArray(), $"The document, seed {seed}.");
                CollectionAssert.AreEqual(uncapped.WrittenSpan.ToArray(), capped.WrittenSpan.ToArray(), $"The capped destination, seed {seed}.");
            }
        }
    }

    /// <summary>
    /// Verifies that writing a line of any kind to a destination that returns an empty span, whatever it is asked for,
    /// throws the <see cref="ArgumentException" /> a copy to a destination too short throws, and commits nothing.
    /// </summary>
    /// <param name="kind">The kind of line, as <see cref="WriteLineOfKind" /> numbers them.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    [DataRow(12)]
    [DataRow(13)]
    [DataRow(14)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(18)]
    [DataRow(19)]
    [DataRow(20)]
    [DataRow(21)]
    [DataRow(22)]
    [DataRow(23)]
    [DataRow(24)]
    [DataRow(25)]
    [DataRow(26)]
    [DataRow(27)]
    [DataRow(28)]
    [DataRow(29)]
    [DataRow(30)]
    public void Writer_WhenDestinationReturnsAnEmptySpan_ShouldThrowTheCopysArgumentExceptionAndCommitNothing(int kind)
    {
        var expected = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            "x"u8.CopyTo(Span<byte>.Empty);
        });
        var destination = new CappedBufferWriter(0, null);

        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8YamlWriter(destination);
            WriteLineOfKind(ref writer, kind);
        });

        Assert.AreEqual(expected.Message, ex.Message);
        Assert.AreEqual(expected.ParamName, ex.ParamName);
        Assert.AreEqual(0, destination.WrittenCount);
    }

    /// <summary>
    /// Writes every document of lines to a destination whose spans hold all that is asked for and to capped
    /// destinations, with either line break and at two indentations, and asserts that each receives the same bytes.
    /// </summary>
    /// <param name="createCapped">Creates a capped destination for one document.</param>
    /// <param name="label">Names the destinations in a failure.</param>
    private static void AssertCommitsWhatAnUncappedDestinationReceives(Func<CappedBufferWriter> createCapped, string label)
    {
        foreach (string? newLine in (string?[])[null, "\r\n"])
        {
            foreach (int indent in (int[])[0, 16])
            {
                var options = new YamlWriterOptions { IndentSize = indent, NewLine = newLine };
                for (int document = -1; document < LineKindCount; document++)
                {
                    var uncapped = new ArrayBufferWriter<byte>();
                    WriteLineDocument(uncapped, options, document);
                    CappedBufferWriter capped = createCapped();
                    WriteLineDocument(capped, options, document);

                    string name = $"{label}, document {document}, indent {indent}, {(newLine is null ? "LF" : "CRLF")}";
                    CollectionAssert.AreEqual(uncapped.WrittenSpan.ToArray(), capped.WrittenSpan.ToArray(), name);
                }
            }
        }
    }

    /// <summary>
    /// Writes a document of lines: for a kind, that line alone at the root; otherwise a mapping holding every kind
    /// under keys of every form, a sequence holding every kind, and containers nested under keys of every form.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="options">The writer options.</param>
    /// <param name="document">The kind of line to write at the root, or a negative number for the mapping.</param>
    private static void WriteLineDocument(IBufferWriter<byte> destination, YamlWriterOptions options, int document)
    {
        var writer = new Utf8YamlWriter(destination, options);
        if (document >= 0)
        {
            WriteLineOfKind(ref writer, document);
            return;
        }

        writer.WriteStartMapping();
        for (int kind = 0; kind < LineKindCount; kind++)
        {
            WriteKeyOfForm(ref writer, kind, kind);
            WriteLineOfKind(ref writer, kind);
        }

        writer.WritePropertyName("every kind in a sequence");
        writer.WriteStartSequence();
        for (int kind = 0; kind < LineKindCount; kind++)
            WriteLineOfKind(ref writer, kind);

        writer.WriteEndSequence();
        for (int form = 0; form < 10; form++)
        {
            WriteKeyOfForm(ref writer, form, 100 + form);
            writer.WriteStartMapping();
            WriteKeyOfForm(ref writer, form + 1, 200 + form);
            writer.WriteStartSequence();
            writer.WriteStartSequence();
            writer.WriteInteger(long.MinValue);
            writer.WriteEndSequence();
            writer.WriteStartMapping();
            WriteKeyOfForm(ref writer, form + 2, 300 + form);
            writer.WriteStartMapping();
            writer.WriteEndMapping();
            writer.WriteEndMapping();
            writer.WriteEndSequence();
            writer.WriteEndMapping();
        }

        writer.WriteEndMapping();
    }

    /// <summary>
    /// Writes a mapping key of one of ten forms: plain, formatted once, beyond ASCII, needing quotes, or too long to be
    /// an implicit key, each written as its text and as a key formatted once.
    /// </summary>
    /// <param name="writer">The writer, with a mapping open and no key pending.</param>
    /// <param name="form">The form, of which the remainder after dividing by ten is taken.</param>
    /// <param name="index">A number that makes the key's text differ from the others'.</param>
    private static void WriteKeyOfForm(ref Utf8YamlWriter writer, int form, int index)
    {
        string text = (form % 5) switch
        {
            0 => "key" + index,
            1 => "Key_" + index,
            2 => "clé " + index,
            3 => "needs: quoting " + index,
            _ => new string('k', 1030) + index,
        };

        if (form % 10 < 5)
            writer.WritePropertyName(text);
        else
            writer.WritePropertyName(YamlEncodedKey.TryCreate(text)!);
    }

    /// <summary>
    /// Writes a value of one of the kinds of line the writer writes: integers, doubles, plain, double-quoted and long
    /// strings, Booleans, null, scalars formatted beforehand, empty containers, and containers whose lead lines are
    /// written before their entries.
    /// </summary>
    /// <param name="writer">The writer, at a position that takes a value.</param>
    /// <param name="kind">The kind, from zero to one less than <see cref="LineKindCount" />.</param>
    private static void WriteLineOfKind(ref Utf8YamlWriter writer, int kind)
    {
        switch (kind)
        {
            case 0: writer.WriteInteger(0); break;
            case 1: writer.WriteInteger(long.MinValue); break;
            case 2: writer.WriteInteger(long.MaxValue); break;
            case 3: writer.WriteInteger(-1234567); break;
            case 4: writer.WriteDouble(double.NaN); break;
            case 5: writer.WriteDouble(double.PositiveInfinity); break;
            case 6: writer.WriteDouble(double.NegativeInfinity); break;
            case 7: writer.WriteDouble(1.0); break;
            case 8: writer.WriteDouble(-0.0); break;
            case 9: writer.WriteDouble(0.1); break;
            case 10: writer.WriteDouble(-double.MaxValue); break;
            case 11: writer.WriteDouble(-double.Epsilon); break;
            case 12: writer.WriteString("Primary storage bucket"); break;
            case 13: writer.WriteString("café crème"); break;
            case 14: writer.WriteString("\U0001F600 smile"); break;
            case 15: writer.WriteString("a: b # c"); break;
            case 16: writer.WriteString("tab\there \"quote\" back\\slash \u0001 \u0085 end"); break;
            case 17: writer.WriteString(string.Empty); break;
            case 18: writer.WriteString(new string('q', 5000) + "\u0001"); break;
            case 19: writer.WriteString(new string('x', 4095) + "\U0001F600" + new string('y', 4097) + "\n"); break;
            case 20: writer.WriteString("#" + new string('z', 4094) + "\U0001F600"); break;
            case 21: writer.WriteBoolean(true); break;
            case 22: writer.WriteBoolean(false); break;
            case 23: writer.WriteNull(); break;
            case 24: writer.WriteFormattedString("\"formatted: text\""); break;
            case 25: writer.WriteFormattedString("2026-12-01T05:00:00Z"u8, 20); break;
            case 26:
                writer.WriteStartMapping();
                writer.WriteEndMapping();
                break;

            case 27:
                writer.WriteStartSequence();
                writer.WriteEndSequence();
                break;

            case 28:
                writer.WriteStartMapping();
                writer.WritePropertyName("inner");
                writer.WriteInteger(long.MinValue);
                writer.WritePropertyName(YamlEncodedKey.TryCreate("encoded inner")!);
                writer.WriteString("café");
                writer.WriteEndMapping();
                break;

            case 29:
                writer.WriteStartSequence();
                writer.WriteString("item");
                writer.WriteStartSequence();
                writer.WriteEndSequence();
                writer.WriteStartMapping();
                writer.WriteEndMapping();
                writer.WriteStartMapping();
                writer.WritePropertyName("k");
                writer.WriteDouble(1.0);
                writer.WriteEndMapping();
                writer.WriteEndSequence();
                break;

            default:
                writer.WriteStartSequence();
                writer.WriteStartSequence();
                writer.WriteStartMapping();
                writer.WritePropertyName(new string('n', 1030));
                writer.WriteStartMapping();
                writer.WritePropertyName("deep");
                writer.WriteStartSequence();
                writer.WriteNull();
                writer.WriteEndSequence();
                writer.WriteEndMapping();
                writer.WriteEndMapping();
                writer.WriteEndSequence();
                writer.WriteEndSequence();
                break;
        }
    }

    /// <summary>
    /// A destination that breaks the <see cref="IBufferWriter{T}" /> contract by returning spans that hold at most a
    /// given number of bytes, or a seeded number, whatever is asked for.
    /// </summary>
    private sealed class CappedBufferWriter
        : IBufferWriter<byte>
    {
        /// <summary>The buffer the bytes are committed to.</summary>
        private readonly ArrayBufferWriter<byte> _inner = new(16);

        /// <summary>The most bytes a span holds, when no seeded source is given.</summary>
        private readonly int _cap;

        /// <summary>The source of each span's length, or <see langword="null" /> for the fixed cap.</summary>
        private readonly Random? _random;

        /// <summary>
        /// Initializes a new instance of the <see cref="CappedBufferWriter" /> class.
        /// </summary>
        /// <param name="cap">The most bytes a span holds, when <paramref name="random" /> is <see langword="null" />.</param>
        /// <param name="random">The source of each span's length, or <see langword="null" /> for the fixed cap.</param>
        public CappedBufferWriter(int cap, Random? random)
        {
            _cap = cap;
            _random = random;
        }

        /// <summary>
        /// Gets the number of bytes committed.
        /// </summary>
        /// <value>The sum of the counts passed to <see cref="Advance" />.</value>
        public int WrittenCount => _inner.WrittenCount;

        /// <summary>
        /// Gets the bytes committed.
        /// </summary>
        /// <value>The bytes.</value>
        public ReadOnlySpan<byte> WrittenSpan => _inner.WrittenSpan;

        /// <inheritdoc />
        public void Advance(int count) =>
            _inner.Advance(count);

        /// <inheritdoc />
        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            Memory<byte> memory = _inner.GetMemory(sizeHint);
            return memory[..Math.Min(memory.Length, NextCap(memory.Length))];
        }

        /// <inheritdoc />
        public Span<byte> GetSpan(int sizeHint = 0)
        {
            Span<byte> span = _inner.GetSpan(sizeHint);
            return span[..Math.Min(span.Length, NextCap(span.Length))];
        }

        /// <summary>
        /// Gives the most bytes the next span holds.
        /// </summary>
        /// <param name="available">The bytes the buffer has free.</param>
        /// <returns>The fixed cap, or a seeded one: all that is free, or from one to seventy.</returns>
        private int NextCap(int available) =>
            _random is null ? _cap : _random.Next(8) == 0 ? available : _random.Next(1, 71);
    }
}
