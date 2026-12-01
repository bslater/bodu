// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlock.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Reads a document written in the simple block form, the form a serializer writes and most data documents take, in one
/// pass over its lines, producing exactly the rows the general parse produces for it.
/// </summary>
/// <remarks>
/// <para>
/// A document is in the simple block form when it holds only printable ASCII characters and line breaks, each a line
/// feed or a carriage return and line feed, and each of its lines is blank, a comment, or one of: <c>key: value</c> or
/// <c>key:</c> in a block mapping, <c>- value</c> or <c>-</c> in a block sequence, or <c>- key: value</c> or
/// <c>- key:</c>, which begins a mapping as an item of a sequence, each of which a comment may follow. Every key and
/// value is a scalar on its line, or a value an empty flow collection, <c>[]</c> or <c>{}</c>. A plain key begins with
/// an ASCII letter, digit or underscore and holds no colon or number sign; a plain value begins as
/// <see cref="IsPlainValueStart(int)" /> requires and holds no colon before a space, and, as a sequence item, no colon
/// before a space or the end of its line; a quoted key or value closes on its line, with escapes the general parse's
/// decoding accepts; a number sign after a space begins a comment, which ends the line's content as it ends a plain
/// scalar. A container nests by indentation as the general parse nests it, no deeper than the maximum depth, and no
/// mapping repeats a key. A document start marker alone on its line may come before the root, and the document ends at
/// the end of the input or at a line that begins with a document marker, as the general parse ends the first document
/// of a stream.
/// </para>
/// <para>
/// The reading is a recursive descent over lines, as the general parse is over bytes: <see cref="ReadSimpleMapping" />
/// and <see cref="ReadSimpleSequence" /> each read their entries or items at their column, descend into the container a
/// line nested under an entry or item begins, and leave the line that ends them, already read, to their parent. Each
/// line is read once, by <see cref="ReadSimpleContentLine" />.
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

    /// <summary>The letters, as offsets from <c>a</c> in either case, that begin a null or Boolean form of the YAML 1.2 core schema: <c>f</c>, <c>n</c> and <c>t</c>.</summary>
    private const uint SimpleNonStringLetters12 = (1u << ('f' - 'a')) | (1u << ('n' - 'a')) | (1u << ('t' - 'a'));

    /// <summary>The letters, as offsets from <c>a</c> in either case, that begin a null or Boolean form of the YAML 1.1 schema: those of the core schema and <c>o</c> and <c>y</c>.</summary>
    private const uint SimpleNonStringLetters11 = SimpleNonStringLetters12 | (1u << ('o' - 'a')) | (1u << ('y' - 'a'));

    /// <summary>The keys of the open mappings, each mapping's above its parent's, reused by each document.</summary>
    private SimpleBlockKey[] _simpleKeys = [];

    /// <summary>The key table kept for each depth, reused by the next mapping too large to scan at that depth; <see langword="null" /> until one is needed.</summary>
    private int[]?[]? _simpleTables;

    /// <summary>The row buffer of the document being read in the simple block form.</summary>
    private YamlReaderRow[] _simpleRows = [];

    /// <summary>The number of rows of the document being read in the simple block form.</summary>
    private int _simpleRowCount;

    /// <summary>The height of the key stack.</summary>
    private int _simpleKeyTop;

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
    /// form, with the store's rows and decoded text emptied and the cursor where <see cref="Begin" /> left it.
    /// </returns>
    /// <exception cref="YamlFormatException">
    /// The composition of a document read in the simple block form fails, as it fails for the general parse.
    /// </exception>
    private bool TryParseSimpleBlock()
    {
        int length = _length;
        ReadOnlySpan<byte> source = _source.AsSpan(0, length);
        int shape = length == 0 ? SimpleSourceDeclined : ClassifySimpleBlockSource(source);
        if (shape == SimpleSourceDeclined)
            return false;

        int textLength = _store.TextLength;
        _simpleCollisionBudget = SimpleBlockCollisionLimit;
        _simpleProbeBudget = length + 1024;
        _simpleNonStringLetters = _version == YamlSpecVersion.V1_1 ? SimpleNonStringLetters11 : SimpleNonStringLetters12;
        _simpleRows = _store.Rows;
        _simpleRowCount = 0;
        _simpleKeyTop = 0;
        bool read = ScanSimpleBlock(source, shape == SimpleSourceCarriageReturns);
        _simpleRows = [];
        if (!read)
        {
            // The quoted scalars read before the document was declined moved the cursor and decoded text, which the
            // general parse, reading the document from its start, must find as Begin left them.
            _store.ClearRows();
            _store.TextLength = textLength;
            _pos = 0;
            _line = 0;
            _lineStart = 0;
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
    /// Reads a document whose bytes are all printable ASCII characters and line breaks into the store's rows, as the
    /// general parse would, unless a line is not in the simple block form.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="carriageReturns">Whether the document holds a carriage return, each before a line feed.</param>
    /// <returns>
    /// <see langword="true" /> when the document was read, with the store's row count set; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The root is the mapping or sequence the first line that is not blank begins, at that line's column, after a
    /// document start marker alone on its line, if one comes first, as <see cref="SkipDirectivesAndDocumentStart" />
    /// consumes it. The root ends only at the end of the input or at a line that begins with a document marker, where
    /// <see cref="ParseDocument" /> ends the first document of a stream: any other line after it, at any column, is
    /// content after the document, which the general parse rejects. An empty document is left to the general parse,
    /// which reads it as a null.
    /// </remarks>
    private bool ScanSimpleBlock(ReadOnlySpan<byte> source, bool carriageReturns)
    {
        SimpleBlockLine line = default;
        line.CarriageReturns = carriageReturns;
        ReadSimpleContentLine(source, 0, ref line);
        if (line.Kind == SimpleLineEnd && line.Start < source.Length)
        {
            // The first line that is not blank begins with a document marker, which begins the document when it is a
            // start marker alone on its line; the document's lines then follow it.
            int lineBreak = source[line.Start..].IndexOf((byte)'\n');
            if (lineBreak < 0 || !IsSimpleDocumentStart(source, line.Start))
                return false;

            ReadSimpleContentLine(source, line.Start + lineBreak + 1, ref line);
        }

        bool read = line.Kind switch
        {
            SimpleLineEntry => ReadSimpleMapping(source, ref line, 1, SimpleNoKey),
            SimpleLineItem => ReadSimpleSequence(source, ref line, 1, SimpleNoKey),
            _ => false,
        };

        if (!read || line.Kind != SimpleLineEnd)
            return false;

        _store.SetRowCount(_simpleRowCount);
        return true;
    }

    /// <summary>
    /// Reads the line at a byte offset and the lines after it until one is not blank, or the input ends.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="pos">The byte offset at which a line begins, at most the source length.</param>
    /// <param name="line">
    /// The first line that is not blank, filled in, which is the end of the document when it begins with a document
    /// marker that ends it; or, when only blank lines remain, the end of the document at the end of the input.
    /// </param>
    /// <remarks>
    /// The end of the document starts where the general parse's cursor stands when it finds the document ended: at the
    /// marker, or at the end of the input.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ReadSimpleContentLine(ReadOnlySpan<byte> source, int pos, ref SimpleBlockLine line)
    {
        int windowLimit = source.Length - SimpleBlockWindow;
        while (true)
        {
            if (pos > windowLimit || !ReadSimpleWindowLine(source, pos, ref line))
                ReadSimpleLine(source, pos, ref line);

            if (line.Kind != SimpleLineBlank)
                return;

            if (line.End == source.Length)
            {
                line.Kind = SimpleLineEnd;
                line.Start = source.Length;
                return;
            }

            pos = line.End + 1;
        }
    }

    /// <summary>
    /// Reads a block mapping, as <see cref="ParseBlockMapping" /> reads it: its entries at its column, each with a
    /// scalar on its line, or a value on the lines after it, which is the container a more indented line begins, a
    /// sequence that begins at the key's own column, or null.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="line">
    /// The line of the mapping's first entry, an entry or an item whose content is an entry; when the method returns
    /// <see langword="true" />, the first line after the mapping that is not blank, or the end of the document.
    /// </param>
    /// <param name="depth">The mapping's nesting depth, the root's being one.</param>
    /// <param name="key">The key that names the mapping, or <see cref="SimpleNoKey" /> for none.</param>
    /// <returns>
    /// <see langword="true" /> when the mapping was read; <see langword="false" /> when it, or a node in it, is not in
    /// the simple block form.
    /// </returns>
    private bool ReadSimpleMapping(ReadOnlySpan<byte> source, ref SimpleBlockLine line, int depth, YamlText key)
    {
        if (depth > _maxDepth)
            return false;

        int indent = line.KeyStart - line.LineStart;
        int row = NewSimpleRow();
        _simpleRows[row].SetContainer(YamlReaderNodeKind.Mapping, line.KeyStart, key.Start, key.Length);
        MarkSimpleKeyDecoded(ref _simpleRows[row], key);
        SimpleBlockFrame frame = default;
        frame.FirstChild = -1;
        frame.LastChild = -1;
        frame.KeyBase = _simpleKeyTop;
        while (true)
        {
            // The line is an entry at the mapping's column; its key is new to the mapping.
            YamlText entryKey;
            if ((line.Flags & SimpleLineQuotedKey) == 0)
            {
                entryKey = new YamlText(line.KeyStart, line.KeyEnd - line.KeyStart, decoded: false);
                if (!AddSimpleKey(source, source, ref frame, depth - 1, entryKey.Start, entryKey.Length, decoded: false))
                    return false;
            }
            else if (!AddSimpleQuotedKey(source, ref frame, depth - 1, line.KeyStart, out entryKey))
            {
                return false;
            }

            bool pending = line.ValueStart == line.End;
            if (!pending)
            {
                if ((line.Flags & SimpleLineSpecialValue) == 0)
                {
                    int entry = NewSimpleRow();
                    SetSimpleScalar(ref _simpleRows[entry], source, line.ValueStart, line.ValueEnd, entryKey.Start, entryKey.Length);
                    MarkSimpleKeyDecoded(ref _simpleRows[entry], entryKey);
                    AppendSimpleChild(ref frame, entry);
                }
                else if (!AddSimpleSpecialValue(source, ref frame, line.ValueStart, depth, entryKey))
                {
                    return false;
                }
            }

            ReadSimpleContentLine(source, line.End == source.Length ? line.End : line.End + 1, ref line);
            if (pending && !ReadSimpleValue(source, ref line, ref frame, indent, depth, entryKey, sequenceAtColumn: true))
                return false;

            // The next line is the mapping's next entry, at its column, or ends it, at a lesser one.
            if (line.Kind == SimpleLineEnd)
                break;

            int column = line.Start - line.LineStart;
            if (column < indent)
                break;

            if (column > indent || line.Kind != SimpleLineEntry)
                return false;
        }

        CloseSimpleContainer(ref frame, row, isMapping: true);
        return true;
    }

    /// <summary>
    /// Reads a block sequence, as <see cref="ParseBlockSequence" /> reads it: its items at its column, each a scalar on
    /// the dash's line, a mapping that begins on that line, or a node on the lines after it, which is the container a
    /// more indented line begins, or null.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="line">
    /// The line of the sequence's first item; when the method returns <see langword="true" />, the first line after the
    /// sequence that is not blank, or the end of the document.
    /// </param>
    /// <param name="depth">The sequence's nesting depth, the root's being one.</param>
    /// <param name="key">The key that names the sequence, or <see cref="SimpleNoKey" /> for none.</param>
    /// <returns>
    /// <see langword="true" /> when the sequence was read; <see langword="false" /> when it, or a node in it, is not in
    /// the simple block form.
    /// </returns>
    private bool ReadSimpleSequence(ReadOnlySpan<byte> source, ref SimpleBlockLine line, int depth, YamlText key)
    {
        if (depth > _maxDepth)
            return false;

        int indent = line.Start - line.LineStart;
        int row = NewSimpleRow();
        _simpleRows[row].SetContainer(YamlReaderNodeKind.Sequence, line.Start, key.Start, key.Length);
        MarkSimpleKeyDecoded(ref _simpleRows[row], key);
        SimpleBlockFrame frame = default;
        frame.FirstChild = -1;
        frame.LastChild = -1;
        frame.KeyBase = _simpleKeyTop;
        while (true)
        {
            // The line is an item at the sequence's column.
            if ((line.Flags & SimpleLineMappingItem) != 0)
            {
                int map = _simpleRowCount;
                if (!ReadSimpleMapping(source, ref line, depth + 1, SimpleNoKey))
                    return false;

                AppendSimpleChild(ref frame, map);
            }
            else
            {
                bool pending = line.ValueStart == line.End;
                if (!pending)
                {
                    if ((line.Flags & SimpleLineSpecialValue) == 0)
                    {
                        int item = NewSimpleRow();
                        SetSimpleScalar(ref _simpleRows[item], source, line.ValueStart, line.ValueEnd, 0, -1);
                        AppendSimpleChild(ref frame, item);
                    }
                    else if (!AddSimpleSpecialValue(source, ref frame, line.ValueStart, depth, SimpleNoKey))
                    {
                        return false;
                    }
                }

                ReadSimpleContentLine(source, line.End == source.Length ? line.End : line.End + 1, ref line);
                if (pending && !ReadSimpleValue(source, ref line, ref frame, indent, depth, SimpleNoKey, sequenceAtColumn: false))
                    return false;
            }

            // The next line is the sequence's next item, at its column, or ends it: an entry at its column, which the
            // parent mapping reads when the sequence is the value of the parent's key at the key's column, or any line at
            // a lesser one.
            if (line.Kind == SimpleLineEnd)
                break;

            int column = line.Start - line.LineStart;
            if (column > indent)
                return false;

            if (column < indent || line.Kind != SimpleLineItem)
                break;
        }

        CloseSimpleContainer(ref frame, row, isMapping: false);
        return true;
    }

    /// <summary>
    /// Reads the value of an entry or item whose line holds nothing after its value indicator or dash: the container
    /// the next line begins when that line is indented further, or, for an entry, a sequence that begins at the key's
    /// column (YAML 1.2.2 example 8.22); otherwise null, at the next line's first byte or the end of the document, as
    /// <see cref="ParseMappingValue" /> and the item loop of <see cref="ParseBlockSequenceCore" /> read it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="line">
    /// The first line after the entry or item that is not blank, or the end of the document; when the method returns
    /// <see langword="true" />, the first such line after the value.
    /// </param>
    /// <param name="frame">The container that holds the entry or item.</param>
    /// <param name="indent">The column of the container's entries or items.</param>
    /// <param name="depth">The container's nesting depth.</param>
    /// <param name="key">The entry's key, or <see cref="SimpleNoKey" /> for an item.</param>
    /// <param name="sequenceAtColumn">
    /// Whether a sequence at the container's own column is the value, as it is an entry's.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the value was read; <see langword="false" /> when it is not in the simple block
    /// form.
    /// </returns>
    private bool ReadSimpleValue(
        ReadOnlySpan<byte> source,
        ref SimpleBlockLine line,
        ref SimpleBlockFrame frame,
        int indent,
        int depth,
        YamlText key,
        bool sequenceAtColumn)
    {
        int column = line.Start - line.LineStart;
        if (line.Kind != SimpleLineEnd && (column > indent || (sequenceAtColumn && column == indent && line.Kind == SimpleLineItem)))
        {
            int container = _simpleRowCount;
            bool read = line.Kind switch
            {
                SimpleLineItem => ReadSimpleSequence(source, ref line, depth + 1, key),
                SimpleLineEntry => ReadSimpleMapping(source, ref line, depth + 1, key),
                _ => false,
            };

            if (read)
                AppendSimpleChild(ref frame, container);

            return read;
        }

        // The null stands where the general parse's cursor stands: at the next line's first byte, at a document marker,
        // or at the end of the input.
        int value = NewSimpleRow();
        _simpleRows[value].SetPlainScalar(line.Start, YamlValueKind.Null, 0, 0, key.Start, key.Length);
        MarkSimpleKeyDecoded(ref _simpleRows[value], key);
        AppendSimpleChild(ref frame, value);
        return true;
    }

    /// <summary>
    /// Gets the key a root or a sequence item has, which is none.
    /// </summary>
    /// <value>A key of length <c>-1</c>, at offset zero, as a row that no key names holds it.</value>
    private static YamlText SimpleNoKey => new(0, -1, decoded: false);

    /// <summary>
    /// Marks a row whose key the reading decoded as the general parse's <see cref="YamlReaderRow.SetKey" /> marks it.
    /// </summary>
    /// <param name="row">The row, whose key fields are written.</param>
    /// <param name="key">The key that names the row.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MarkSimpleKeyDecoded(ref YamlReaderRow row, YamlText key)
    {
        if (key.Decoded)
            row.Flags |= YamlReaderRowFlags.KeyDecoded;
    }

    /// <summary>
    /// Adds a row to the row buffer, growing it when it is full.
    /// </summary>
    /// <returns>The new row's index; the row itself is left for the caller to write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int NewSimpleRow()
    {
        int index = _simpleRowCount;
        if (index == _simpleRows.Length)
            _simpleRows = _store.GrowRowBuffer(index);

        _simpleRowCount = index + 1;
        return index;
    }

    /// <summary>
    /// Writes a closed container's children to its row as <see cref="AppendChild" /> and <see cref="AddMappingChild" />
    /// leave them, marks a mapping of more keys than the general parse scans as indexed, as it marks it, and removes a
    /// mapping's keys from the key stack.
    /// </summary>
    /// <param name="frame">The container's children.</param>
    /// <param name="row">The container's row index.</param>
    /// <param name="isMapping">Whether the container is a mapping.</param>
    private void CloseSimpleContainer(ref SimpleBlockFrame frame, int row, bool isMapping)
    {
        ref YamlReaderRow container = ref _simpleRows[row];
        container.FirstChild = frame.FirstChild;
        container.ScalarBits = ((long)frame.LastChild << 32) | (uint)frame.Count;
        if (isMapping && frame.Count > LinearKeyScanLimit)
            container.Flags |= YamlReaderRowFlags.KeyIndexed;

        _simpleKeyTop = frame.KeyBase;
    }

    /// <summary>
    /// Appends a child to an open container's chain of children.
    /// </summary>
    /// <param name="frame">The container's children.</param>
    /// <param name="child">The child's row index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AppendSimpleChild(ref SimpleBlockFrame frame, int child)
    {
        if (frame.Count == 0)
            frame.FirstChild = child;
        else
            _simpleRows[frame.LastChild].NextSibling = child;

        frame.LastChild = child;
        frame.Count++;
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
    /// it as octal, read eight bytes at once when it has at most eight and eight bytes remain in the source. Every
    /// other scalar is resolved.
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
            if (length <= sizeof(ulong) && source.Length - start >= sizeof(ulong))
            {
                if (TryReadSimpleDigits(BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(start)), length, out long digits))
                    row.SetPlainScalar(start, YamlValueKind.Integer, digits, length, keyStart, keyLength);
                else
                    ResolveSimpleScalar(ref row, source, start, end, keyStart, keyLength);

                return;
            }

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
    /// Reads the decimal integer that the first bytes of eight spell, when each of them is a digit, eight bytes at
    /// once.
    /// </summary>
    /// <param name="bytes">The eight bytes from the scalar's first, as a little-endian integer.</param>
    /// <param name="length">The number of the scalar's own bytes among them, from one to eight.</param>
    /// <param name="value">When the method returns <see langword="true" />, the integer the digits spell.</param>
    /// <returns>
    /// <see langword="true" /> when each of the scalar's bytes is a digit; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The scalar's bytes are moved to the high end, below which zero bytes stand for leading zero digits. A byte is a
    /// digit when its high nibble is three and its low nibble plus six stays below sixteen, tests that no carry crosses
    /// from one byte to the next. The digits are then combined in pairs, fours and eights, each step multiplying the
    /// higher-order half of each group by a power of ten and adding the lower.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryReadSimpleDigits(ulong bytes, int length, out long value)
    {
        int pad = (sizeof(ulong) - length) * 8;
        ulong own = bytes << pad;
        ulong notDigits = ((own & 0xF0F0F0F0F0F0F0F0UL) ^ 0x3030303030303030UL)
            | (((own & 0x0F0F0F0F0F0F0F0FUL) + 0x0606060606060606UL) & 0xF0F0F0F0F0F0F0F0UL);
        if ((notDigits & (ulong.MaxValue << pad)) != 0)
        {
            value = 0;
            return false;
        }

        ulong digits = ((own & 0x0F0F0F0F0F0F0F0FUL) * 2561) >> 8;
        digits = ((digits & 0x00FF00FF00FF00FFUL) * 6553601) >> 16;
        value = (long)(((digits & 0x0000FFFF0000FFFFUL) * 42949672960001UL) >> 32);
        return true;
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
    /// Adds a key to an open mapping unless the mapping already holds it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="text">The buffer that holds the key's text: the source, or the store's decoded text.</param>
    /// <param name="frame">The mapping.</param>
    /// <param name="level">The mapping's nesting depth less one.</param>
    /// <param name="start">The byte offset of the key's text in its buffer.</param>
    /// <param name="length">The byte length of the key's text.</param>
    /// <param name="decoded">Whether the key's text lies in the store's decoded text.</param>
    /// <returns>
    /// <see langword="true" /> when the key was added; <see langword="false" /> when the mapping already holds it, or
    /// when the reading has compared more colliding keys than it allows.
    /// </returns>
    /// <remarks>
    /// Each key sets two bits of its mapping's filter, chosen by its hash, so that a key whose bits are not both set
    /// cannot be one the mapping holds, and only a key whose bits are is compared with the mapping's keys. Keys are
    /// compared by their text, wherever it lies, as the general parse compares them.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool AddSimpleKey(ReadOnlySpan<byte> source, ReadOnlySpan<byte> text, ref SimpleBlockFrame frame, int level, int start, int length, bool decoded)
    {
        int hash = SimpleKeyHash(text, start, length);
        ulong bits = (1UL << hash) | (1UL << (hash >> 6));
        int keyTop = _simpleKeyTop;
        if ((frame.Table is not null || (frame.Filter & bits) == bits) && !IsNewSimpleKey(source, ref frame, keyTop, hash, text.Slice(start, length)))
            return false;

        frame.Filter |= bits;
        SimpleBlockKey[] keys = _simpleKeys;
        if ((uint)keyTop >= (uint)keys.Length)
            keys = GrowSimpleKeys();

        ref SimpleBlockKey key = ref keys[keyTop];
        key.Hash = hash;
        key.Start = start;
        key.Length = length;
        key.Decoded = decoded;
        _simpleKeyTop = ++keyTop;
        if (frame.Table is not null || keyTop - frame.KeyBase > SimpleBlockScanLimit)
            HoldSimpleKey(ref frame, level, keyTop, hash);

        return true;
    }

    /// <summary>
    /// Holds the key just added to a mapping too large to scan in the mapping's key table, giving the mapping a table
    /// when it has none or has outgrown it.
    /// </summary>
    /// <param name="frame">The mapping.</param>
    /// <param name="level">The mapping's nesting depth less one.</param>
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
    /// <param name="key">The key's text.</param>
    /// <returns>
    /// <see langword="true" /> when the mapping does not hold the key; <see langword="false" /> when it does, or when
    /// the reading has probed or compared more than it allows.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsNewSimpleKey(ReadOnlySpan<byte> source, ref SimpleBlockFrame frame, int keyTop, int hash, ReadOnlySpan<byte> key)
    {
        SimpleBlockKey[] keys = _simpleKeys;
        if (frame.Table is null)
        {
            for (int i = frame.KeyBase; i < keyTop; i++)
            {
                ref SimpleBlockKey held = ref keys[i];
                if (held.Hash == hash && !IsDifferentSimpleKey(source, ref held, key))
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

            ref SimpleBlockKey held = ref keys[entry - 1];
            if ((held.Hash == hash && !IsDifferentSimpleKey(source, ref held, key)) || --_simpleProbeBudget < 0)
                return false;
        }
    }

    /// <summary>
    /// Determines whether a key whose hash equals a held key's is a different key, counting the comparison against the
    /// reading's collision budget when it is.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="held">The held key.</param>
    /// <param name="key">The new key's text.</param>
    /// <returns>
    /// <see langword="true" /> when the keys differ and the budget allows the comparison; <see langword="false" /> when
    /// they are the same key, or the budget is spent.
    /// </returns>
    private bool IsDifferentSimpleKey(ReadOnlySpan<byte> source, ref SimpleBlockKey held, ReadOnlySpan<byte> key)
    {
        ReadOnlySpan<byte> heldText = held.Decoded ? _store.TextBuffer.AsSpan(held.Start, held.Length) : source.Slice(held.Start, held.Length);
        if (heldText.SequenceEqual(key))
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
    /// <param name="level">The mapping's nesting depth less one.</param>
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
    /// <param name="source">The buffer that holds the key's text.</param>
    /// <param name="start">The byte offset of the key.</param>
    /// <param name="length">The byte length of the key, which may be zero for a quoted key.</param>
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

        // The last zero to eight bytes, read as eight when the buffer holds them and masked to the key's. The mask is
        // shifted in two halves, since a shift of a 64-bit value by 64 shifts it by none, and an empty key's mask must
        // keep no byte.
        int rest = length - i;
        int at = start + i;
        ulong last;
        if (source.Length - at >= 8)
        {
            int clear = (8 - rest) * 4;
            last = BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(at)) & ((ulong.MaxValue >> clear) >> clear);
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
