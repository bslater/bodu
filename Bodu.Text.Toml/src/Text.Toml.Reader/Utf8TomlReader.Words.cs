// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReader.Words.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Holds the scans that test the bytes of a bare key or of a basic string eight at a time, as the lanes of one 64-bit
/// word.
/// </summary>
public ref partial struct Utf8TomlReader
{
    /// <summary>The 64-bit word whose every byte is one, which spreads a byte value across every lane of a word.</summary>
    private const ulong ByteLanes = 0x0101_0101_0101_0101UL;

    /// <summary>The 64-bit word of the top bit of every byte: the bit of each lane in which a lane test leaves its result.</summary>
    private const ulong LaneTops = 0x8080_8080_8080_8080UL;

    /// <summary>The number of bytes of a bare key or a basic string the scanner tests as words before it hands the rest of a longer run to a vectorized search.</summary>
    private const int WordRunLength = 16;

    /// <summary>The number of bytes of a basic string the scanner tests as vectors of sixteen before it hands the rest of a longer run to the vectorized search.</summary>
    private const int VectorRunLength = 32;

    /// <summary>
    /// Returns the number of the eight bytes of a word, in source order, that a bare key may hold before the first it
    /// may not.
    /// </summary>
    /// <param name="word">
    /// The eight bytes, read as a little-endian word, so that the first byte is the lowest lane.
    /// </param>
    /// <returns>
    /// The number of leading bytes that are ASCII letters, digits, underscores or hyphens, from zero to eight.
    /// </returns>
    /// <remarks>
    /// Each lane is tested on its low seven bits, a letter after folding it to lower case, and a byte of 128 or more,
    /// which no bare key holds, is excluded by its own top bit; no addition carries out of its lane, since a seven-bit
    /// value plus a constant below 128 stays below 256.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CountBareKeyBytes(ulong word)
    {
        ulong low = word & ~LaneTops;
        ulong held = LanesBetween(low, (byte)'0', (byte)'9')
            | LanesBetween(low | (0x20 * ByteLanes), (byte)'a', (byte)'z')
            | LanesEqual(low, (byte)'_')
            | LanesEqual(low, (byte)'-');

        return LeadingLanes(held & ~word & LaneTops);
    }

    /// <summary>
    /// Returns the number of the eight bytes of a word, in source order, that a basic string's run of plain bytes may
    /// hold before the first it may not.
    /// </summary>
    /// <param name="word">
    /// The eight bytes, read as a little-endian word, so that the first byte is the lowest lane.
    /// </param>
    /// <returns>
    /// The number of leading bytes that are tab or printable ASCII characters other than the quotation mark and the
    /// backslash, from zero to eight.
    /// </returns>
    /// <remarks>
    /// The lanes are tested as <see cref="CountBareKeyBytes" /> tests them: a printable character is a seven-bit value
    /// from the space up that is not the delete control character.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CountPlainBasicStringBytes(ulong word)
    {
        ulong low = word & ~LaneTops;
        ulong printable = (low + ((0x80 - ' ') * ByteLanes))
            & ~(LanesEqual(low, 0x7F) | LanesEqual(low, (byte)'"') | LanesEqual(low, (byte)'\\'));
        ulong held = printable | LanesEqual(low, (byte)'\t');

        return LeadingLanes(held & ~word & LaneTops);
    }

    /// <summary>
    /// Returns the number of the sixteen bytes of a vector, in source order, that a bare key may hold before the first
    /// it may not.
    /// </summary>
    /// <param name="bytes">The sixteen bytes, the first in the lowest lane.</param>
    /// <returns>
    /// The number of leading bytes that are ASCII letters, digits, underscores or hyphens, from zero to sixteen.
    /// </returns>
    /// <remarks>
    /// A lane holds a letter when its byte, folded to lower case, less <c>a</c> is at most 25, and a digit when its
    /// byte less <c>0</c> is at most 9, both compared unsigned, so that a byte below the range wraps to a large value;
    /// no byte of 128 or more meets either test or equals an underscore or a hyphen.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CountBareKeyLanes(Vector128<byte> bytes)
    {
        Vector128<byte> letters = Vector128.LessThanOrEqual((bytes | Vector128.Create((byte)0x20)) - Vector128.Create((byte)'a'), Vector128.Create((byte)('z' - 'a')));
        Vector128<byte> digits = Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'0'), Vector128.Create((byte)9));
        Vector128<byte> marks = Vector128.Equals(bytes, Vector128.Create((byte)'_')) | Vector128.Equals(bytes, Vector128.Create((byte)'-'));
        uint held = (letters | digits | marks).ExtractMostSignificantBits();

        // The complement holds a set bit above the sixteen lanes, so the count stops at sixteen.
        return BitOperations.TrailingZeroCount(~held);
    }

    /// <summary>
    /// Returns the number of the sixteen bytes of a vector, in source order, that a basic string's run of plain bytes
    /// may hold before the first it may not.
    /// </summary>
    /// <param name="bytes">The sixteen bytes, the first in the lowest lane.</param>
    /// <returns>
    /// The number of leading bytes that are tab or printable ASCII characters other than the quotation mark and the
    /// backslash, from zero to sixteen.
    /// </returns>
    /// <remarks>
    /// A lane holds a printable character when its byte less the space is at most the distance from the space to the
    /// tilde, compared unsigned, so that a control character wraps to a large value; the delete control character and
    /// every byte of 128 or more lie past the tilde.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CountPlainBasicStringLanes(Vector128<byte> bytes)
    {
        Vector128<byte> printable = Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)' '), Vector128.Create((byte)('~' - ' ')));
        Vector128<byte> tabs = Vector128.Equals(bytes, Vector128.Create((byte)'\t'));
        Vector128<byte> delimiters = Vector128.Equals(bytes, Vector128.Create((byte)'"')) | Vector128.Equals(bytes, Vector128.Create((byte)'\\'));
        uint held = Vector128.AndNot(printable | tabs, delimiters).ExtractMostSignificantBits();

        // The complement holds a set bit above the sixteen lanes, so the count stops at sixteen.
        return BitOperations.TrailingZeroCount(~held);
    }

    /// <summary>
    /// Returns the end of the bare key that begins at <paramref name="pos" />, testing its first sixteen bytes at once
    /// where the source holds them and the hardware tests a vector at once.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">The offset at which the key begins.</param>
    /// <returns>
    /// The offset of the first byte after the key, or the source's length when the key reaches its end.
    /// </returns>
    /// <remarks>
    /// The commonest key is shorter than sixteen bytes and stands well before the end of the source, so it is read by
    /// one vector test in the caller; a longer key, and a key in the last sixteen bytes of the source, is read by
    /// <see cref="SkipBareKey" />.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SkipShortBareKey(ReadOnlySpan<byte> source, int pos)
    {
        if (Vector128.IsHardwareAccelerated && source.Length - pos >= Vector128<byte>.Count)
        {
            int count = CountBareKeyLanes(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)(uint)pos));
            if (count < Vector128<byte>.Count)
                return pos + count;
        }

        return SkipBareKey(source, pos);
    }

    /// <summary>
    /// Returns the end of the bare key that begins at <paramref name="pos" />, testing its bytes eight at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">The offset at which the key begins.</param>
    /// <returns>
    /// The offset of the first byte after the key, or the source's length when the key reaches its end.
    /// </returns>
    /// <remarks>
    /// A key still going after <see cref="WordRunLength" /> bytes is finished by the vectorized search, and the last
    /// bytes of the source, fewer than a word, are tested one at a time against the masks of the same bytes.
    /// </remarks>
    private static int SkipBareKey(ReadOnlySpan<byte> source, int pos)
    {
        int limit = pos + WordRunLength;
        while (source.Length - pos >= sizeof(ulong))
        {
            int count = CountBareKeyBytes(BinaryPrimitives.ReadUInt64LittleEndian(source[pos..]));
            pos += count;
            if (count < sizeof(ulong))
                return pos;

            if (pos >= limit)
                return SkipPlainBytes(source, pos, s_bareKeyBytes);
        }

        while ((uint)pos < (uint)source.Length && IsInByteMasks(source[pos], BareKeyBytesLow, BareKeyBytesHigh))
            pos++;

        return pos;
    }

    /// <summary>
    /// Returns the end of the run of plain bytes of a basic string that begins at <paramref name="pos" />, testing its
    /// bytes sixteen at a time where the hardware tests a vector at once, and otherwise eight at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">The offset at which the run begins.</param>
    /// <returns>
    /// The offset of the first byte after the run, or the source's length when the run reaches its end.
    /// </returns>
    /// <remarks>
    /// A run still going after <see cref="VectorRunLength" /> bytes tested as vectors, or <see cref="WordRunLength" />
    /// bytes tested as words, is finished by the vectorized search; the last bytes of the source, fewer than a vector,
    /// are tested as words, and the last of those, fewer than a word, one at a time against the masks of the same
    /// bytes.
    /// </remarks>
    internal static int SkipPlainBasicString(ReadOnlySpan<byte> source, int pos)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            int vectorLimit = pos + VectorRunLength;
            while (source.Length - pos >= Vector128<byte>.Count)
            {
                int count = CountPlainBasicStringLanes(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)(uint)pos));
                pos += count;
                if (count < Vector128<byte>.Count)
                    return pos;

                if (pos >= vectorLimit)
                    return SkipPlainBytes(source, pos, s_plainBasicStringBytes);
            }
        }

        int limit = pos + WordRunLength;
        while (source.Length - pos >= sizeof(ulong))
        {
            int count = CountPlainBasicStringBytes(BinaryPrimitives.ReadUInt64LittleEndian(source[pos..]));
            pos += count;
            if (count < sizeof(ulong))
                return pos;

            if (pos >= limit)
                return SkipPlainBytes(source, pos, s_plainBasicStringBytes);
        }

        while ((uint)pos < (uint)source.Length && IsInByteMasks(source[pos], PlainBasicStringBytesLow, PlainBasicStringBytesHigh))
            pos++;

        return pos;
    }

    /// <summary>
    /// Returns, in the top bit of each lane, whether the lane's seven-bit value lies from <paramref name="first" /> to
    /// <paramref name="last" />.
    /// </summary>
    /// <param name="low">The word, every lane's top bit clear.</param>
    /// <param name="first">The smallest value of the range.</param>
    /// <param name="last">The largest value of the range, below 128.</param>
    /// <returns>The word whose lanes' top bits hold the results; its other bits are meaningless.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong LanesBetween(ulong low, byte first, byte last) =>
        (low + ((ulong)(0x80 - first) * ByteLanes)) & ~(low + ((ulong)(0x7F - last) * ByteLanes));

    /// <summary>
    /// Returns, in the top bit of each lane, whether the lane's seven-bit value is <paramref name="value" />.
    /// </summary>
    /// <param name="low">The word, every lane's top bit clear.</param>
    /// <param name="value">The value, below 128.</param>
    /// <returns>The word whose lanes' top bits hold the results; its other bits are meaningless.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong LanesEqual(ulong low, byte value) =>
        ~((low ^ (value * ByteLanes)) + (0x7F * ByteLanes));

    /// <summary>
    /// Returns the number of lanes, from the lowest, whose top bit is set before the first whose top bit is clear.
    /// </summary>
    /// <param name="held">The word, only the lanes' top bits set.</param>
    /// <returns>The number of leading lanes, from zero to eight.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int LeadingLanes(ulong held) =>
        BitOperations.TrailingZeroCount(~held & LaneTops) >> 3;
}
