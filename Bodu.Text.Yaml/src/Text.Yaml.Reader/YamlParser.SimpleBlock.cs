// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlock.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Reads a document written in the simple block form, the form a serializer writes and most data documents take, in one
/// pass over its lines, producing exactly the rows the general parse produces for it.
/// </summary>
/// <remarks>
/// <para>
/// A document is in the simple block form when it holds only printable ASCII characters and line feeds, and each of its
/// lines is blank or is one of: <c>key: value</c> or <c>key:</c> in a block mapping, <c>- value</c> or <c>-</c> in a
/// block sequence, or <c>- key: value</c> or <c>- key:</c>, which begins a mapping as an item of a sequence. Every key
/// and value is a plain scalar on its line: a key begins with an ASCII letter, digit or underscore and holds no colon
/// or number sign; a value begins as <see cref="IsPlainValueStart(int)" /> requires and holds no colon before a space
/// and no number sign after one, and, as a sequence item, no colon before a space or the end of its line. A container
/// nests by indentation as the general parse nests it, no deeper than the maximum depth, and no mapping repeats a key.
/// </para>
/// <para>
/// The reading declines a document in any other form, and leaves the store empty for the general parse, which then
/// reads the document from its start. A document the reading declines therefore reads, and fails, exactly as it always
/// has; one it reads is one the general parse reads without error, into the same rows.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>The number of keys up to which a mapping read in the simple block form is checked for a duplicate by scanning its keys; a larger mapping's keys are held in a table.</summary>
    private const int SimpleBlockScanLimit = 32;

    /// <summary>The number of keys whose hash equals another key's but whose text does not, beyond which the reading declines the document rather than compare more keys byte by byte.</summary>
    private const int SimpleBlockCollisionLimit = 64;

    /// <summary>The largest key table kept for the next mapping at the same depth.</summary>
    private const int SimpleBlockReusableTableLength = 1 << 16;

    /// <summary>No value is pending: the line before held its entry's or item's value, or opened the document.</summary>
    private const int SimpleBlockNoPending = 0;

    /// <summary>A mapping entry's key ended its line, so the entry's value is on the lines that follow, or is null.</summary>
    private const int SimpleBlockPendingValue = 1;

    /// <summary>A sequence item's dash ended its line, so the item is on the lines that follow, or is null.</summary>
    private const int SimpleBlockPendingItem = 2;

    /// <summary>The letters, as offsets from <c>a</c> in either case, that begin a null or Boolean form of the YAML 1.2 core schema: <c>f</c>, <c>n</c> and <c>t</c>.</summary>
    private const uint SimpleNonStringLetters12 = (1u << ('f' - 'a')) | (1u << ('n' - 'a')) | (1u << ('t' - 'a'));

    /// <summary>The letters, as offsets from <c>a</c> in either case, that begin a null or Boolean form of the YAML 1.1 schema: those of the core schema and <c>o</c> and <c>y</c>.</summary>
    private const uint SimpleNonStringLetters11 = SimpleNonStringLetters12 | (1u << ('o' - 'a')) | (1u << ('y' - 'a'));

    /// <summary>The open containers of the document being read in the simple block form, reused by each document.</summary>
    private SimpleBlockFrame[]? _simpleFrames;

    /// <summary>The keys of the open mappings, each mapping's above its parent's, reused by each document.</summary>
    private SimpleBlockKey[] _simpleKeys = [];

    /// <summary>The key table kept for each depth, reused by the next mapping too large to scan at that depth; <see langword="null" /> until one is needed.</summary>
    private int[]?[]? _simpleTables;

    /// <summary>The number of key hash collisions the reading may still compare before it declines the document.</summary>
    private int _simpleCollisionBudget;

    /// <summary>The number of extra table slots the reading may still probe before it declines the document.</summary>
    private int _simpleProbeBudget;

    /// <summary>The letters, as offsets from <c>a</c> in either case, that begin a null or Boolean form of the schema of the document being read.</summary>
    private uint _simpleNonStringLetters;

    /// <summary>
    /// Reads the document when it is in the simple block form, into the store's rows, and composes it.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the document was read; <see langword="false" /> when it is not in the simple block
    /// form, with the store's rows emptied and nothing else changed.
    /// </returns>
    /// <exception cref="YamlFormatException">
    /// The composition of a document read in the simple block form fails, as it fails for the general parse.
    /// </exception>
    private bool TryParseSimpleBlock()
    {
        int length = _length;
        ReadOnlySpan<byte> source = _source.AsSpan(0, length);
        if (length == 0 || !IsSimpleBlockSource(source))
            return false;

        _simpleCollisionBudget = SimpleBlockCollisionLimit;
        _simpleProbeBudget = length + 1024;
        _simpleNonStringLetters = _version == YamlSpecVersion.V1_1 ? SimpleNonStringLetters11 : SimpleNonStringLetters12;
        if (!ScanSimpleBlock(source))
        {
            _store.ClearRows();
            return false;
        }

        // A document in the simple block form has no alias, tag or merge key, so composing it does only what composing
        // it after the general parse does: it enforces the expansion budget when the rows alone could exceed it.
        _documentHasAliases = false;
        _documentHasTags = false;
        _documentHasMergeKeys = false;
        Compose();
        return true;
    }

    /// <summary>
    /// Determines whether every byte of a source is a printable ASCII character, from space to tilde, or a line feed,
    /// the bytes a document in the simple block form may hold.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when every byte is one of them; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// A byte is outside the printable range exactly when, less the space, it exceeds the distance from space to tilde
    /// as an unsigned byte, so that one subtraction and one comparison classify each byte, and the line feeds, which
    /// that comparison also selects, are then let through.
    /// </remarks>
    private static bool IsSimpleBlockSource(ReadOnlySpan<byte> source)
    {
        ref byte origin = ref MemoryMarshal.GetReference(source);
        int length = source.Length;
        int i = 0;
        if (Vector512.IsHardwareAccelerated && length >= Vector512<byte>.Count)
        {
            Vector512<byte> space = Vector512.Create((byte)' ');
            Vector512<byte> range = Vector512.Create((byte)('~' - ' '));
            Vector512<byte> lineFeed = Vector512.Create((byte)'\n');
            for (; i <= length - Vector512<byte>.Count; i += Vector512<byte>.Count)
            {
                Vector512<byte> bytes = Vector512.LoadUnsafe(ref origin, (nuint)i);
                if (Vector512.AndNot(Vector512.GreaterThan(bytes - space, range), Vector512.Equals(bytes, lineFeed)) != Vector512<byte>.Zero)
                    return false;
            }
        }
        else if (Vector256.IsHardwareAccelerated && length >= Vector256<byte>.Count)
        {
            Vector256<byte> space = Vector256.Create((byte)' ');
            Vector256<byte> range = Vector256.Create((byte)('~' - ' '));
            Vector256<byte> lineFeed = Vector256.Create((byte)'\n');
            for (; i <= length - Vector256<byte>.Count; i += Vector256<byte>.Count)
            {
                Vector256<byte> bytes = Vector256.LoadUnsafe(ref origin, (nuint)i);
                if (Vector256.AndNot(Vector256.GreaterThan(bytes - space, range), Vector256.Equals(bytes, lineFeed)) != Vector256<byte>.Zero)
                    return false;
            }
        }
        else if (Vector128.IsHardwareAccelerated && length >= Vector128<byte>.Count)
        {
            Vector128<byte> space = Vector128.Create((byte)' ');
            Vector128<byte> range = Vector128.Create((byte)('~' - ' '));
            Vector128<byte> lineFeed = Vector128.Create((byte)'\n');
            for (; i <= length - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                Vector128<byte> bytes = Vector128.LoadUnsafe(ref origin, (nuint)i);
                if (Vector128.AndNot(Vector128.GreaterThan(bytes - space, range), Vector128.Equals(bytes, lineFeed)) != Vector128<byte>.Zero)
                    return false;
            }
        }

        for (; i < length; i++)
        {
            byte b = Unsafe.Add(ref origin, i);
            if ((byte)(b - ' ') > '~' - ' ' && b != (byte)'\n')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Reads the lines of a document whose bytes are all printable ASCII characters and line feeds into the store's
    /// rows, as the general parse would, unless a line is not in the simple block form.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <returns>
    /// <see langword="true" /> when every line was read, with the store's row count set; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Each line is read in context here, unless the innermost container reads it itself: a run of lines that each hold
    /// a scalar entry of the innermost mapping, or a scalar item of the innermost sequence, at its column, is read by
    /// <see cref="ReadSimpleEntryRun" /> or <see cref="ReadSimpleItemRun" />, which leave the first line of any other
    /// shape to this loop.
    /// </remarks>
    private bool ScanSimpleBlock(ReadOnlySpan<byte> source)
    {
        YamlReaderStore store = _store;
        YamlReaderRow[] rows = store.Rows;
        SimpleBlockFrame[] frames = _simpleFrames ??= new SimpleBlockFrame[YamlLimits.AbsoluteMaxDepth];
        int maxDepth = _maxDepth;
        int length = source.Length;
        int windowLimit = length - SimpleBlockWindow;
        int count = 0;
        int depth = 0;
        int keyTop = 0;
        int pending = SimpleBlockNoPending;
        int pendingKeyStart = 0;
        int pendingKeyLength = -1;
        int pos = 0;
        bool read = false;
        SimpleBlockLine line = default;

        while (true)
        {
            if (pending == SimpleBlockNoPending && depth > 0 && pos <= windowLimit)
            {
                ref SimpleBlockFrame innermost = ref frames[depth - 1];
                pos = innermost.IsMapping
                    ? ReadSimpleEntryRun(source, pos, ref innermost, rows, ref count, ref keyTop)
                    : ReadSimpleItemRun(source, pos, ref innermost, rows, ref count);
            }

            int lineStart = pos;
            if (lineStart > windowLimit || !ReadSimpleWindowLine(source, lineStart, ref line))
                ReadSimpleLine(source, lineStart, ref line);

            if (line.Kind == SimpleLineBlank)
            {
                if (line.End == length)
                {
                    read = true;
                    break;
                }

                pos = line.End + 1;
                continue;
            }

            if (line.Kind == SimpleLineOther)
                break;

            int start = line.Start;
            int column = start - lineStart;
            bool dash = line.Kind == SimpleLineItem;

            // A line adds at most three rows: the pending value it settles, a mapping that begins on a dash's line,
            // and that mapping's first value.
            if (rows.Length - count < 3)
                rows = store.GrowRowBuffer(count);

            if (pending != SimpleBlockNoPending)
            {
                // The value of the entry or item that ended the line before is the node this line begins, when it is
                // indented further, or a sequence that begins at the key's own column (YAML 1.2.2 example 8.22); it
                // is otherwise null, at the line's first byte.
                ref SimpleBlockFrame parent = ref frames[depth - 1];
                int value = count++;
                if (column > parent.Indent || (dash && column == parent.Indent && pending == SimpleBlockPendingValue))
                {
                    if (depth == maxDepth)
                        break;

                    rows[value].SetContainer(dash ? YamlReaderNodeKind.Sequence : YamlReaderNodeKind.Mapping, start, pendingKeyStart, pendingKeyLength);
                    AppendSimpleChild(rows, ref parent, value);
                    OpenSimpleFrame(frames, ref depth, value, column, !dash, keyTop);

                    // The line is the new container's first entry or item, at its column: read again, it is read as
                    // the container's own, by the container's run when it has the shape a run reads.
                    pending = SimpleBlockNoPending;
                    continue;
                }
                else
                {
                    rows[value].SetPlainScalar(start, YamlValueKind.Null, 0, 0, pendingKeyStart, pendingKeyLength);
                    AppendSimpleChild(rows, ref parent, value);
                }

                pending = SimpleBlockNoPending;
            }

            // The line closes every container whose entries are indented further, and a sequence at its own column
            // when it is not an item; it then belongs to the innermost container left, at that container's column.
            bool aligned = false;
            while (depth > 0)
            {
                ref SimpleBlockFrame top = ref frames[depth - 1];
                if (column > top.Indent)
                    break;

                if (column == top.Indent && (top.IsMapping || dash))
                {
                    aligned = true;
                    break;
                }

                keyTop = CloseSimpleFrame(rows, frames, ref depth);
            }

            if (!aligned)
            {
                // Only the document's first content line begins a container at its own column; a line indented
                // further than its container, or one after the root has ended, is not in the simple block form.
                if (depth != 0 || count != 0)
                    break;

                rows[count].SetContainer(dash ? YamlReaderNodeKind.Sequence : YamlReaderNodeKind.Mapping, start, 0, -1);
                OpenSimpleFrame(frames, ref depth, count, column, !dash, keyTop);
                count++;
            }

            pos = line.End == length ? length : line.End + 1;
            if (dash)
            {
                // A dash at a mapping's column is not an entry of it.
                ref SimpleBlockFrame sequence = ref frames[depth - 1];
                if (sequence.IsMapping)
                    break;

                if (!line.MappingItem)
                {
                    if (line.ValueStart == line.End)
                    {
                        pending = SimpleBlockPendingItem;
                        pendingKeyStart = 0;
                        pendingKeyLength = -1;
                        continue;
                    }

                    int item = count++;
                    SetSimpleScalar(ref rows[item], source, line.ValueStart, line.ValueEnd, 0, -1);
                    AppendSimpleChild(rows, ref sequence, item);
                    continue;
                }

                // The item is a mapping whose first entry is the rest of the dash's line.
                if (depth == maxDepth)
                    break;

                int map = count++;
                rows[map].SetContainer(YamlReaderNodeKind.Mapping, line.KeyStart, 0, -1);
                AppendSimpleChild(rows, ref sequence, map);
                OpenSimpleFrame(frames, ref depth, map, line.KeyStart - lineStart, isMapping: true, keyTop);
            }

            ref SimpleBlockFrame frame = ref frames[depth - 1];
            int keyLength = line.KeyEnd - line.KeyStart;
            if (!AddSimpleKey(source, ref frame, depth - 1, ref keyTop, line.KeyStart, keyLength))
                break;

            if (line.ValueStart == line.End)
            {
                pending = SimpleBlockPendingValue;
                pendingKeyStart = line.KeyStart;
                pendingKeyLength = keyLength;
                continue;
            }

            int entry = count++;
            SetSimpleScalar(ref rows[entry], source, line.ValueStart, line.ValueEnd, line.KeyStart, keyLength);
            AppendSimpleChild(rows, ref frame, entry);
        }

        if (!read)
        {
            ReleaseSimpleFrames(frames, depth);
            return false;
        }

        // An empty document is left to the general parse, which reads it as a null.
        if (count == 0)
            return false;

        // A value still pending at the end of the input is null, at the end of the input.
        if (pending != SimpleBlockNoPending)
        {
            if (rows.Length == count)
                rows = store.GrowRowBuffer(count);

            int value = count++;
            rows[value].SetPlainScalar(length, YamlValueKind.Null, 0, 0, pendingKeyStart, pendingKeyLength);
            AppendSimpleChild(rows, ref frames[depth - 1], value);
        }

        while (depth > 0)
            _ = CloseSimpleFrame(rows, frames, ref depth);

        store.SetRowCount(count);
        return true;
    }

    /// <summary>
    /// Makes a row the plain scalar on one line that <see cref="NewPlainScalar" /> makes, resolving its type as
    /// <see cref="YamlScalarResolver.Resolve" /> resolves it.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset of the scalar's first byte.</param>
    /// <param name="end">The byte offset just past the scalar's last byte that is not a space.</param>
    /// <param name="keyStart">The byte offset of the key that names the scalar, or zero for none.</param>
    /// <param name="keyLength">The byte length of the key, or <c>-1</c> for none.</param>
    /// <remarks>
    /// Two forms settle without the resolver, exactly as the resolver settles them: a scalar that begins with a letter
    /// that begins no null or Boolean form is a string, since only a digit, a sign or a decimal point begins a number;
    /// and a run of at most 18 digits, which cannot overflow, is the decimal integer it spells, unless the schema reads
    /// it as octal. Every other scalar is resolved.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetSimpleScalar(ref YamlReaderRow row, ReadOnlySpan<byte> source, int start, int end, int keyStart, int keyLength)
    {
        int length = end - start;
        ref byte first = ref Unsafe.Add(ref MemoryMarshal.GetReference(source), start);
        uint letter = (uint)((first | 0x20) - 'a');
        if (letter <= 'z' - 'a' && ((_simpleNonStringLetters >> (int)letter) & 1) == 0)
        {
            row.SetPlainScalar(start, YamlValueKind.String, YamlReaderRow.PackTextSpan(start, length), 0, keyStart, keyLength);
            return;
        }

        if ((uint)(first - '0') <= 9 && length <= 18 && (first != (byte)'0' || length == 1 || _version != YamlSpecVersion.V1_1))
        {
            long value = 0;
            int i = 0;
            for (; i < length; i++)
            {
                uint digit = (uint)(Unsafe.Add(ref first, i) - '0');
                if (digit > 9)
                    break;

                value = (value * 10) + digit;
            }

            if (i == length)
            {
                row.SetPlainScalar(start, YamlValueKind.Integer, value, length, keyStart, keyLength);
                return;
            }
        }

        ResolveSimpleScalar(ref row, source, start, end, keyStart, keyLength);
    }

    /// <summary>
    /// Makes a row the plain scalar on one line that <see cref="NewPlainScalar" /> makes, through the resolver.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset of the scalar's first byte.</param>
    /// <param name="end">The byte offset just past the scalar's last byte that is not a space.</param>
    /// <param name="keyStart">The byte offset of the key that names the scalar, or zero for none.</param>
    /// <param name="keyLength">The byte length of the key, or <c>-1</c> for none.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ResolveSimpleScalar(ref YamlReaderRow row, ReadOnlySpan<byte> source, int start, int end, int keyStart, int keyLength)
    {
        YamlValueKind kind = YamlScalarResolver.Resolve(source.Slice(start, end - start), _version, out long bits);
        if (kind == YamlValueKind.String)
            row.SetPlainScalar(start, kind, YamlReaderRow.PackTextSpan(start, end - start), 0, keyStart, keyLength);
        else
            row.SetPlainScalar(start, kind, bits, end - start, keyStart, keyLength);
    }

    /// <summary>
    /// Pushes a container on the stack of open containers.
    /// </summary>
    /// <param name="frames">The stack.</param>
    /// <param name="depth">The number of open containers, incremented.</param>
    /// <param name="row">The container's row index.</param>
    /// <param name="indent">The column of the container's entries.</param>
    /// <param name="isMapping">Whether the container is a mapping.</param>
    /// <param name="keyTop">The height of the key stack, where a mapping's keys begin.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void OpenSimpleFrame(SimpleBlockFrame[] frames, ref int depth, int row, int indent, bool isMapping, int keyTop)
    {
        ref SimpleBlockFrame frame = ref frames[depth++];
        frame.Row = row;
        frame.Indent = indent;
        frame.FirstChild = -1;
        frame.LastChild = -1;
        frame.Count = 0;
        frame.KeyBase = keyTop;
        frame.Filter = 0;
        frame.Table = null;
        frame.IsMapping = isMapping;
    }

    /// <summary>
    /// Pops the innermost open container, writing its children to its row as <see cref="AppendChild" /> and
    /// <see cref="AddMappingChild" /> leave them, and marking a mapping of more keys than the general parse scans as
    /// indexed, as it marks it.
    /// </summary>
    /// <param name="rows">The row buffer.</param>
    /// <param name="frames">The stack of open containers.</param>
    /// <param name="depth">The number of open containers, decremented.</param>
    /// <returns>The height of the key stack once the container's keys are removed from it.</returns>
    private static int CloseSimpleFrame(YamlReaderRow[] rows, SimpleBlockFrame[] frames, ref int depth)
    {
        ref SimpleBlockFrame frame = ref frames[--depth];
        ref YamlReaderRow row = ref rows[frame.Row];
        row.FirstChild = frame.FirstChild;
        row.ScalarBits = ((long)frame.LastChild << 32) | (uint)frame.Count;
        if (frame.IsMapping && frame.Count > LinearKeyScanLimit)
            row.Flags |= YamlReaderRowFlags.KeyIndexed;

        frame.Table = null;
        return frame.KeyBase;
    }

    /// <summary>
    /// Lets go of the key tables of the containers still open when the reading declines a document.
    /// </summary>
    /// <param name="frames">The stack of open containers.</param>
    /// <param name="depth">The number of open containers.</param>
    private static void ReleaseSimpleFrames(SimpleBlockFrame[] frames, int depth)
    {
        for (int i = 0; i < depth; i++)
            frames[i].Table = null;
    }

    /// <summary>
    /// Appends a child to an open container's chain of children.
    /// </summary>
    /// <param name="rows">The row buffer.</param>
    /// <param name="frame">The container.</param>
    /// <param name="child">The child's row index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AppendSimpleChild(YamlReaderRow[] rows, ref SimpleBlockFrame frame, int child)
    {
        if (frame.Count == 0)
            frame.FirstChild = child;
        else
            rows[frame.LastChild].NextSibling = child;

        frame.LastChild = child;
        frame.Count++;
    }

    /// <summary>
    /// Adds a key to an open mapping unless the mapping already holds it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="frame">The mapping.</param>
    /// <param name="level">The mapping's index on the stack of open containers.</param>
    /// <param name="keyTop">The height of the key stack, incremented.</param>
    /// <param name="start">The byte offset of the key.</param>
    /// <param name="length">The byte length of the key.</param>
    /// <returns>
    /// <see langword="true" /> when the key was added; <see langword="false" /> when the mapping already holds it, or
    /// when the reading has compared more colliding keys than it allows.
    /// </returns>
    /// <remarks>
    /// Each key sets two bits of its mapping's filter, chosen by its hash, so that a key whose bits are not both set
    /// cannot be one the mapping holds, and only a key whose bits are is compared with the mapping's keys.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool AddSimpleKey(ReadOnlySpan<byte> source, ref SimpleBlockFrame frame, int level, ref int keyTop, int start, int length)
    {
        int hash = SimpleKeyHash(source, start, length);
        ulong bits = (1UL << hash) | (1UL << (hash >> 6));
        if ((frame.Table is not null || (frame.Filter & bits) == bits) && !IsNewSimpleKey(source, ref frame, keyTop, hash, start, length))
            return false;

        frame.Filter |= bits;
        SimpleBlockKey[] keys = _simpleKeys;
        if ((uint)keyTop >= (uint)keys.Length)
            keys = GrowSimpleKeys();

        ref SimpleBlockKey key = ref keys[keyTop];
        key.Hash = hash;
        key.Start = start;
        key.Length = length;
        keyTop++;
        if (frame.Table is not null || keyTop - frame.KeyBase > SimpleBlockScanLimit)
            HoldSimpleKey(ref frame, level, keyTop, hash);

        return true;
    }

    /// <summary>
    /// Holds the key just added to a mapping too large to scan in the mapping's key table, giving the mapping a table
    /// when it has none or has outgrown it.
    /// </summary>
    /// <param name="frame">The mapping.</param>
    /// <param name="level">The mapping's index on the stack of open containers.</param>
    /// <param name="keyTop">The height of the key stack, just above the key added.</param>
    /// <param name="hash">The hash of the key added.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HoldSimpleKey(ref SimpleBlockFrame frame, int level, int keyTop, int hash)
    {
        if (frame.Table is null || (keyTop - frame.KeyBase) * 2 > frame.Table.Length)
            BuildSimpleTable(ref frame, level, keyTop);
        else
            PlaceSimpleKey(frame.Table, hash, keyTop);
    }

    /// <summary>
    /// Determines whether a mapping does not yet hold a key, by scanning its keys or probing its table.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="frame">The mapping.</param>
    /// <param name="keyTop">The height of the key stack, above the mapping's last key.</param>
    /// <param name="hash">The key's hash.</param>
    /// <param name="start">The byte offset of the key.</param>
    /// <param name="length">The byte length of the key.</param>
    /// <returns>
    /// <see langword="true" /> when the mapping does not hold the key; <see langword="false" /> when it does, or when
    /// the reading has probed or compared more than it allows.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsNewSimpleKey(ReadOnlySpan<byte> source, ref SimpleBlockFrame frame, int keyTop, int hash, int start, int length)
    {
        SimpleBlockKey[] keys = _simpleKeys;
        if (frame.Table is null)
        {
            for (int i = frame.KeyBase; i < keyTop; i++)
            {
                ref SimpleBlockKey key = ref keys[i];
                if (key.Hash == hash && !IsDifferentSimpleKey(source, ref key, start, length))
                    return false;
            }

            return true;
        }

        int[] table = frame.Table;
        int mask = table.Length - 1;
        for (int slot = hash & mask; ; slot = (slot + 1) & mask)
        {
            int entry = table[slot];
            if (entry == 0)
                return true;

            ref SimpleBlockKey key = ref keys[entry - 1];
            if ((key.Hash == hash && !IsDifferentSimpleKey(source, ref key, start, length)) || --_simpleProbeBudget < 0)
                return false;
        }
    }

    /// <summary>
    /// Determines whether a key whose hash equals a held key's is a different key, counting the comparison against the
    /// reading's collision budget when it is.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="held">The held key.</param>
    /// <param name="start">The byte offset of the new key.</param>
    /// <param name="length">The byte length of the new key.</param>
    /// <returns>
    /// <see langword="true" /> when the keys differ and the budget allows the comparison; <see langword="false" /> when
    /// they are the same key, or the budget is spent.
    /// </returns>
    private bool IsDifferentSimpleKey(ReadOnlySpan<byte> source, ref SimpleBlockKey held, int start, int length)
    {
        if (held.Length == length && source.Slice(held.Start, length).SequenceEqual(source.Slice(start, length)))
            return false;

        return --_simpleCollisionBudget >= 0;
    }

    /// <summary>
    /// Holds a key in the first free slot of a key table from the one its hash selects.
    /// </summary>
    /// <param name="table">The key table, at most half full.</param>
    /// <param name="hash">The key's hash.</param>
    /// <param name="entry">One more than the key's index on the key stack.</param>
    private static void PlaceSimpleKey(int[] table, int hash, int entry)
    {
        int mask = table.Length - 1;
        int slot = hash & mask;
        while (table[slot] != 0)
            slot = (slot + 1) & mask;

        table[slot] = entry;
    }

    /// <summary>
    /// Gives a mapping a key table of at least four slots per key it holds, with its keys in it, replacing any table it
    /// has outgrown.
    /// </summary>
    /// <param name="frame">The mapping.</param>
    /// <param name="level">The mapping's index on the stack of open containers.</param>
    /// <param name="keyTop">The height of the key stack, above the mapping's last key.</param>
    private void BuildSimpleTable(ref SimpleBlockFrame frame, int level, int keyTop)
    {
        int held = keyTop - frame.KeyBase;
        int size = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(held * 4, 128));
        int[]?[] tables = _simpleTables ??= new int[YamlLimits.AbsoluteMaxDepth][];
        int[]? table = tables[level];

        // The table kept for the depth serves when it is large enough and not so large that clearing it costs more
        // than the mapping is worth; otherwise a table of the size needed is made, and kept unless it is very large.
        if (table is null || table.Length < size || table.Length > size * 16)
        {
            table = new int[size];
            if (size <= SimpleBlockReusableTableLength)
                tables[level] = table;
        }
        else
        {
            Array.Clear(table);
        }

        SimpleBlockKey[] keys = _simpleKeys;
        for (int i = frame.KeyBase; i < keyTop; i++)
            PlaceSimpleKey(table, keys[i].Hash, i + 1);

        frame.Table = table;
    }

    /// <summary>
    /// Doubles the key stack.
    /// </summary>
    /// <returns>The larger key stack.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private SimpleBlockKey[] GrowSimpleKeys()
    {
        var larger = new SimpleBlockKey[Math.Max(_simpleKeys.Length * 2, 64)];
        _simpleKeys.CopyTo(larger, 0);
        _simpleKeys = larger;
        return larger;
    }

    /// <summary>
    /// Computes the hash of a key's bytes.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="start">The byte offset of the key.</param>
    /// <param name="length">The byte length of the key.</param>
    /// <returns>The hash.</returns>
    /// <remarks>
    /// Every byte of the key contributes, eight at a time, and the hash is the high half of the last product, which
    /// every bit of the key reaches, so that keys that differ anywhere rarely share a hash. The hash is not seeded: the
    /// reading bounds the comparisons that keys written to collide can cost it, and declines a document that exceeds
    /// them.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SimpleKeyHash(ReadOnlySpan<byte> source, int start, int length)
    {
        const ulong Multiplier = 0x9E3779B97F4A7C15UL;
        ulong hash = (ulong)length;
        int i = 0;
        for (; length - i > 8; i += 8)
            hash = (hash ^ BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(start + i))) * Multiplier;

        // The last one to eight bytes, read as eight when the source holds them and masked to the key's.
        int rest = length - i;
        int at = start + i;
        ulong last;
        if (source.Length - at >= 8)
        {
            last = BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(at)) & (ulong.MaxValue >> ((8 - rest) * 8));
        }
        else
        {
            last = 0;
            for (int j = 0; j < rest; j++)
                last |= (ulong)source[at + j] << (j * 8);
        }

        return (int)(((hash ^ last) * Multiplier) >> 32);
    }
}
