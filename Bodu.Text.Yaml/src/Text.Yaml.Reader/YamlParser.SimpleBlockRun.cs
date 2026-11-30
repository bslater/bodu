// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockRun.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Reads the runs of lines a document in the simple block form is mostly made of: the scalar entries of one mapping, or
/// the scalar items of one sequence, each line at the container's column.
/// </summary>
/// <remarks>
/// <para>
/// A run continues while each line ends within the <see cref="SimpleBlockWindow" /> bytes from its start and has
/// exactly the shape the run reads; the first line of any other shape, or one the window cannot hold, ends the run with
/// nothing of it read, and <see cref="ScanSimpleBlock" /> reads it in context. A line a run reads is one that loop
/// would read alike: at the innermost container's column, with no value pending, it adds the same row, named by the
/// same key, after the same check for a duplicate key.
/// </para>
/// <para>
/// A run settles a key as new only when the key's two bits are not both set in its mapping's filter, and while the
/// mapping holds no more keys than are scanned; any other key ends the run, for <see cref="AddSimpleKey" /> to check.
/// The run keeps the row count, the key stack's height and the mapping's chain of children in locals, and writes them
/// back when it ends.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>
    /// Reads the lines from a byte offset that each hold an entry of a mapping, at its column, whose value is a scalar
    /// on the line.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="pos">
    /// The byte offset of the first line, at most <see cref="SimpleBlockWindow" /> bytes before the end.
    /// </param>
    /// <param name="frame">The mapping, the innermost open container, with no value pending.</param>
    /// <param name="rows">The row buffer.</param>
    /// <param name="count">The number of rows, incremented for each entry read.</param>
    /// <param name="keyTop">The height of the key stack, incremented for each entry read.</param>
    /// <returns>The byte offset of the first line not read.</returns>
    private int ReadSimpleEntryRun(ReadOnlySpan<byte> source, int pos, ref SimpleBlockFrame frame, YamlReaderRow[] rows, ref int count, ref int keyTop)
    {
        if (frame.Table is not null)
            return pos;

        SimpleBlockKey[] keys = _simpleKeys;
        int windowLimit = source.Length - SimpleBlockWindow;
        int indent = frame.Indent;
        int keyLimit = Math.Min(keys.Length, frame.KeyBase + SimpleBlockScanLimit);
        int rowCount = count;
        int keyCount = keyTop;
        int first = frame.FirstChild;
        int last = frame.LastChild;
        int children = frame.Count;
        ulong filter = frame.Filter;
        ref byte origin = ref MemoryMarshal.GetReference(source);
        while (pos <= windowLimit && rowCount < rows.Length && keyCount < keyLimit)
        {
            LoadSimpleMasks(ref Unsafe.Add(ref origin, pos), out ulong spaces, out ulong breaks, out ulong colons, out ulong hashes);
            ulong nonSpaces = ~spaces;
            int end = BitOperations.TrailingZeroCount(breaks);

            // The line ends in the window and holds a key, beginning with a word byte at the mapping's column.
            if (end == SimpleBlockWindow || BitOperations.TrailingZeroCount(nonSpaces) != indent || indent >= end
                || !IsWordByte(Unsafe.Add(ref origin, pos + indent)))
            {
                break;
            }

            // The key ends at the first colon, number sign or line feed after its first byte, which is a colon before a
            // space; after the spaces, a value begins on the line, with no colon before a space and no number sign after
            // one, and with a first byte that begins a plain scalar.
            int colon = BitOperations.TrailingZeroCount((colons | hashes | breaks) & (~0UL << (indent + 1)));
            if (((colons >> colon) & 1) == 0 || ((spaces >> (colon + 1)) & 1) == 0)
                break;

            int value = BitOperations.TrailingZeroCount(nonSpaces & (~0UL << (colon + 1)));
            ulong lineBits = (1UL << end) - 1;
            if (value == end || (((colons & (spaces >> 1)) | (hashes & (spaces << 1))) & lineBits & (~0UL << (value + 1))) != 0
                || !IsSimpleValueStart(ref Unsafe.Add(ref origin, pos + value)))
            {
                break;
            }

            int keyStart = pos + indent;
            int keyLength = pos + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & ((1UL << colon) - 1)) - keyStart;
            int hash = SimpleKeyHash(source, keyStart, keyLength);
            ulong bits = (1UL << hash) | (1UL << (hash >> 6));
            if ((filter & bits) == bits)
                break;

            filter |= bits;
            ref SimpleBlockKey key = ref keys[keyCount++];
            key.Hash = hash;
            key.Start = keyStart;
            key.Length = keyLength;

            SetSimpleScalar(ref rows[rowCount], source, pos + value, pos + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & lineBits), keyStart, keyLength);
            if (children == 0)
                first = rowCount;
            else
                rows[last].NextSibling = rowCount;

            last = rowCount++;
            children++;
            pos += end + 1;
        }

        count = rowCount;
        keyTop = keyCount;
        frame.FirstChild = first;
        frame.LastChild = last;
        frame.Count = children;
        frame.Filter = filter;
        return pos;
    }

    /// <summary>
    /// Reads the lines from a byte offset that each hold an item of a sequence, at its column, that is a scalar on the
    /// dash's line.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="pos">
    /// The byte offset of the first line, at most <see cref="SimpleBlockWindow" /> bytes before the end.
    /// </param>
    /// <param name="frame">The sequence, the innermost open container, with no item pending.</param>
    /// <param name="rows">The row buffer.</param>
    /// <param name="count">The number of rows, incremented for each item read.</param>
    /// <returns>The byte offset of the first line not read.</returns>
    private int ReadSimpleItemRun(ReadOnlySpan<byte> source, int pos, ref SimpleBlockFrame frame, YamlReaderRow[] rows, ref int count)
    {
        int windowLimit = source.Length - SimpleBlockWindow;
        int indent = frame.Indent;
        int rowCount = count;
        int first = frame.FirstChild;
        int last = frame.LastChild;
        int children = frame.Count;
        ref byte origin = ref MemoryMarshal.GetReference(source);
        while (pos <= windowLimit && rowCount < rows.Length)
        {
            LoadSimpleMasks(ref Unsafe.Add(ref origin, pos), out ulong spaces, out ulong breaks, out ulong colons, out ulong hashes);
            ulong nonSpaces = ~spaces;
            int end = BitOperations.TrailingZeroCount(breaks);

            // The line ends in the window and holds a dash at the sequence's column, before a space.
            if (end == SimpleBlockWindow || BitOperations.TrailingZeroCount(nonSpaces) != indent || indent >= end
                || Unsafe.Add(ref origin, pos + indent) != (byte)'-' || ((spaces >> (indent + 1)) & 1) == 0)
            {
                break;
            }

            // After the spaces, the item begins on the line, with no colon before a space or the line feed, which would
            // make it a mapping, and no number sign after a space, and with a first byte that begins a plain scalar.
            int content = BitOperations.TrailingZeroCount(nonSpaces & (~0UL << (indent + 1)));
            ulong lineBits = (1UL << end) - 1;
            if (content == end || (((colons & ((spaces | breaks) >> 1)) | (hashes & (spaces << 1))) & lineBits & (~0UL << (content + 1))) != 0
                || !IsSimpleValueStart(ref Unsafe.Add(ref origin, pos + content)))
            {
                break;
            }

            SetSimpleScalar(ref rows[rowCount], source, pos + content, pos + SimpleBlockWindow - BitOperations.LeadingZeroCount(nonSpaces & lineBits), 0, -1);
            if (children == 0)
                first = rowCount;
            else
                rows[last].NextSibling = rowCount;

            last = rowCount++;
            children++;
            pos += end + 1;
        }

        count = rowCount;
        frame.FirstChild = first;
        frame.LastChild = last;
        frame.Count = children;
        return pos;
    }

    /// <summary>
    /// Determines whether a value whose first byte lies before the line feed that ends its line in a window begins as
    /// <see cref="IsPlainValueStart(int)" /> requires.
    /// </summary>
    /// <param name="first">A reference to the value's first byte, which a byte of the window follows.</param>
    /// <returns><see langword="true" /> when a plain value begins there.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSimpleValueStart(ref byte first)
    {
        byte b = first;
        return IsWordByte(b) || (b is (byte)'-' or (byte)'+' or (byte)'.' && (uint)(Unsafe.Add(ref first, 1) - '0') <= 9);
    }
}
