// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.Comments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    // The comments of the document. A comment above a line or a header is held until the line or header is written,
    // since only then is it known where that goes, and so moves with a line inserted in front of the sections of its
    // table. An array that holds a comment takes a line per element, which its first elements were written without
    // knowing, so the array is buffered from its first comment on.
    private sealed partial class State
    {
        /// <summary>The comment lines of a rendered document that wait for the next line or header of the innermost table, or for its end.</summary>
        private readonly TomlWriterBuffer _comments = new();

        /// <summary>The comments that wait for the next buffered value, or for the next header of an array of tables being rendered; or <see langword="null" /> when none do.</summary>
        private List<string>? _pendingComments;

        /// <summary>The buffered value whose line was written last, or <see langword="null" /> when an inline comment cannot follow what was written last.</summary>
        private TomlWriterNode? _lastNode;

        /// <summary>The length of the comments above a rendered document and the blank line after them, or zero when there are none.</summary>
        private int _topLength;

        /// <summary>The number of bytes rendered when the last line was completed by an inline comment, or a section was closed after it, so that no inline comment can follow it; or -1.</summary>
        private int _lineEnd = -1;

        /// <summary>
        /// Writes a comment on lines of its own above what is written next.
        /// </summary>
        /// <param name="text">
        /// The comment, which may hold line breaks but no other character a comment cannot hold.
        /// </param>
        /// <exception cref="InvalidOperationException">Thrown when the document is already complete.</exception>
        internal void WriteComment(string text)
        {
            if (IsComplete)
                ThrowDocumentComplete();

            int start = 0;
            int length;
            while ((length = text.AsSpan(start).IndexOfAny('\r', '\n')) >= 0)
            {
                AddComment(text.Substring(start, length));
                start += length + (text.AsSpan(start + length).StartsWith("\r\n", StringComparison.Ordinal) ? 2 : 1);
            }

            AddComment(start == 0 ? text : text[start..]);
        }

        /// <summary>
        /// Writes a comment at the end of the line written last.
        /// </summary>
        /// <param name="text">The comment, which holds no line break.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, or when no line was written last that a comment can end.
        /// </exception>
        internal void WriteInlineComment(string text)
        {
            if (IsComplete)
                ThrowDocumentComplete();

            if (Rendering && _depth > 0)
            {
                ref Level level = ref _levels[_depth - 1];
                switch (level.Kind)
                {
                    case LevelKind.Table:
                    case LevelKind.InlineMember:
                        EndLineWithComment(ref level, text);
                        return;

                    case LevelKind.InlineArray:
                    case LevelKind.InlineTable:
                        BufferInlineLine();
                        break;

                    case LevelKind.TableArray:
                    case LevelKind.PendingArray:
                        // Only the array's start, or the end of one of its tables, was written last.
                        ThrowInlineCommentWithoutLine();
                        break;
                }
            }

            if (_lastNode is not { } node
                || (node is TomlArrayWriterNode array && TomlCanonicalWriter.IsArrayOfTables(array))
                || FrameAt(Depth - 1) is TableFrame { PendingKey: not null })
            {
                ThrowInlineCommentWithoutLine();
                return;
            }

            (node.Comments ??= new TomlComments()).Inline = text;
            _lastNode = null;
            MarkCommentedArray();
        }

        /// <summary>
        /// Gives a buffered value that was just added to its container, or a buffered container that was just opened,
        /// the comments above it, and lets an inline comment follow it.
        /// </summary>
        /// <param name="node">The value.</param>
        /// <remarks>
        /// The line of a table is its header, or the array element it is, so an inline comment follows its start. That
        /// of an array ends with it, so none does until <see cref="EndNode" />.
        /// </remarks>
        internal void BeginNode(TomlWriterNode node)
        {
            if (_pendingComments is { } comments)
            {
                (node.Comments ??= new TomlComments()).Leading = comments;
                _pendingComments = null;
            }

            _lastNode = node is TomlArrayWriterNode ? null : node;
        }

        /// <summary>
        /// Gives a buffered container that is about to close the comments after its last member or element, and lets an
        /// inline comment follow it when it is an array.
        /// </summary>
        /// <param name="node">The container.</param>
        internal void EndNode(TomlWriterNode node)
        {
            if (_pendingComments is { } comments)
            {
                (node.Comments ??= new TomlComments()).Trailing = comments;
                _pendingComments = null;
            }

            _lastNode = node as TomlArrayWriterNode;
        }

        /// <summary>
        /// Holds one line of a comment until what it is above is written.
        /// </summary>
        /// <param name="line">The line's text.</param>
        private void AddComment(string line)
        {
            if (Rendering)
            {
                LevelKind kind = _depth == 0 ? LevelKind.Table : _levels[_depth - 1].Kind;
                switch (kind)
                {
                    case LevelKind.Table:
                    case LevelKind.InlineMember:
                        RenderComment(line);
                        return;

                    case LevelKind.TableArray:
                        // What the array's first element is decides whether the comment is above a header.
                        (_pendingComments ??= []).Add(line);
                        return;

                    case LevelKind.PendingArray:
                        BufferMemberArray(ref _levels[_depth - 1], _depth - 1);
                        break;

                    case LevelKind.InlineArray:
                    case LevelKind.InlineTable:
                        BufferInlineLine();
                        break;
                }
            }

            (_pendingComments ??= []).Add(line);
            _lastNode = null;
            MarkCommentedArray();
        }

        /// <summary>
        /// Renders one comment line into the lines that wait for the next line or header.
        /// </summary>
        /// <param name="line">The line's text.</param>
        private void RenderComment(string line)
        {
            if (!_comments.IsStarted)
                _comments.Begin(0);

            _comments.Append((byte)'#');
            AppendText(_comments, line);
            _comments.Append((byte)'\n');
        }

        /// <summary>
        /// Renders the comments that wait for the next header of an array of tables.
        /// </summary>
        private void RenderPendingComments()
        {
            if (_pendingComments is not { } comments)
                return;

            foreach (string comment in comments)
                RenderComment(comment);

            _pendingComments = null;
        }

        /// <summary>
        /// Writes the comment lines that wait for a line or header, which is written next.
        /// </summary>
        /// <param name="target">The buffer the line or header is written to.</param>
        private void FlushComments(TomlWriterBuffer target)
        {
            if (_comments.Length == 0)
                return;

            target.Append(_comments.WrittenSpan);
            _comments.Truncate(0);
        }

        /// <summary>
        /// Writes the waiting comment lines above the document, after those already there, with a blank line after
        /// them.
        /// </summary>
        private void WriteTopComments()
        {
            if (_topLength > 0)
                _document.Truncate(_topLength - 1);

            FlushComments(_document);
            _document.Append((byte)'\n');
            _topLength = _document.Length;
        }

        /// <summary>
        /// Writes the waiting comment lines at the end of a table or an array of tables.
        /// </summary>
        /// <param name="hasSection">
        /// Whether a section comes before them, which a blank line then keeps from seeming to hold them.
        /// </param>
        private void WriteTrailingComments(bool hasSection)
        {
            if (hasSection)
                _document.Append((byte)'\n');

            FlushComments(_document);
        }

        /// <summary>
        /// Ends the last line of a rendered table with an inline comment.
        /// </summary>
        /// <param name="table">The table, the innermost level.</param>
        /// <param name="text">The comment.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when no line was written last that a comment can end.
        /// </exception>
        private void EndLineWithComment(ref Level table, string text)
        {
            if (HasPendingKey || _comments.Length > 0 || _document.Length + _late.Length == _lineEnd)
                ThrowInlineCommentWithoutLine();

            if (_document.Length == _topLength)
            {
                // Only the root table has begun, which has no line of its own.
                RenderComment(text);
                WriteTopComments();
            }
            else
            {
                // After a section, the last line that is not a section's own is a late one.
                TomlWriterBuffer target = table.LateStart >= 0 ? _late : _document;
                target.Truncate(target.Length - 1);
                target.Append(" #"u8);
                AppendText(target, text);
                target.Append((byte)'\n');
            }

            EndLine();
        }

        /// <summary>
        /// Records that no inline comment can follow what is rendered so far.
        /// </summary>
        private void EndLine() =>
            _lineEnd = _document.Length + _late.Length;

        /// <summary>
        /// Appends text encoded as UTF-8.
        /// </summary>
        /// <param name="target">The buffer.</param>
        /// <param name="text">The text, holding no unpaired surrogate.</param>
        private static void AppendText(TomlWriterBuffer target, string text) =>
            target.Advance(Encoding.UTF8.GetBytes(text, target.Reserve(Encoding.UTF8.GetMaxByteCount(text.Length))));

        /// <summary>
        /// Makes the inline array or table of the line being written, and every inline container open in it, buffered
        /// ones that hold what has been written to them.
        /// </summary>
        /// <remarks>
        /// The line is read back and removed, and is written again once its container closes, on one line again
        /// whatever it turns out to hold. No comment has been written to it, or it would be buffered already.
        /// </remarks>
        private void BufferInlineLine()
        {
            int first = _depth - 1;
            while (!_levels[first].EndsLine)
                first--;

            ref Level outermost = ref _levels[first];
            TomlWriterBuffer target = outermost.Late ? _late : _document;
            List<Frame> frames = ReadInlineLine(target.WrittenSpan[outermost.LineStart..], out string key);
            Debug.Assert(frames.Count == _depth - first, "Each open level has a frame.");
            SetInline(frames[0]);

            ref Level innermost = ref _levels[_depth - 1];
            if (HasPendingKey)
            {
                ((TableFrame)frames[^1]).PendingKey = _pendingKey ?? innermost.Keys!.Names[_pendingIndex];
                ClearPendingKey();
            }

            for (int i = 0; i < frames.Count; i++)
            {
                ref Level level = ref _levels[first + i];
                level.Kind = LevelKind.Buffered;
                level.Buffered = frames[i];
                level.Keys = null;
            }

            outermost.Key = key;
            target.Truncate(outermost.LineStart);
        }

        /// <summary>
        /// Reads an unfinished line that holds an array or a table back into buffered values, and sets the value
        /// written last.
        /// </summary>
        /// <param name="line">The line, up to the last value or the last start of a container written to it.</param>
        /// <param name="key">When this method returns, contains the line's key.</param>
        /// <returns>The frames of the containers still open, innermost last.</returns>
        private List<Frame> ReadInlineLine(ReadOnlySpan<byte> line, out string key)
        {
            var frames = new List<Frame>();
            var reader = new Utf8TomlReader(line);
            _ = reader.Read();
            key = reader.GetString();
            while (reader.BytesConsumed < line.Length)
            {
                _ = reader.Read();
                switch (reader.TokenType)
                {
                    case TomlTokenType.StartArray:
                        frames.Add(new ArrayFrame());
                        _lastNode = null;
                        break;

                    case TomlTokenType.StartInlineTable:
                        var table = new TableFrame();
                        frames.Add(table);
                        _lastNode = table.Table;
                        break;

                    case TomlTokenType.Key:
                        ((TableFrame)frames[^1]).PendingKey = reader.GetString();
                        break;

                    case TomlTokenType.EndArray:
                    case TomlTokenType.EndInlineTable:
                    {
                        TomlWriterNode node = frames[^1] is ArrayFrame inner ? inner.Array : ((TableFrame)frames[^1]).Table;
                        frames.RemoveAt(frames.Count - 1);
                        frames[^1].AddValue(node);
                        _lastNode = node as TomlArrayWriterNode;
                        break;
                    }

                    default:
                    {
                        TomlScalarWriterNode scalar = ReadScalar(ref reader, line);
                        frames[^1].AddValue(scalar);
                        _lastNode = scalar;
                        break;
                    }
                }
            }

            return frames;
        }

        /// <summary>
        /// Reads a scalar back into a buffered value, which keeps the form it was written in.
        /// </summary>
        /// <param name="reader">The reader, on the scalar.</param>
        /// <param name="line">The text the reader reads.</param>
        /// <returns>The value.</returns>
        private static TomlScalarWriterNode ReadScalar(ref Utf8TomlReader reader, ReadOnlySpan<byte> line) =>
            reader.TokenType switch
            {
                TomlTokenType.String => TomlScalarWriterNode.FromString(reader.GetString(), GetStringStyle(line[(int)reader.BytesConsumed - 1])),
                TomlTokenType.Integer => TomlScalarWriterNode.FromInt64(reader.GetInt64(), GetIntegerFormat(reader.ValueSpan)),
                TomlTokenType.Float => TomlScalarWriterNode.FromDouble(reader.GetDouble()),
                TomlTokenType.Boolean => TomlScalarWriterNode.FromBoolean(reader.GetBoolean()),
                TomlTokenType.OffsetDateTime => TomlScalarWriterNode.FromDateTimeOffset(reader.GetDateTimeOffset()),
                TomlTokenType.LocalDateTime => TomlScalarWriterNode.FromDateTime(reader.GetDateTime()),
                TomlTokenType.LocalDate => TomlScalarWriterNode.FromDateOnly(reader.GetDateOnly()),
                _ => TomlScalarWriterNode.FromTimeOnly(reader.GetTimeOnly()),
            };

        /// <summary>
        /// Gets the style of a one-line string from its closing delimiter.
        /// </summary>
        /// <param name="delimiter">The delimiter.</param>
        /// <returns>The style.</returns>
        private static TomlStringStyle GetStringStyle(byte delimiter) =>
            delimiter == (byte)'\'' ? TomlStringStyle.Literal : TomlStringStyle.Basic;

        /// <summary>
        /// Gets the base an integer is written in from its prefix.
        /// </summary>
        /// <param name="text">The integer's text.</param>
        /// <returns>The base.</returns>
        private static TomlIntegerFormat GetIntegerFormat(ReadOnlySpan<byte> text) =>
            text.Length < 2 ? TomlIntegerFormat.Decimal : text[1] switch
            {
                (byte)'x' => TomlIntegerFormat.Hexadecimal,
                (byte)'o' => TomlIntegerFormat.Octal,
                (byte)'b' => TomlIntegerFormat.Binary,
                _ => TomlIntegerFormat.Decimal,
            };

        /// <summary>
        /// Marks the innermost buffered array that holds the current position, directly or in a table, as holding a
        /// comment.
        /// </summary>
        private void MarkCommentedArray()
        {
            for (int i = Depth - 1; i >= 0; i--)
            {
                switch (FrameAt(i))
                {
                    case TableFrame:
                        break;

                    case ArrayFrame frame:
                        frame.Array.IsCommented = true;
                        return;

                    default:
                        return;
                }
            }
        }

        /// <summary>
        /// Gets the frame of an open container.
        /// </summary>
        /// <param name="index">The container's index, outermost first, or -1.</param>
        /// <returns>
        /// The frame, or <see langword="null" /> when there is none or the container is being rendered.
        /// </returns>
        private Frame? FrameAt(int index)
        {
            if (index < 0)
                return null;

            return Rendering ? _levels[index].Buffered : _frames[index];
        }

        /// <summary>
        /// Forgets the comments that wait for a buffered value, and the value written last.
        /// </summary>
        private void ClearNodeComments()
        {
            _pendingComments = null;
            _lastNode = null;
        }

        /// <summary>
        /// Throws the exception for an inline comment that no line can take.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        [DoesNotReturn]
        private static void ThrowInlineCommentWithoutLine() =>
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterInlineCommentWithoutLine);
    }
}
