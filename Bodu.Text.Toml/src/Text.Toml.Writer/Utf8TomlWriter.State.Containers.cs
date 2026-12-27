// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.Containers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    private sealed partial class State
    {
        /// <summary>
        /// Gets a value indicating whether a key awaits its value in the innermost open table of a rendered document.
        /// </summary>
        /// <value><see langword="true" /> while a key is pending.</value>
        private bool HasPendingKey => _pendingKey is not null || _pendingIndex >= 0;

        /// <summary>
        /// Hands the innermost open table the keys its object converter writes to it, so each is written from its
        /// encoding.
        /// </summary>
        /// <param name="keys">The keys, in the order the converter writes them.</param>
        /// <remarks>
        /// The converter calls this as soon as it has opened the table. A table that is not rendered, or that already
        /// has keys, keeps checking and encoding each key it is given.
        /// </remarks>
        internal void UseKeys(TomlPropertyKeys keys)
        {
            int depth = _depth;
            if (depth == 0)
                return;

            ref Level table = ref _levels[depth - 1];
            if (table.Kind is LevelKind.Table or LevelKind.InlineTable && table.Keys is null && table.KeyCount == 0)
                table.Keys = keys;
        }

        /// <summary>
        /// Writes the name of the table key whose value follows, in a rendered document.
        /// </summary>
        /// <param name="name">The key text, not <see langword="null" />.</param>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, the innermost open container is not a table, another property
        /// name is already pending, or <paramref name="name" /> has already been written to the current table.
        /// </exception>
        /// <remarks>
        /// The checks are those of the buffered writer, in its order. A key taken from the table's own
        /// <see cref="TomlPropertyKeys" /> is known to be free of unpaired surrogates, and to differ from the other
        /// keys taken from them, so while every key of the table was taken from them it is written without either
        /// check.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void PropertyName(string name)
        {
            int depth = _depth;
            if (depth > 0)
            {
                ref Level table = ref _levels[depth - 1];
                if (table.Keys is { } keys && !table.Untrusted && !HasPendingKey)
                {
                    int index = FindKey(ref table, keys, name);
                    if (index >= 0)
                    {
                        // Only a table holds keys, and the document is not complete while one is open, so every check
                        // passes.
                        AddTrustedKey(ref table, index);
                        _pendingIndex = index;
                        return;
                    }
                }
            }

            PropertyNameChecked(name);
        }

        /// <summary>
        /// Writes the name of the table key whose value follows, in a rendered document, for a key its dictionary
        /// converter knows differs from every other key it writes to the table.
        /// </summary>
        /// <param name="name">The key text, not <see langword="null" />.</param>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, the innermost open container is not a table, another property
        /// name is already pending, or <paramref name="name" /> has already been written to the current table.
        /// </exception>
        /// <remarks>
        /// <para>
        /// The key is written as <see cref="PropertyName" /> writes it, with the same checks in the same order, except
        /// that while every key of the table came through here it is not compared with them: they are the distinct keys
        /// of one dictionary. A table holding a key from anywhere else, which <see cref="PropertyNameChecked" /> marks
        /// untrusted, has every key checked against all its keys, these included, as before.
        /// </para>
        /// <para>
        /// A key written here leaves the table trusted, where <see cref="PropertyNameChecked" /> would have marked it
        /// untrusted; a dictionary's table holds no keys of its own converter, so only the check this method skips
        /// reads the mark.
        /// </para>
        /// </remarks>
        internal void DistinctPropertyName(string name)
        {
            int depth = _depth;
            if (depth > 0)
            {
                // A table is open, so the document is not complete; when it holds only this dictionary's keys and none is
                // pending, every check but the surrogate check passes and the duplicate check cannot fail.
                ref Level table = ref _levels[depth - 1];
                if (table.Kind is LevelKind.Table or LevelKind.InlineTable && table.Keys is null && !table.Untrusted && !HasPendingKey)
                {
                    bool bare = TomlTextEncoder.IsBareKey(name);
                    if (!bare && TomlTextEncoder.HasUnpairedSurrogate(name))
                        ThrowUnpairedSurrogate(nameof(name));

                    AddKey(ref table, depth - 1, name);
                    _pendingKey = name;
                    _pendingBare = bare;
                    return;
                }
            }

            PropertyNameChecked(name);
        }

        /// <summary>
        /// Writes the start of a table in a rendered document.
        /// </summary>
        /// <exception cref="TomlSerializationException">
        /// Thrown when opening the table would exceed the effective maximum nesting depth.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, or when the enclosing container is a table with no pending
        /// property name.
        /// </exception>
        internal void StartTable()
        {
            if (IsComplete)
                ThrowDocumentComplete();

            int depth = _depth;
            if (depth > 0)
                ThrowIfValueNeedsPropertyName(ref _levels[depth - 1]);

            if (depth >= MaxDepth)
                ThrowMaxDepthExceeded(MaxDepth);

            EnsureLevelCapacity();
            if (depth == 0)
            {
                // The root opens before any key or segment is written, so its restore points are those of an empty
                // document.
                if (_comments.Length > 0)
                    WriteTopComments();

                _ = ref PushLevel(LevelKind.Table, 0);
                return;
            }

            ref Level parent = ref _levels[depth - 1];
            switch (parent.Kind)
            {
                case LevelKind.Table:
                    OpenSection(ref parent);
                    break;

                case LevelKind.InlineMember:
                    OpenInlineMember(ref parent, LevelKind.InlineTable);
                    break;

                case LevelKind.InlineTable:
                {
                    TomlWriterBuffer target = parent.Late ? _late : _document;
                    BeginInlineEntry(ref parent, target);
                    target.Append((byte)'{');
                    PushInline(LevelKind.InlineTable, parent.Late);
                    break;
                }

                case LevelKind.InlineArray:
                {
                    TomlWriterBuffer target = parent.Late ? _late : _document;
                    BeginInlineElement(ref parent, target);
                    target.Append((byte)'{');
                    PushInline(LevelKind.InlineTable, parent.Late);
                    break;
                }

                case LevelKind.TableArray:
                    OpenArrayElement(ref parent, depth);
                    break;

                case LevelKind.PendingArray:
                    // A table first makes the array's layout depend on the elements still to come, so the array and
                    // everything in it is buffered and rendered once it closes.
                    BufferMemberArray(ref parent, depth - 1);
                    PushBuffered(new TableFrame());
                    break;

                default:
                    PushBuffered(new TableFrame());
                    break;
            }
        }

        /// <summary>
        /// Writes the start of an array in a rendered document.
        /// </summary>
        /// <param name="tablesOnly">
        /// Whether the array's converter guarantees that every element it writes is a table, which lets an array
        /// written under a table's key be written as a run of <c>[[header]]</c> sections as its elements arrive.
        /// </param>
        /// <exception cref="TomlSerializationException">
        /// Thrown when opening the array would exceed the effective maximum nesting depth.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the array would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void StartArray(bool tablesOnly)
        {
            if (IsComplete)
                ThrowDocumentComplete();

            int depth = _depth;
            if (depth == 0)
                ThrowRootMustBeTable();

            ThrowIfValueNeedsPropertyName(ref _levels[depth - 1]);
            if (depth >= MaxDepth)
                ThrowMaxDepthExceeded(MaxDepth);

            EnsureLevelCapacity();
            ref Level parent = ref _levels[depth - 1];
            switch (parent.Kind)
            {
                case LevelKind.Table:
                    OpenMemberArray(ref parent, tablesOnly ? LevelKind.TableArray : LevelKind.PendingArray);
                    break;

                case LevelKind.InlineMember:
                    OpenInlineMember(ref parent, LevelKind.InlineArray);
                    break;

                case LevelKind.InlineTable:
                {
                    TomlWriterBuffer target = parent.Late ? _late : _document;
                    BeginInlineEntry(ref parent, target);
                    target.Append((byte)'[');
                    PushInline(LevelKind.InlineArray, parent.Late);
                    break;
                }

                case LevelKind.InlineArray:
                {
                    TomlWriterBuffer target = parent.Late ? _late : _document;
                    BeginInlineElement(ref parent, target);
                    target.Append((byte)'[');
                    PushInline(LevelKind.InlineArray, parent.Late);
                    break;
                }

                case LevelKind.TableArray when parent.Count == 0 && _pendingComments is not null:
                    // The array holds a comment and turns out not to be an array of tables.
                    BufferMemberArray(ref parent, depth - 1);
                    PushBuffered(new ArrayFrame());
                    break;

                case LevelKind.PendingArray:
                case LevelKind.TableArray when parent.Count == 0:
                {
                    TomlWriterBuffer target = BeginInlineArrayLine(ref parent, depth);
                    parent.Count = 1;
                    target.Append((byte)'[');
                    PushInline(LevelKind.InlineArray, parent.Late);
                    break;
                }

                case LevelKind.TableArray:
                    // The array's converter writes only tables into it.
                    throw new InvalidOperationException();

                default:
                    PushBuffered(new ArrayFrame());
                    break;
            }
        }

        /// <summary>
        /// Writes the end of the current table in a rendered document.
        /// </summary>
        /// <returns>
        /// <see langword="true" /> when the table closed was the root, which completes the document; otherwise,
        /// <see langword="false" />.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when no container is open, the innermost open container is not a table, or the table has a pending
        /// property name without a value.
        /// </exception>
        internal bool EndTable()
        {
            int depth = _depth;
            if (depth == 0)
                ThrowNoOpenContainer();

            ref Level level = ref _levels[depth - 1];
            switch (level.Kind)
            {
                case LevelKind.Table:
                    if (HasPendingKey)
                        ThrowPropertyNameWithoutValue();

                    ApplyLateLines(ref level);
                    if (_comments.Length > 0)
                        WriteTrailingComments(hasSection: level.SectionStart >= 0);

                    Pop();
                    EndLine();
                    if (_depth > 0)
                        return false;

                    // Nothing follows the comments above the document, so nothing needs a blank line between.
                    if (_topLength > 0 && _document.Length == _topLength)
                        _document.Truncate(_topLength - 1);

                    IsComplete = true;
                    return true;

                case LevelKind.InlineTable:
                {
                    if (HasPendingKey)
                        ThrowPropertyNameWithoutValue();

                    TomlWriterBuffer target = level.Late ? _late : _document;
                    if (level.Count == 0)
                        target.Append((byte)'}');
                    else
                        target.Append(" }"u8);

                    bool endsLine = level.EndsLine;
                    Pop();
                    if (endsLine)
                    {
                        target.Append((byte)'\n');
                        EndLine();
                    }

                    return false;
                }

                case LevelKind.Buffered when level.Buffered is TableFrame frame:
                {
                    if (frame.PendingKey is not null)
                        ThrowPropertyNameWithoutValue();

                    string? key = level.Key;
                    EndNode(frame.Table);
                    Pop();
                    EndBuffered(frame.Table, key);
                    return false;
                }

                case LevelKind.InlineMember:
                    ThrowPropertyNameWithoutValue();
                    return false;

                default:
                    ThrowEndMismatch();
                    return false;
            }
        }

        /// <summary>
        /// Writes the end of the current array in a rendered document.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when no container is open or the innermost open container is not an array.
        /// </exception>
        internal void EndArray()
        {
            int depth = _depth;
            if (depth == 0)
                ThrowNoOpenContainer();

            ref Level level = ref _levels[depth - 1];
            if (level.Kind == LevelKind.TableArray && level.Count == 0 && _pendingComments is not null)
                BufferMemberArray(ref level, depth - 1);

            switch (level.Kind)
            {
                case LevelKind.InlineArray:
                {
                    TomlWriterBuffer target = level.Late ? _late : _document;
                    target.Append((byte)']');
                    bool endsLine = level.EndsLine;
                    Pop();
                    if (endsLine)
                        target.Append((byte)'\n');

                    break;
                }

                case LevelKind.PendingArray:
                case LevelKind.TableArray:
                    // An array with no element is not an array of tables, so it is written inline, as [].
                    if (level.Kind == LevelKind.PendingArray || level.Count == 0)
                    {
                        ref Level table = ref _levels[depth - 2];
                        TomlWriterBuffer target = InlineTarget(ref table);
                        FlushComments(target);
                        WriteLevelKey(target, ref level, ref table);
                        target.Append(" = []\n"u8);
                    }
                    else
                    {
                        RenderPendingComments();
                        if (_comments.Length > 0)
                            WriteTrailingComments(hasSection: true);

                        EndLine();
                    }

                    Pop();
                    break;

                case LevelKind.Buffered when level.Buffered is ArrayFrame frame:
                {
                    string? key = level.Key;
                    EndNode(frame.Array);
                    Pop();
                    EndBuffered(frame.Array, key);
                    break;
                }

                default:
                    ThrowEndMismatch();
                    break;
            }
        }

        /// <summary>
        /// Looks for a key among a table's keys from its object converter, at or after the last one written, which is
        /// where the converter writes its members' keys: the next one, or a later one when the members between were
        /// omitted.
        /// </summary>
        /// <param name="table">The table.</param>
        /// <param name="keys">The table's keys.</param>
        /// <param name="name">The key text.</param>
        /// <returns>The key's index, when it is one of the instances there and has an encoding; otherwise -1.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindKey(ref Level table, TomlPropertyKeys keys, string name)
        {
            string[] names = keys.Names;
            for (int i = table.KeyCursor; (uint)i < (uint)names.Length; i++)
            {
                if (ReferenceEquals(names[i], name))
                    return keys.Encoded[i] is null ? -1 : i;
            }

            return -1;
        }

        /// <summary>
        /// Writes the name of the table key whose value follows, in a rendered document, making every check the
        /// buffered writer makes, in its order.
        /// </summary>
        /// <param name="name">The key text, not <see langword="null" />.</param>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, the innermost open container is not a table, another property
        /// name is already pending, or <paramref name="name" /> has already been written to the current table.
        /// </exception>
        private void PropertyNameChecked(string name)
        {
            int depth = _depth;
            int trusted = -1;
            if (depth > 0 && _levels[depth - 1].Keys is { } keys)
                trusted = FindKey(ref _levels[depth - 1], keys, name);

            // A bare key is ASCII, so it holds no surrogate and is written as it is.
            bool bare = trusted < 0 && TomlTextEncoder.IsBareKey(name);
            if (trusted < 0 && !bare && TomlTextEncoder.HasUnpairedSurrogate(name))
                ThrowUnpairedSurrogate(nameof(name));

            if (IsComplete)
                ThrowDocumentComplete();

            if (depth == 0)
                ThrowPropertyNameOutsideTable();

            ref Level level = ref _levels[depth - 1];
            if (level.Kind == LevelKind.Buffered)
            {
                BufferedPropertyName(level.Buffered!, name);
                return;
            }

            if (level.Kind is not (LevelKind.Table or LevelKind.InlineTable or LevelKind.InlineMember))
                ThrowPropertyNameOutsideTable();

            if (HasPendingKey)
                ThrowPropertyNamePending();

            if (trusted < 0 || level.Untrusted)
            {
                if (ContainsKey(ref level, depth - 1, name))
                    ThrowDuplicateKey(name);

                level.Untrusted = true;
            }

            if (trusted >= 0)
            {
                AddTrustedKey(ref level, trusted);
                _pendingIndex = trusted;
            }
            else
            {
                AddKey(ref level, depth - 1, name);
                _pendingKey = name;
                _pendingBare = bare;
            }
        }

        /// <summary>
        /// Gets the key a section or member array was opened under.
        /// </summary>
        /// <param name="index">The level's index.</param>
        /// <returns>The key text, or <see langword="null" /> for a level opened under no key.</returns>
        private string? LevelKeyText(int index)
        {
            ref Level level = ref _levels[index];
            return level.KeyIndex > 0 ? _levels[index - 1].Keys!.Names[level.KeyIndex - 1] : level.Key;
        }

        /// <summary>
        /// Writes the key a member array was opened under, from its encoding when it was taken from the table's keys
        /// and encoding it otherwise.
        /// </summary>
        /// <param name="target">The destination buffer.</param>
        /// <param name="array">The member array.</param>
        /// <param name="table">The table the array is a member of.</param>
        private static void WriteLevelKey(TomlWriterBuffer target, ref Level array, ref Level table)
        {
            if (array.KeyIndex > 0)
                target.Append(table.Keys!.Encoded[array.KeyIndex - 1]);
            else
                TomlTextEncoder.WriteKey(target, array.Key!);
        }

        /// <summary>
        /// Writes the pending key of a table to a buffer, from its encoding when it has one and encoding it otherwise.
        /// </summary>
        /// <param name="target">The destination buffer.</param>
        /// <param name="table">The table, the innermost level.</param>
        private void WritePendingKey(TomlWriterBuffer target, ref Level table)
        {
            if (_pendingIndex >= 0)
                target.Append(table.Keys!.Encoded[_pendingIndex]);
            else if (_pendingBare)
                TomlTextEncoder.WriteBareKey(target, _pendingKey!);
            else
                TomlTextEncoder.WriteKey(target, _pendingKey!);
        }

        /// <summary>
        /// Consumes the pending key.
        /// </summary>
        private void ClearPendingKey()
        {
            _pendingKey = null;
            _pendingIndex = -1;
            _pendingBare = false;
        }

        /// <summary>
        /// Selects the buffer a table's next <c>key = value</c> line is written to: the document, while the table has
        /// no section, or the late buffer, once it has one.
        /// </summary>
        /// <param name="table">The table.</param>
        /// <returns>The buffer to write the line to.</returns>
        private TomlWriterBuffer InlineTarget(ref Level table)
        {
            if (table.SectionStart < 0)
                return _document;

            if (table.LateStart < 0)
            {
                if (!_late.IsStarted)
                    _late.Begin(0);

                table.LateStart = _late.Length;
            }

            return _late;
        }

        /// <summary>
        /// Writes the separator and the pending key that begin an entry of an inline table, and consumes the key.
        /// </summary>
        /// <param name="table">The inline table.</param>
        /// <param name="target">The buffer the table is written to.</param>
        private void BeginInlineEntry(ref Level table, TomlWriterBuffer target)
        {
            if (table.Count == 0)
                target.Append((byte)' ');
            else
                target.Append(", "u8);

            WritePendingKey(target, ref table);
            target.Append(" = "u8);
            table.Count++;
            ClearPendingKey();
        }

        /// <summary>
        /// Writes the separator that begins an element of an inline array.
        /// </summary>
        /// <param name="array">The inline array.</param>
        /// <param name="target">The buffer the array is written to.</param>
        private static void BeginInlineElement(ref Level array, TomlWriterBuffer target)
        {
            if (array.Count > 0)
                target.Append(", "u8);

            array.Count++;
        }

        /// <summary>
        /// Begins the <c>key = [</c> line of a member array whose first element makes it an inline array, and makes the
        /// level an inline array.
        /// </summary>
        /// <param name="array">The member array, the innermost level.</param>
        /// <param name="depth">The number of open levels.</param>
        /// <returns>The buffer the line is written to.</returns>
        private TomlWriterBuffer BeginInlineArrayLine(ref Level array, int depth)
        {
            ref Level table = ref _levels[depth - 2];
            TomlWriterBuffer target = InlineTarget(ref table);
            FlushComments(target);
            array.LineStart = target.Length;
            WriteLevelKey(target, ref array, ref table);
            target.Append(" = ["u8);

            // An inline array adds nothing to the header path.
            if (array.SegmentStart >= 0)
                _segments.Truncate(array.SegmentRestore);

            array.SegmentStart = -1;
            array.SegmentLength = 0;
            array.KeyIndex = 0;
            array.Key = null;
            array.Kind = LevelKind.InlineArray;
            array.Late = ReferenceEquals(target, _late);
            array.EndsLine = true;
            array.Count = 0;
            return target;
        }

        /// <summary>
        /// Opens a table written under a table's pending key, writing its <c>[header]</c> line.
        /// </summary>
        /// <param name="parent">The enclosing table, the innermost level.</param>
        private void OpenSection(ref Level parent)
        {
            int restore = PushSegment(ref parent);
            if (parent.SectionStart < 0)
                parent.SectionStart = _document.Length;

            WriteHeader(arrayOfTables: false);

            ref Level section = ref PushLevel(LevelKind.Table, restore);
            int start = restore == 0 ? 0 : restore + 1;
            section.SegmentStart = start;
            section.SegmentLength = _segments.Length - start;
            section.KeyIndex = _pendingIndex + 1;
            section.Key = _pendingKey;
            ClearPendingKey();
        }

        /// <summary>
        /// Opens a table or an array written under a table's pending key on the key's own line, writing the start of
        /// the line.
        /// </summary>
        /// <param name="table">The enclosing table, the innermost level.</param>
        /// <param name="kind"><see cref="LevelKind.InlineTable" /> or <see cref="LevelKind.InlineArray" />.</param>
        private void OpenInlineMember(ref Level table, LevelKind kind)
        {
            table.Kind = LevelKind.Table;
            TomlWriterBuffer target = InlineTarget(ref table);
            FlushComments(target);
            int start = target.Length;
            WritePendingKey(target, ref table);
            target.Append(kind == LevelKind.InlineTable ? " = {"u8 : " = ["u8);
            ClearPendingKey();

            ref Level level = ref PushLevel(kind, _segments.Length);
            level.Late = ReferenceEquals(target, _late);
            level.LineStart = start;
            level.EndsLine = true;
        }

        /// <summary>
        /// Opens an array written under a table's pending key, writing nothing until its first element.
        /// </summary>
        /// <param name="parent">The enclosing table, the innermost level.</param>
        /// <param name="kind">
        /// <see cref="LevelKind.TableArray" /> when the array's converter writes only tables into it; otherwise
        /// <see cref="LevelKind.PendingArray" />.
        /// </param>
        private void OpenMemberArray(ref Level parent, LevelKind kind)
        {
            // An array whose first element decides its layout adds nothing to the header path unless that element is a
            // table, which buffers it, so only an array of tables takes its key onto the path now.
            int restore = _segments.Length;
            int start = -1;
            if (kind == LevelKind.TableArray)
            {
                restore = PushSegment(ref parent);
                start = restore == 0 ? 0 : restore + 1;
            }

            ref Level array = ref PushLevel(kind, restore);
            array.SegmentStart = start;
            array.SegmentLength = start < 0 ? 0 : _segments.Length - start;
            array.KeyIndex = _pendingIndex + 1;
            array.Key = _pendingKey;
            ClearPendingKey();
        }

        /// <summary>
        /// Opens the next element of an array of tables, writing its <c>[[header]]</c> line.
        /// </summary>
        /// <param name="array">The array of tables, the innermost level.</param>
        /// <param name="depth">The number of open levels.</param>
        private void OpenArrayElement(ref Level array, int depth)
        {
            ref Level table = ref _levels[depth - 2];
            if (table.SectionStart < 0)
                table.SectionStart = _document.Length;

            RenderPendingComments();
            WriteHeader(arrayOfTables: true);

            array.Count++;
            _ = ref PushLevel(LevelKind.Table, _segments.Length);
        }

        /// <summary>
        /// Writes the header line of a section, <c>[path]</c>, or of an element of an array of tables, <c>[[path]]</c>,
        /// whose path is the segment stack, after the blank line that separates it from the content before it and the
        /// comments above it.
        /// </summary>
        /// <param name="arrayOfTables">Whether the header opens an element of an array of tables.</param>
        /// <remarks>
        /// The line is reserved once and written in place, as the bytes the line's parts would be appended as.
        /// </remarks>
        private void WriteHeader(bool arrayOfTables)
        {
            int blank = _document.Length > _topLength ? 1 : 0;
            if (_comments.Length > 0)
            {
                if (blank != 0)
                    _document.Append((byte)'\n');

                FlushComments(_document);
                blank = 0;
            }

            ReadOnlySpan<byte> path = _segments.WrittenSpan;
            int brackets = arrayOfTables ? 2 : 1;
            int length = blank + brackets + path.Length + brackets + 1;
            Span<byte> line = _document.Reserve(length);
            int written = 0;
            if (blank != 0)
                line[written++] = (byte)'\n';

            line[written++] = (byte)'[';
            if (arrayOfTables)
                line[written++] = (byte)'[';

            path.CopyTo(line[written..]);
            written += path.Length;
            line[written++] = (byte)']';
            if (arrayOfTables)
                line[written++] = (byte)']';

            line[written] = (byte)'\n';
            _document.Advance(length);
        }

        /// <summary>
        /// Opens an inline table or array.
        /// </summary>
        /// <param name="kind">The level kind.</param>
        /// <param name="late">Whether the container is written to the late buffer.</param>
        private void PushInline(LevelKind kind, bool late) =>
            PushLevel(kind, _segments.Length).Late = late;

        /// <summary>
        /// Opens a buffered table.
        /// </summary>
        /// <param name="frame">The frame building the table.</param>
        private void PushBuffered(TableFrame frame)
        {
            PushLevel(LevelKind.Buffered, _segments.Length).Buffered = frame;
            BeginNode(frame.Table);
        }

        /// <summary>
        /// Opens a buffered array.
        /// </summary>
        /// <param name="frame">The frame building the array.</param>
        private void PushBuffered(ArrayFrame frame)
        {
            PushLevel(LevelKind.Buffered, _segments.Length).Buffered = frame;
            BeginNode(frame.Array);
        }

        /// <summary>
        /// Makes a member array of which nothing has been written a buffered one.
        /// </summary>
        /// <param name="array">The member array, the innermost level.</param>
        /// <param name="index">The array's index among the levels.</param>
        private void BufferMemberArray(ref Level array, int index)
        {
            var frame = new ArrayFrame();
            frame.Array.IsCommented = _pendingComments is not null;
            array.Key = LevelKeyText(index);
            array.KeyIndex = 0;
            array.Kind = LevelKind.Buffered;
            array.Buffered = frame;
        }

        /// <summary>
        /// Adds the pending key of a table to the header path, after a dot when the path has a key already.
        /// </summary>
        /// <param name="table">The table, the innermost level.</param>
        /// <returns>The length of the segment stack before the key was added.</returns>
        private int PushSegment(ref Level table)
        {
            if (!_segments.IsStarted)
                _segments.Begin(0);

            int restore = _segments.Length;
            if (restore > 0)
                _segments.Append((byte)'.');

            WritePendingKey(_segments, ref table);
            return restore;
        }

        /// <summary>
        /// Inserts a table's late lines in front of its first section, followed by the blank line a section is preceded
        /// by when the section was the first content of the document.
        /// </summary>
        /// <param name="table">The table closing.</param>
        private void ApplyLateLines(ref Level table)
        {
            if (table.LateStart < 0)
                return;

            _document.Insert(table.SectionStart, _late.WrittenSpan[table.LateStart..], lineFeed: table.SectionStart == _topLength);
            _late.Truncate(table.LateStart);
        }

        /// <summary>
        /// Gives a buffered container that has closed to the container it is in: a buffered one holds it, and a
        /// rendered table writes it.
        /// </summary>
        /// <param name="value">The container.</param>
        /// <param name="key">Its key in a rendered table; otherwise <see langword="null" />.</param>
        private void EndBuffered(TomlWriterNode value, string? key)
        {
            ref Level parent = ref _levels[_depth - 1];
            if (parent.Kind == LevelKind.Buffered)
                parent.Buffered!.AddValue(value);
            else
                RenderBufferedMember(ref parent, value, key!);
        }

        /// <summary>
        /// Renders a buffered member once it has closed: an array as a run of <c>[[header]]</c> sections when it is an
        /// array of tables, and any other array, and a table, as the enclosing table's <c>key = value</c> line.
        /// </summary>
        /// <param name="table">The table the member is in, the innermost level.</param>
        /// <param name="value">The buffered array or table.</param>
        /// <param name="key">The member's key.</param>
        private void RenderBufferedMember(ref Level table, TomlWriterNode value, string key)
        {
            if (value is TomlArrayWriterNode array && TomlCanonicalWriter.IsArrayOfTables(array))
            {
                if (table.SectionStart < 0)
                    table.SectionStart = _document.Length;

                var path = new List<string>();
                for (int i = 0; i < _depth; i++)
                {
                    if (LevelKeyText(i) is { } segment)
                        path.Add(segment);
                }

                path.Add(key);
                var emitter = new TomlUtf8Emitter(_document, _document.Length > _topLength);
                TomlCanonicalWriter.WriteArrayOfTables(ref emitter, array, path, _comments.WrittenSpan);
                emitter.Complete();
                _comments.Truncate(0);
                EndLine();
                return;
            }

            TomlWriterBuffer target = InlineTarget(ref table);
            FlushComments(target);
            var line = new TomlUtf8Emitter(target, hasContent: true);
            TomlCanonicalWriter.WriteLine(ref line, key, value);
            line.Complete();

            // The line of an array takes an inline comment once the array has ended, that of a table once it has started.
            if (value is TomlTableWriterNode)
                EndLine();
        }

        /// <summary>
        /// Indicates whether a table already holds a key, from its key set once it keeps one and by comparing the keys
        /// otherwise.
        /// </summary>
        /// <param name="table">The table.</param>
        /// <param name="index">The table's level index.</param>
        /// <param name="name">The key to look for.</param>
        /// <returns>
        /// <see langword="true" /> when the table holds <paramref name="name" />; otherwise <see langword="false" />.
        /// </returns>
        private bool ContainsKey(ref Level table, int index, string name)
        {
            if (!table.HasKeySet && table.KeyCount >= KeySetThreshold)
            {
                HashSet<string> set = _keySets[index] ??= new HashSet<string>(KeySetThreshold * 2, StringComparer.Ordinal);
                for (int i = table.KeyStart; i < table.KeyStart + table.KeyStackCount; i++)
                    _ = set.Add(_keys[i]!);

                for (ulong trusted = table.TrustedKeys; trusted != 0; trusted &= trusted - 1)
                    _ = set.Add(table.Keys!.Names[BitOperations.TrailingZeroCount(trusted)]);

                table.HasKeySet = true;
            }

            if (table.HasKeySet)
                return _keySets[index]!.Contains(name);

            string?[] keys = _keys;
            int end = table.KeyStart + table.KeyStackCount;
            for (int i = table.KeyStart; i < end; i++)
            {
                if (string.Equals(keys[i], name, StringComparison.Ordinal))
                    return true;
            }

            for (ulong trusted = table.TrustedKeys; trusted != 0; trusted &= trusted - 1)
            {
                if (string.Equals(table.Keys!.Names[BitOperations.TrailingZeroCount(trusted)], name, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Records a key taken from a table's own keys, as a bit when its index is among the first 64 and in the key
        /// stack otherwise, and moves the table's cursor past it.
        /// </summary>
        /// <param name="table">The table, the innermost level.</param>
        /// <param name="key">The key's index in the table's keys.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void AddTrustedKey(ref Level table, int key)
        {
            table.KeyCursor = key + 1;
            if (key < 64 && !table.HasKeySet)
            {
                table.TrustedKeys |= 1UL << key;
                table.KeyCount++;
                return;
            }

            AddKey(ref table, _depth - 1, table.Keys!.Names[key]);
        }

        /// <summary>
        /// Records a key written to a table in the key stack, and in the table's key set when it keeps one.
        /// </summary>
        /// <param name="table">The table, the innermost level.</param>
        /// <param name="index">The table's level index.</param>
        /// <param name="name">The key.</param>
        private void AddKey(ref Level table, int index, string name)
        {
            if (_keysLength == _keys.Length)
                Array.Resize(ref _keys, _keysLength * 2);

            _keys[_keysLength++] = name;
            table.KeyStackCount++;
            table.KeyCount++;
            if (table.HasKeySet)
                _ = _keySets[index]!.Add(name);
        }

        /// <summary>
        /// Ensures a level can be pushed without growing the level stack while a reference into it is held.
        /// </summary>
        private void EnsureLevelCapacity()
        {
            if (_depth < _levels.Length)
                return;

            Array.Resize(ref _levels, _levels.Length * 2);
            Array.Resize(ref _keySets, _levels.Length);
        }

        /// <summary>
        /// Opens a level in the slot past the innermost one, whose room <see cref="EnsureLevelCapacity" /> has ensured,
        /// setting the fields every level opens with.
        /// </summary>
        /// <param name="kind">The level kind.</param>
        /// <param name="segmentRestore">The length the segment stack is restored to when the level closes.</param>
        /// <returns>The level opened, for its opener to set the fields that differ from their defaults.</returns>
        /// <remarks>
        /// Every slot past the innermost level holds a level at its defaults, since <see cref="Pop" /> resets the slot
        /// it leaves and ending a rendering resets every slot in use, so the level is set field by field in its slot:
        /// building it whole and copying it into the stack would copy every field, and every reference through a write
        /// barrier.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private ref Level PushLevel(LevelKind kind, int segmentRestore)
        {
            ref Level level = ref _levels[_depth++];
            level.Kind = kind;
            level.SectionStart = -1;
            level.LateStart = -1;
            level.SegmentStart = -1;
            level.SegmentRestore = segmentRestore;
            level.KeyStart = _keysLength;
            return ref level;
        }

        /// <summary>
        /// Closes the innermost level, releasing its part of the segment, key and key-set stacks and the references it
        /// holds.
        /// </summary>
        private void Pop()
        {
            int index = --_depth;
            ref Level level = ref _levels[index];
            if (_segments.Length > level.SegmentRestore)
                _segments.Truncate(level.SegmentRestore);

            // A table holds few keys in the stack, so they are cleared one by one rather than through a call.
            string?[] keys = _keys;
            int end = level.KeyStart + level.KeyStackCount;
            for (int i = level.KeyStart; i < end; i++)
                keys[i] = null;

            _keysLength = level.KeyStart;
            if (level.HasKeySet)
                _keySets[index]!.Clear();

            level = default;
        }

        /// <summary>
        /// Writes a key to a buffered table, with the buffered writer's checks.
        /// </summary>
        /// <param name="frame">The innermost open frame.</param>
        /// <param name="name">The key text.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the frame is not a table, another property name is already pending, or <paramref name="name" />
        /// has already been written to the table.
        /// </exception>
        private static void BufferedPropertyName(Frame frame, string name)
        {
            if (frame is not TableFrame table)
            {
                ThrowPropertyNameOutsideTable();
                return;
            }

            if (table.PendingKey is not null)
                ThrowPropertyNamePending();

            if (table.Table.ContainsKey(name))
                ThrowDuplicateKey(name);

            table.PendingKey = name;
        }

        /// <summary>
        /// Throws when the innermost open container is a table with no pending property name, so a value cannot legally
        /// be added to it.
        /// </summary>
        /// <param name="level">The innermost level.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the enclosing table has no pending property name.
        /// </exception>
        private void ThrowIfValueNeedsPropertyName(ref Level level)
        {
            if (level.Kind is LevelKind.Table or LevelKind.InlineTable)
            {
                if (!HasPendingKey)
                    ThrowValueWithoutKey();
            }
            else if (level.Kind == LevelKind.Buffered && level.Buffered is TableFrame { PendingKey: null })
            {
                ThrowValueWithoutKey();
            }
        }

        /// <summary>
        /// Throws the exception for a value written at the document root.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown always: the document is already complete, or the root of a TOML document must be a table.
        /// </exception>
        [DoesNotReturn]
        private void ThrowRootValue()
        {
            if (IsComplete)
                ThrowDocumentComplete();

            ThrowRootMustBeTable();
        }

        /// <summary>
        /// Throws the exception for text holding an unpaired surrogate.
        /// </summary>
        /// <param name="paramName">The name of the parameter that holds the text.</param>
        /// <exception cref="ArgumentException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowUnpairedSurrogate(string paramName) =>
            throw new ArgumentException(TomlResourceStrings.Arg_Invalid_TomlUnpairedSurrogate, paramName);

        /// <summary>
        /// Throws the exception for a write after the document completed.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowDocumentComplete() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterDocumentComplete);

        /// <summary>
        /// Throws the exception for a property name written outside a table.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowPropertyNameOutsideTable() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterPropertyNameOutsideTable);

        /// <summary>
        /// Throws the exception for a property name written while another is pending.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowPropertyNamePending() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterPropertyNamePending);

        /// <summary>
        /// Throws the exception for a key written twice to a table.
        /// </summary>
        /// <param name="name">The key.</param>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowDuplicateKey(string name) =>
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterDuplicateKey, name));

        /// <summary>
        /// Throws the exception for a value written to a table with no pending property name.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowValueWithoutKey() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterValueWithoutKey);

        /// <summary>
        /// Throws the exception for an array or scalar written as the document root.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowRootMustBeTable() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterRootMustBeTable);

        /// <summary>
        /// Throws the exception for a container opened past the maximum depth.
        /// </summary>
        /// <param name="maxDepth">The effective maximum depth.</param>
        /// <exception cref="TomlSerializationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowMaxDepthExceeded(int maxDepth) =>
            throw new TomlSerializationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, maxDepth));

        /// <summary>
        /// Throws the exception for an end call with no open container.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowNoOpenContainer() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterNoOpenContainer);

        /// <summary>
        /// Throws the exception for an end call that does not match the innermost open container.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowEndMismatch() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterEndMismatch);

        /// <summary>
        /// Throws the exception for a table closed with a pending property name.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowPropertyNameWithoutValue() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterPropertyNameWithoutValue);
    }
}
