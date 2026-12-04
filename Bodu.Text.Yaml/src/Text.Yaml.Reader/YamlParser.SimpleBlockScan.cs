// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockScan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Reads one line of a document in the simple block form from its bytes alone: whether it is blank, a mapping entry, a
/// sequence item, the end of the document, or not in the form, and where its key and value lie.
/// </summary>
/// <remarks>
/// <para>
/// A line that ends within the <see cref="SimpleBlockWindow" /> bytes from its start is read from four bit masks of
/// those bytes, of the spaces, line feeds, colons and number signs among them, so that the position of each byte the
/// form gives a meaning to comes from bit operations rather than a search; any other line, a longer one or one near the
/// end of the source, is read byte by byte. The two readings decide every line alike.
/// </para>
/// <para>
/// A line ends at its line feed, and its content at its line break: the carriage return before the line feed when one
/// stands there, which the prescan allows nowhere else. Both readings take the carriage return as the general parse
/// takes it, as the start of the line break that ends a plain scalar, a key, a value indicator's or dash's line and a
/// document marker, and so as the space the byte reading passes over and trims before the line feed, and as the line
/// break that makes a colon before it a value indicator, after a key and in a plain value alike. The window reading
/// looks for the carriage return only in a document the prescan found one in, so that a document of line feeds reads as
/// it did before carriage returns were read.
/// </para>
/// <para>
/// Both readings leave what does not begin a plain scalar to the same helpers, which read it byte by byte: a comment
/// line, a quoted key, a quoted value, a comment after a value indicator or a dash, and a document marker line.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>The number of bytes from a line's start that its bit masks describe.</summary>
    private const int SimpleBlockWindow = 64;

    /// <summary>A blank line: spaces alone, nothing, or a comment.</summary>
    private const int SimpleLineBlank = 0;

    /// <summary>A mapping entry: a key, its value indicator, and its value, or nothing when the value follows on later lines.</summary>
    private const int SimpleLineEntry = 1;

    /// <summary>A sequence item: a dash, and its content, or nothing when the item follows on later lines.</summary>
    private const int SimpleLineItem = 2;

    /// <summary>A line that is not in the simple block form.</summary>
    private const int SimpleLineOther = 3;

    /// <summary>The end of the document: the end of the input, or a line that begins with a document marker that ends the document.</summary>
    private const int SimpleLineEnd = 4;

    /// <summary>A flag of a line whose item's content is a mapping entry, which begins a mapping as the item.</summary>
    private const int SimpleLineMappingItem = 1;

    /// <summary>A flag of a line whose entry's key is a quoted scalar, which the general parse's own decoding reads.</summary>
    private const int SimpleLineQuotedKey = 2;

    /// <summary>A flag of a line whose value, an entry's or an item's, is not a plain scalar: a quoted scalar, which the general parse's own decoding reads, or an empty flow collection.</summary>
    private const int SimpleLineSpecialValue = 4;

    /// <summary>
    /// Reads a line byte by byte.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="lineStart">The byte offset at which the line begins.</param>
    /// <param name="line">The line, filled in.</param>
    private static void ReadSimpleLine(ReadOnlySpan<byte> source, int lineStart, ref SimpleBlockLine line)
    {
        int length = source.Length;
        int start = lineStart;
        while (start < length && source[start] == (byte)' ')
            start++;

        // A carriage return stands only before a line feed, so the line it follows the spaces of is blank.
        if (start < length && source[start] == (byte)'\r')
            start++;

        line.LineStart = lineStart;
        line.Start = start;
        line.Flags = 0;
        if (start == length || source[start] == (byte)'\n')
        {
            line.Kind = SimpleLineBlank;
            line.End = start;
            return;
        }

        byte first = source[start];
        if (first == (byte)'-' && (start + 1 == length || source[start + 1] is (byte)' ' or (byte)'\n' or (byte)'\r'))
        {
            // An item: the dash, then the separating spaces, then the item's content, if the line holds any.
            line.Kind = SimpleLineItem;
            int content = SkipSimpleSpaces(source, start + 1);
            line.ValueStart = content;
            if (content == length || source[content] == (byte)'\n')
            {
                line.End = content;
                return;
            }

            if (!IsSimpleValueStart(source, content))
            {
                line.End = SimpleLineEndAt(source, content);
                ReadSimpleSpecialItem(source, ref line);
                return;
            }

            // The item is a mapping when a colon before a space, a line break or the end of the input follows its key
            // on the line, as the general parse's probe for a mapping finds it, before any comment; it is otherwise a
            // scalar, which a comment ends.
            int stop = FindSimpleItemStop(source, content, out bool mapping);
            if (!mapping)
            {
                line.End = stop < length && source[stop] == (byte)'#' ? SimpleLineEndAt(source, stop) : stop;
                line.ValueEnd = TrimmedSimpleEnd(source, content, stop);
                return;
            }

            if (!IsWordByte(source[content]))
            {
                line.Kind = SimpleLineOther;
                return;
            }

            line.Flags = SimpleLineMappingItem;
            ReadSimpleEntry(source, content, ref line);
            return;
        }

        if (!IsWordByte(first))
        {
            ReadSimpleOtherLine(source, start, ref line);
            return;
        }

        line.Kind = SimpleLineEntry;
        ReadSimpleEntry(source, start, ref line);
    }

    /// <summary>
    /// Reads a line whose first byte that is not a space is neither a word byte nor the dash of an item: a comment
    /// line, which is blank to the structure, as the general parse's skip of blank and comment lines reads it; an entry
    /// whose key is quoted; a document marker line that ends the document; or a line not in the form.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset of the line's first byte that is not a space.</param>
    /// <param name="line">The line, whose start is set, filled in.</param>
    private static void ReadSimpleOtherLine(ReadOnlySpan<byte> source, int start, ref SimpleBlockLine line)
    {
        byte first = source[start];
        if (first == (byte)'#')
        {
            line.Kind = SimpleLineBlank;
            line.End = SimpleLineEndAt(source, start);
            return;
        }

        if (first is (byte)'"' or (byte)'\'')
        {
            line.Kind = SimpleLineEntry;
            ReadSimpleQuotedKeyEntry(source, start, ref line);
            return;
        }

        line.Kind = start == line.LineStart && IsSimpleDocumentEnd(source, start) ? SimpleLineEnd : SimpleLineOther;
    }

    /// <summary>
    /// Reads a mapping entry whose key is plain byte by byte: its key, which ends at the first colon, number sign or
    /// line feed and must end at a colon before a space, a line feed or the end of the input, as the general parse's
    /// key scan ends it; then its value.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="keyStart">The byte offset of the key's first byte, a word byte.</param>
    /// <param name="line">The line, whose key and value are filled in, or whose kind becomes other.</param>
    private static void ReadSimpleEntry(ReadOnlySpan<byte> source, int keyStart, ref SimpleBlockLine line)
    {
        int length = source.Length;
        int colon = keyStart + 1;
        while (colon < length && source[colon] is not ((byte)':' or (byte)'#' or (byte)'\n'))
            colon++;

        if (colon - keyStart > YamlLimits.MaxImplicitKeyLength || !IsSimpleValueIndicator(source, colon))
        {
            line.Kind = SimpleLineOther;
            return;
        }

        line.KeyStart = keyStart;
        line.KeyEnd = TrimmedSimpleEnd(source, keyStart, colon);
        ReadSimpleEntryValue(source, colon + 1, ref line);
    }

    /// <summary>
    /// Reads a mapping entry whose key is quoted byte by byte: its key, a quoted scalar that closes on its line, then
    /// spaces and the value indicator, followed by a space, a line feed or the end of the input, as the general parse's
    /// probe for a mapping and its key reading require; then its value.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="quote">The byte offset of the key's opening quote.</param>
    /// <param name="line">The line, whose key and value are filled in, or whose kind becomes other.</param>
    /// <remarks>
    /// An implicit key may hold no more than <see cref="YamlLimits.MaxImplicitKeyLength" /> characters counted from its
    /// opening quote to its value indicator, as <see cref="ThrowIfImplicitKeyTooLong" /> counts them; a longer key is
    /// left to the general parse, which rejects it.
    /// </remarks>
    private static void ReadSimpleQuotedKeyEntry(ReadOnlySpan<byte> source, int quote, ref SimpleBlockLine line)
    {
        int close = FindSimpleQuoteEnd(source, quote);
        int colon = close < 0 ? -1 : SkipSimpleSpaces(source, close);
        if (colon < 0 || colon - quote > YamlLimits.MaxImplicitKeyLength || !IsSimpleValueIndicator(source, colon))
        {
            line.Kind = SimpleLineOther;
            return;
        }

        line.KeyStart = quote;
        line.KeyEnd = close;
        line.Flags |= SimpleLineQuotedKey;
        ReadSimpleEntryValue(source, colon + 1, ref line);
    }

    /// <summary>
    /// Reads the value of a mapping entry byte by byte, after its value indicator: nothing, when the value follows on
    /// later lines; a plain scalar, which a comment may end; or what <see cref="ReadSimpleSpecialValue" /> reads.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="after">The byte offset just past the value indicator.</param>
    /// <param name="line">The line, whose value and end are filled in, or whose kind becomes other.</param>
    private static void ReadSimpleEntryValue(ReadOnlySpan<byte> source, int after, ref SimpleBlockLine line)
    {
        int length = source.Length;
        int valueStart = SkipSimpleSpaces(source, after);
        line.ValueStart = valueStart;
        if (valueStart == length || source[valueStart] == (byte)'\n')
        {
            line.End = valueStart;
            return;
        }

        if (!IsSimpleValueStart(source, valueStart))
        {
            line.End = SimpleLineEndAt(source, valueStart);
            ReadSimpleSpecialValue(source, ref line);
            return;
        }

        int end = FindSimpleValueEnd(source, valueStart);
        if (end < 0)
        {
            line.Kind = SimpleLineOther;
            return;
        }

        line.End = end < length && source[end] == (byte)'#' ? SimpleLineEndAt(source, end) : end;
        line.ValueEnd = TrimmedSimpleEnd(source, valueStart, end);
    }

    /// <summary>
    /// Reads a value that does not begin a plain scalar, at the line's value start, after a value indicator or a dash
    /// and the spaces after it: a comment, which leaves the value to the lines after it, or a quoted scalar that closes
    /// on its line or an empty flow collection, after which only spaces and a comment may follow, as the general
    /// parse's reading of the line's trailing space and comment requires; anything else is not in the form.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="line">The line, whose value start and end are set, filled in.</param>
    private static void ReadSimpleSpecialValue(ReadOnlySpan<byte> source, ref SimpleBlockLine line)
    {
        int start = line.ValueStart;
        byte first = source[start];
        if (first == (byte)'#')
        {
            line.ValueStart = line.End;
            return;
        }

        // A quoted scalar that closes on its line, or an empty flow collection, which the prescan found its closing
        // bracket or brace right after; either may be followed only by spaces and a comment.
        int close = first switch
        {
            (byte)'"' or (byte)'\'' => FindSimpleQuoteEnd(source, start),
            (byte)'[' or (byte)'{' => start + 1 < source.Length && source[start + 1] == first + 2 ? start + 2 : -1,
            _ => -1,
        };

        if (close >= 0 && IsSimpleLineTail(source, close))
            line.Flags |= SimpleLineSpecialValue;
        else
            line.Kind = SimpleLineOther;
    }

    /// <summary>
    /// Reads an item whose content does not begin a plain scalar: a quoted scalar that a value indicator follows, the
    /// key of a mapping that begins on the dash's line, as the general parse's probe for a mapping finds it; or what
    /// <see cref="ReadSimpleSpecialValue" /> reads as the item's scalar.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="line">The line, an item whose content start and end are set, filled in.</param>
    private static void ReadSimpleSpecialItem(ReadOnlySpan<byte> source, ref SimpleBlockLine line)
    {
        int content = line.ValueStart;
        if (source[content] is (byte)'"' or (byte)'\'')
        {
            int close = FindSimpleQuoteEnd(source, content);
            if (close >= 0 && IsSimpleValueIndicator(source, SkipSimpleSpaces(source, close)))
            {
                line.Flags = SimpleLineMappingItem;
                ReadSimpleQuotedKeyEntry(source, content, ref line);
                return;
            }
        }

        ReadSimpleSpecialValue(source, ref line);
    }

    /// <summary>
    /// Reads a line from the bit masks of the <see cref="SimpleBlockWindow" /> bytes at its start, when it ends among
    /// them.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="lineStart">
    /// The byte offset at which the line begins, at least <see cref="SimpleBlockWindow" /> bytes before the end.
    /// </param>
    /// <param name="line">The line, filled in when the method returns <see langword="true" />.</param>
    /// <returns>
    /// <see langword="true" /> when the line was read; <see langword="false" /> when it does not end within the window,
    /// with nothing read.
    /// </returns>
    /// <remarks>
    /// Bit <c>i</c> of each mask describes the byte at <c>lineStart + i</c>. A line's bytes end at its line feed, the
    /// window's lowest set bit of the line-feed mask, and every position read below lies at or before it, so the bytes
    /// of the lines after it never decide anything.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ReadSimpleWindowLine(ReadOnlySpan<byte> source, int lineStart, ref SimpleBlockLine line)
    {
        LoadSimpleMasks(ref Unsafe.AsRef(in source[lineStart]), out ulong spaces, out ulong breaks, out ulong colons, out ulong hashes);
        int lineFeed = BitOperations.TrailingZeroCount(breaks);
        if (lineFeed == SimpleBlockWindow)
            return false;

        // The line ends at its line feed, and its content at its line break: the carriage return right before the line
        // feed, when the document holds carriage returns and one stands there, which then marks the line break in the
        // line-feed mask as the line feed does.
        int end = lineFeed;
        if (line.CarriageReturns && end > 0 && source[lineStart + end - 1] == (byte)'\r')
        {
            end--;
            breaks |= 1UL << end;
        }

        ulong nonSpaces = ~spaces;
        int start = BitOperations.TrailingZeroCount(nonSpaces);
        line.End = lineStart + lineFeed;
        line.LineStart = lineStart;
        line.Start = lineStart + start;
        line.Flags = 0;
        if (start == end)
        {
            line.Kind = SimpleLineBlank;
            return true;
        }

        // Below, start < end <= 63, so every shift is by less than 64.
        byte first = source[lineStart + start];
        ulong lineBits = (1UL << end) - 1;
        if (first == (byte)'-' && (((spaces | breaks) >> (start + 1)) & 1) != 0)
        {
            line.Kind = SimpleLineItem;
            int content = BitOperations.TrailingZeroCount(nonSpaces & (~0UL << (start + 1)));
            if (content == end)
            {
                // Nothing follows the dash: the item's content starts at the line feed, as the byte reading starts it.
                line.ValueStart = line.End;
                return true;
            }

            line.ValueStart = lineStart + content;

            if (!IsSimpleValueStart(source, lineStart + content))
            {
                ReadSimpleSpecialItem(source, ref line);
                return true;
            }

            // The first colon before a space or line break makes the item a mapping, unless a number sign after a space,
            // a comment, comes first, which ends the item's scalar.
            ulong rest = lineBits & (~0UL << (content + 1));
            int mappingColon = BitOperations.TrailingZeroCount(colons & ((spaces | breaks) >> 1) & rest);
            int comment = BitOperations.TrailingZeroCount(hashes & (spaces << 1) & rest);
            if (comment < mappingColon)
            {
                line.ValueEnd = lineStart + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & lineBits & ((1UL << comment) - 1));
                return true;
            }

            if (mappingColon == SimpleBlockWindow)
            {
                line.ValueEnd = lineStart + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & lineBits);
                return true;
            }

            if (!IsWordByte(source[lineStart + content]))
            {
                line.Kind = SimpleLineOther;
                return true;
            }

            line.Flags = SimpleLineMappingItem;
            ReadSimpleWindowEntry(source, lineStart, content, end, spaces, breaks, colons, hashes, ref line);
            return true;
        }

        if (!IsWordByte(first))
        {
            ReadSimpleOtherLine(source, lineStart + start, ref line);
            return true;
        }

        line.Kind = SimpleLineEntry;
        ReadSimpleWindowEntry(source, lineStart, start, end, spaces, breaks, colons, hashes, ref line);
        return true;
    }

    /// <summary>
    /// Reads a mapping entry whose key is plain from the bit masks of its line, as <see cref="ReadSimpleEntry" /> reads
    /// it byte by byte.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="lineStart">The byte offset at which the line begins.</param>
    /// <param name="key">The key's first byte, a word byte, relative to the line's start.</param>
    /// <param name="end">
    /// The line break that ends the line's content, relative to the line's start, below 64: its line feed, or the
    /// carriage return before it.
    /// </param>
    /// <param name="spaces">The mask of the window's spaces.</param>
    /// <param name="breaks">
    /// The mask of the window's line feeds, and of the carriage return that ends the line's content when one does.
    /// </param>
    /// <param name="colons">The mask of the window's colons.</param>
    /// <param name="hashes">The mask of the window's number signs.</param>
    /// <param name="line">The line, whose key and value are filled in, or whose kind becomes other.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ReadSimpleWindowEntry(
        ReadOnlySpan<byte> source,
        int lineStart,
        int key,
        int end,
        ulong spaces,
        ulong breaks,
        ulong colons,
        ulong hashes,
        ref SimpleBlockLine line)
    {
        // The key ends at the first colon, number sign or line break after its first byte; it must be a colon, followed
        // by a space or the line break.
        int colon = BitOperations.TrailingZeroCount((colons | hashes | breaks) & (~0UL << (key + 1)));
        if (colon == end || ((hashes >> colon) & 1) != 0 || (((spaces | breaks) >> (colon + 1)) & 1) == 0)
        {
            line.Kind = SimpleLineOther;
            return;
        }

        // The key's last byte that is not a space lies between its first byte and the colon.
        ulong nonSpaces = ~spaces;
        line.KeyStart = lineStart + key;
        line.KeyEnd = lineStart + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & ((1UL << colon) - 1) & (~0UL << key));
        int value = BitOperations.TrailingZeroCount(nonSpaces & (~0UL << (colon + 1)));
        if (value == end)
        {
            // Nothing follows the value indicator: the value starts at the line feed, as the byte reading starts it.
            line.ValueStart = line.End;
            return;
        }

        line.ValueStart = lineStart + value;

        if (!IsSimpleValueStart(source, lineStart + value))
        {
            ReadSimpleSpecialValue(source, ref line);
            return;
        }

        // A number sign after a space begins a comment, which ends the value. The value's bytes are those before the
        // first comment, or the line's bytes when it holds none: the comment bits less one, less the comment bits, are
        // every bit below the first.
        ulong lineBits = (1UL << end) - 1;
        ulong comments = hashes & (spaces << 1) & lineBits & (~0UL << (value + 1));
        ulong valueBits = lineBits & (comments - 1) & ~comments;

        // A colon in the value before a space or the line break, a value indicator the general parse rejects, leaves the
        // line to the general parse. The mask of line breaks holds the carriage return that ends the line's content, when
        // one does; a colon at the end of a comment lies outside the value's bits.
        if ((colons & ((spaces | breaks) >> 1) & valueBits & (~0UL << (value + 1))) != 0)
        {
            line.Kind = SimpleLineOther;
            return;
        }

        line.ValueEnd = lineStart + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & valueBits);
    }

    /// <summary>
    /// Computes the bit masks of the spaces, line feeds, colons and number signs among the
    /// <see cref="SimpleBlockWindow" /> bytes at a reference.
    /// </summary>
    /// <param name="at">
    /// A reference to the first byte, at least <see cref="SimpleBlockWindow" /> bytes before the end.
    /// </param>
    /// <param name="spaces">When the method returns, the mask of the spaces.</param>
    /// <param name="breaks">When the method returns, the mask of the line feeds.</param>
    /// <param name="colons">When the method returns, the mask of the colons.</param>
    /// <param name="hashes">When the method returns, the mask of the number signs.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void LoadSimpleMasks(ref byte at, out ulong spaces, out ulong breaks, out ulong colons, out ulong hashes)
    {
        if (Vector512.IsHardwareAccelerated)
        {
            Vector512<byte> bytes = Vector512.LoadUnsafe(ref at);
            spaces = Vector512.Equals(bytes, Vector512.Create((byte)' ')).ExtractMostSignificantBits();
            breaks = Vector512.Equals(bytes, Vector512.Create((byte)'\n')).ExtractMostSignificantBits();
            colons = Vector512.Equals(bytes, Vector512.Create((byte)':')).ExtractMostSignificantBits();
            hashes = Vector512.Equals(bytes, Vector512.Create((byte)'#')).ExtractMostSignificantBits();
        }
        else if (Vector256.IsHardwareAccelerated)
        {
            Vector256<byte> low = Vector256.LoadUnsafe(ref at);
            Vector256<byte> high = Vector256.LoadUnsafe(ref at, 32);
            spaces = Mask256(low, high, (byte)' ');
            breaks = Mask256(low, high, (byte)'\n');
            colons = Mask256(low, high, (byte)':');
            hashes = Mask256(low, high, (byte)'#');
        }
        else
        {
            Vector128<byte> first = Vector128.LoadUnsafe(ref at);
            Vector128<byte> second = Vector128.LoadUnsafe(ref at, 16);
            Vector128<byte> third = Vector128.LoadUnsafe(ref at, 32);
            Vector128<byte> fourth = Vector128.LoadUnsafe(ref at, 48);
            spaces = Mask128(first, second, third, fourth, (byte)' ');
            breaks = Mask128(first, second, third, fourth, (byte)'\n');
            colons = Mask128(first, second, third, fourth, (byte)':');
            hashes = Mask128(first, second, third, fourth, (byte)'#');
        }
    }

    /// <summary>
    /// Computes the bit mask of the bytes equal to a value among two 32-byte vectors.
    /// </summary>
    /// <param name="low">The first 32 bytes.</param>
    /// <param name="high">The next 32 bytes.</param>
    /// <param name="value">The byte value.</param>
    /// <returns>The mask, bit <c>i</c> for byte <c>i</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mask256(Vector256<byte> low, Vector256<byte> high, byte value)
    {
        Vector256<byte> match = Vector256.Create(value);
        return Vector256.Equals(low, match).ExtractMostSignificantBits()
            | ((ulong)Vector256.Equals(high, match).ExtractMostSignificantBits() << 32);
    }

    /// <summary>
    /// Computes the bit mask of the bytes equal to a value among four 16-byte vectors.
    /// </summary>
    /// <param name="first">The first 16 bytes.</param>
    /// <param name="second">The next 16 bytes.</param>
    /// <param name="third">The 16 bytes after those.</param>
    /// <param name="fourth">The last 16 bytes.</param>
    /// <param name="value">The byte value.</param>
    /// <returns>The mask, bit <c>i</c> for byte <c>i</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mask128(Vector128<byte> first, Vector128<byte> second, Vector128<byte> third, Vector128<byte> fourth, byte value)
    {
        Vector128<byte> match = Vector128.Create(value);
        return Vector128.Equals(first, match).ExtractMostSignificantBits()
            | ((ulong)Vector128.Equals(second, match).ExtractMostSignificantBits() << 16)
            | ((ulong)Vector128.Equals(third, match).ExtractMostSignificantBits() << 32)
            | ((ulong)Vector128.Equals(fourth, match).ExtractMostSignificantBits() << 48);
    }

    /// <summary>
    /// Finds the end of a mapping entry's plain value, as the general parse's scan of the value's line finds it, unless
    /// the line holds what the simple block form leaves to the general parse.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset of the value's first byte, which cannot stop it.</param>
    /// <returns>
    /// The byte offset of the line feed that ends the value, or the source length, or of the number sign after a space
    /// that begins a comment, which ends the value; or <c>-1</c> when a value indicator, which the general parse
    /// rejects, stands in the value: a colon before a space, or a colon at the end of the line, before its line break
    /// or the end of the input.
    /// </returns>
    /// <remarks>
    /// Only once the scan stops at the line feed or the end of the input is the byte before it, or before the carriage
    /// return that ends the line's content, tested for a colon, so the scan of the value's bytes does no more work for
    /// a colon at the end of the line.
    /// </remarks>
    private static int FindSimpleValueEnd(ReadOnlySpan<byte> source, int start)
    {
        int length = source.Length;
        int p = start + 1;
        while (p < length)
        {
            byte b = source[p];
            if (b == (byte)'\n')
                break;

            if (b == (byte)'#' && source[p - 1] == (byte)' ')
                return p;

            if (b == (byte)':' && p + 1 < length && source[p + 1] == (byte)' ')
                return -1;

            p++;
        }

        // The value's first byte cannot stop it, and a carriage return stands only before a line feed, so the last byte
        // of the line's content is the value's.
        int last = source[p - 1] == (byte)'\r' ? p - 2 : p - 1;
        return source[last] == (byte)':' ? -1 : p;
    }

    /// <summary>
    /// Finds the end of a sequence item's content on the dash's line, and whether a colon there makes the item a
    /// mapping, as the general parse's probe for a mapping decides.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset of the item's first byte, which cannot stop it.</param>
    /// <param name="mapping">
    /// When the method returns, <see langword="true" /> when a colon before a space, a line break or the end of the
    /// input makes the item a mapping, whose key ends at the returned offset.
    /// </param>
    /// <returns>
    /// The byte offset of the colon that makes the item a mapping; or, for a scalar item, of the line feed that ends
    /// it, or the source length, or of the number sign after a space that begins a comment, which ends the scalar
    /// before any colon after it could make the item a mapping.
    /// </returns>
    private static int FindSimpleItemStop(ReadOnlySpan<byte> source, int start, out bool mapping)
    {
        int length = source.Length;
        int p = start + 1;
        while (p < length)
        {
            byte b = source[p];
            if (b == (byte)'\n' || (b == (byte)'#' && source[p - 1] == (byte)' '))
                break;

            if (b == (byte)':' && (p + 1 == length || source[p + 1] is (byte)' ' or (byte)'\n' or (byte)'\r'))
            {
                mapping = true;
                return p;
            }

            p++;
        }

        mapping = false;
        return p;
    }

    /// <summary>
    /// Determines whether a value indicator stands at a byte offset: a colon followed by a space, a line break or the
    /// end of the input, as the general parse's probe for a mapping and its key reading require.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="offset">The byte offset, at most the source length.</param>
    /// <returns><see langword="true" /> when a value indicator stands there.</returns>
    private static bool IsSimpleValueIndicator(ReadOnlySpan<byte> source, int offset) =>
        offset < source.Length && source[offset] == (byte)':'
        && (offset + 1 == source.Length || source[offset + 1] is (byte)' ' or (byte)'\n' or (byte)'\r');

    /// <summary>
    /// Returns the offset of the first byte at or after a byte offset that is neither a space nor a carriage return,
    /// which stands only before a line feed.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="offset">The byte offset, at most the source length.</param>
    /// <returns>The offset of that byte, or the source length.</returns>
    private static int SkipSimpleSpaces(ReadOnlySpan<byte> source, int offset)
    {
        while (offset < source.Length && source[offset] is (byte)' ' or (byte)'\r')
            offset++;

        return offset;
    }

    /// <summary>
    /// Finds the end of the line that holds a byte offset.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="offset">The byte offset, below the source length.</param>
    /// <returns>The byte offset of the line feed that ends the line, or the source length.</returns>
    private static int SimpleLineEndAt(ReadOnlySpan<byte> source, int offset)
    {
        int lineBreak = source[offset..].IndexOf((byte)'\n');
        return lineBreak < 0 ? source.Length : offset + lineBreak;
    }

    /// <summary>
    /// Determines whether the line at a byte offset is a document marker line that ends the document, as the general
    /// parse's boundary test and its reading of an end marker's line decide: three dashes, followed by a space, a line
    /// break or the end of the input, or three dots, followed on their line by nothing but spaces and a comment.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="lineStart">The byte offset at which the line begins.</param>
    /// <returns><see langword="true" /> when the line ends the document.</returns>
    /// <remarks>
    /// <see cref="ParseDocument" /> reads the first document of a stream and nothing after it, so whatever follows a
    /// start marker on its line belongs to the next document; the line of an end marker, though, may hold nothing else.
    /// </remarks>
    private static bool IsSimpleDocumentEnd(ReadOnlySpan<byte> source, int lineStart)
    {
        int after = lineStart + 3;
        if (after > source.Length)
            return false;

        byte marker = source[lineStart];
        if (marker is not ((byte)'-' or (byte)'.') || source[lineStart + 1] != marker || source[lineStart + 2] != marker)
            return false;

        if (after == source.Length || source[after] is (byte)'\n' or (byte)'\r')
            return true;

        return source[after] == (byte)' ' && (marker == (byte)'-' || IsSimpleLineTail(source, after));
    }

    /// <summary>
    /// Determines whether the line at a byte offset is a document start marker alone on its line but for a comment,
    /// which the general parse consumes before the document's first node.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="lineStart">The byte offset at which the line begins.</param>
    /// <returns>
    /// <see langword="true" /> when the line is three dashes followed by nothing but spaces and a comment.
    /// </returns>
    private static bool IsSimpleDocumentStart(ReadOnlySpan<byte> source, int lineStart) =>
        source.Length - lineStart >= 3 && source.Slice(lineStart, 3).SequenceEqual("---"u8) && IsSimpleLineTail(source, lineStart + 3);

    /// <summary>
    /// Determines whether the rest of a line, from a byte offset, holds nothing but spaces and, after a space, a
    /// comment, before its line break, as the general parse's reading of a line's trailing space and comment accepts
    /// it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="offset">The byte offset, at most the source length.</param>
    /// <returns>
    /// <see langword="true" /> when only spaces, and a comment after at least one of them, lie between the offset and
    /// the line's end.
    /// </returns>
    private static bool IsSimpleLineTail(ReadOnlySpan<byte> source, int offset)
    {
        int p = SkipSimpleSpaces(source, offset);
        return p == source.Length || source[p] == (byte)'\n' || (source[p] == (byte)'#' && p > offset);
    }

    /// <summary>
    /// Returns the end of a source range once its trailing spaces, and the carriage return that may end it before a
    /// line feed, are removed, for a range whose first byte is neither.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset at which the range begins.</param>
    /// <param name="end">The byte offset just past the range.</param>
    /// <returns>
    /// The byte offset just past the range's last byte that is neither a space nor a carriage return.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int TrimmedSimpleEnd(ReadOnlySpan<byte> source, int start, int end)
    {
        while (end > start && source[end - 1] is (byte)' ' or (byte)'\r')
            end--;

        return end;
    }

    /// <summary>
    /// Determines whether a value at a byte offset of a document in the simple block form begins as
    /// <see cref="IsPlainValueStart(int)" /> requires.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="offset">The byte offset, below the source length.</param>
    /// <returns><see langword="true" /> when a plain value begins there.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSimpleValueStart(ReadOnlySpan<byte> source, int offset)
    {
        byte b = source[offset];
        return IsWordByte(b)
            || (b is (byte)'-' or (byte)'+' or (byte)'.' && offset + 1 < source.Length && source[offset + 1] is >= (byte)'0' and <= (byte)'9');
    }
}
