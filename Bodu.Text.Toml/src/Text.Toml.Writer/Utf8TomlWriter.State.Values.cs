// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.Values.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    private sealed partial class State
    {
        /// <summary>
        /// Writes a string value in a rendered document.
        /// </summary>
        /// <param name="value">The string value, holding no unpaired surrogate.</param>
        /// <param name="plain">
        /// The length of the value's leading run of plain characters, from <see cref="TomlTextEncoder.PlainLength" />.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteString(string value, int plain)
        {
            if (plain == value.Length)
            {
                TomlWriterBuffer? fast = TryBeginFastValue(value.Length + 2, out Span<byte> span, out int position, out bool fastEndsLine);
                if (fast is not null)
                {
                    position += TomlTextEncoder.FormatPlainString(span[position..], value);
                    EndFastValue(fast, span, position, fastEndsLine);
                    return;
                }
            }

            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromString(value));
                return;
            }

            TomlTextEncoder.WriteBasicString(target, value, plain);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a string value from UTF-8 text made only of plain characters, which is copied as it is, writing what
        /// <see cref="WriteString(string, int)" /> writes for the same text.
        /// </summary>
        /// <param name="utf8Value">
        /// The text, for which <see cref="TomlTextEncoder.IsPlain" /> is <see langword="true" />.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WritePlainString(ReadOnlySpan<byte> utf8Value)
        {
            TomlWriterBuffer? fast = TryBeginFastValue(utf8Value.Length + 2, out Span<byte> span, out int position, out bool fastEndsLine);
            if (fast is not null)
            {
                span[position] = (byte)'"';
                utf8Value.CopyTo(span[(position + 1)..]);
                span[position + 1 + utf8Value.Length] = (byte)'"';
                EndFastValue(fast, span, position + utf8Value.Length + 2, fastEndsLine);
                return;
            }

            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromString(Encoding.UTF8.GetString(utf8Value)));
                return;
            }

            target.Append((byte)'"');
            target.Append(utf8Value);
            target.Append((byte)'"');
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a string value in a rendered document from the basic string it encodes to.
        /// </summary>
        /// <param name="value">The string value, holding no unpaired surrogate.</param>
        /// <param name="encoded">
        /// The bytes <see cref="TomlTextEncoder.EncodeString" /> encodes <paramref name="value" /> to, which are those
        /// <see cref="WriteString(string, int)" /> writes for it.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteEncodedString(string value, byte[] encoded)
        {
            TomlWriterBuffer? fast = TryBeginFastValue(encoded.Length, out Span<byte> span, out int position, out bool fastEndsLine);
            if (fast is not null)
            {
                encoded.CopyTo(span[position..]);
                EndFastValue(fast, span, position + encoded.Length, fastEndsLine);
                return;
            }

            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromString(value));
                return;
            }

            target.Append(encoded);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a 64-bit signed integer value in a rendered document.
        /// </summary>
        /// <param name="value">The integer value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteInteger(long value)
        {
            TomlWriterBuffer? fast = TryBeginFastValue(TomlTextEncoder.MaxIntegerLength, out Span<byte> span, out int position, out bool fastEndsLine);
            if (fast is not null)
            {
                position += TomlTextEncoder.FormatInteger(span[position..], value);
                EndFastValue(fast, span, position, fastEndsLine);
                return;
            }

            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromInt64(value));
                return;
            }

            TomlTextEncoder.WriteInteger(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a floating-point value in a rendered document.
        /// </summary>
        /// <param name="value">The floating-point value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteFloat(double value)
        {
            TomlWriterBuffer? fast = TryBeginFastValue(TomlTextEncoder.MaxFloatLength, out Span<byte> span, out int position, out bool fastEndsLine);
            if (fast is not null)
            {
                position += TomlTextEncoder.FormatFloat(span[position..], value);
                EndFastValue(fast, span, position, fastEndsLine);
                return;
            }

            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromDouble(value));
                return;
            }

            TomlTextEncoder.WriteFloat(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a Boolean value in a rendered document.
        /// </summary>
        /// <param name="value">The Boolean value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteBoolean(bool value)
        {
            TomlWriterBuffer? fast = TryBeginFastValue(5, out Span<byte> span, out int position, out bool fastEndsLine);
            if (fast is not null)
            {
                position += TomlTextEncoder.FormatBoolean(span[position..], value);
                EndFastValue(fast, span, position, fastEndsLine);
                return;
            }

            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromBoolean(value));
                return;
            }

            TomlTextEncoder.WriteBoolean(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes an offset date-time value in a rendered document.
        /// </summary>
        /// <param name="value">The offset date-time value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteOffsetDateTime(DateTimeOffset value)
        {
            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromDateTimeOffset(value));
                return;
            }

            TomlTextEncoder.WriteOffsetDateTime(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a local date-time value in a rendered document.
        /// </summary>
        /// <param name="value">The local date-time value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteLocalDateTime(DateTime value)
        {
            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromDateTime(value));
                return;
            }

            TomlTextEncoder.WriteLocalDateTime(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a local date value in a rendered document.
        /// </summary>
        /// <param name="value">The local date value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteLocalDate(DateOnly value)
        {
            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromDateOnly(value));
                return;
            }

            TomlTextEncoder.WriteLocalDate(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a local time value in a rendered document.
        /// </summary>
        /// <param name="value">The local time value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteLocalTime(TimeOnly value)
        {
            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromTimeOnly(value));
                return;
            }

            TomlTextEncoder.WriteLocalTime(target, value);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes what precedes a scalar of at most <paramref name="maxLength" /> bytes, with room for the scalar, in
        /// the two places most scalars are written: a table's <c>key = value</c> line under a key taken from its keys
        /// while the table has no section, and an element of an inline array.
        /// </summary>
        /// <param name="maxLength">The most bytes the scalar formats to.</param>
        /// <param name="span">
        /// When this method returns a buffer, the free space at its end, holding what precedes the scalar.
        /// </param>
        /// <param name="position">
        /// When this method returns a buffer, the offset in <paramref name="span" /> at which the scalar is written.
        /// </param>
        /// <param name="endsLine">When this method returns a buffer, whether a line feed follows the scalar.</param>
        /// <returns>
        /// The buffer the scalar is written to; or <see langword="null" /> when the document stands anywhere else, and
        /// the scalar is written through <see cref="BeginValue" />.
        /// </returns>
        /// <remarks>
        /// The bytes are those <see cref="BeginValue" /> writes in the same place, reserved and written at once rather
        /// than appended in parts; every check <see cref="BeginValue" /> makes passes in these places.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private TomlWriterBuffer? TryBeginFastValue(int maxLength, out Span<byte> span, out int position, out bool endsLine)
        {
            int depth = _depth;
            if (depth > 0)
            {
                ref Level level = ref _levels[depth - 1];
                if (level.Kind == LevelKind.Table)
                {
                    if (level.SectionStart < 0 && _comments.Length == 0 && (_pendingIndex >= 0 || _pendingBare))
                    {
                        int keyLength;
                        if (_pendingIndex >= 0)
                        {
                            byte[] key = level.Keys!.Encoded[_pendingIndex]!;
                            span = _document.Reserve(key.Length + maxLength + 4);
                            TomlTextEncoder.CopyShort(key, span);
                            keyLength = key.Length;
                        }
                        else
                        {
                            string key = _pendingKey!;
                            span = _document.Reserve(key.Length + maxLength + 4);
                            _ = Ascii.FromUtf16(key, span, out keyLength);
                        }

                        span[keyLength] = (byte)' ';
                        span[keyLength + 1] = (byte)'=';
                        span[keyLength + 2] = (byte)' ';
                        position = keyLength + 3;
                        ClearPendingKey();
                        endsLine = true;
                        return _document;
                    }
                }
                else if (level.Kind == LevelKind.InlineArray)
                {
                    TomlWriterBuffer target = level.Late ? _late : _document;
                    span = target.Reserve(maxLength + 2);
                    position = 0;
                    if (level.Count++ > 0)
                    {
                        span[0] = (byte)',';
                        span[1] = (byte)' ';
                        position = 2;
                    }

                    endsLine = false;
                    return target;
                }
            }

            span = default;
            position = 0;
            endsLine = false;
            return null;
        }

        /// <summary>
        /// Completes a scalar written through <see cref="TryBeginFastValue" />, ending its line when it has one.
        /// </summary>
        /// <param name="target">The buffer the scalar was written to.</param>
        /// <param name="span">The free space the scalar was written in.</param>
        /// <param name="position">The offset in <paramref name="span" /> just past the scalar.</param>
        /// <param name="endsLine">Whether a line feed follows the scalar.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void EndFastValue(TomlWriterBuffer target, Span<byte> span, int position, bool endsLine)
        {
            if (endsLine)
                span[position++] = (byte)'\n';

            target.Advance(position);
        }

        /// <summary>
        /// Checks that a scalar may be written where the document stands, and writes what precedes it: a table's
        /// pending key and <c>=</c>, an inline table's separator and key, or an inline array's separator.
        /// </summary>
        /// <param name="endsLine">
        /// When this method returns, whether the scalar is the value of a table's <c>key = value</c> line, which a line
        /// feed then ends.
        /// </param>
        /// <returns>
        /// The buffer the scalar is written to; or <see langword="null" /> when the innermost container is buffered,
        /// and the scalar is added to it as a node.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        private TomlWriterBuffer? BeginValue(out bool endsLine)
        {
            int depth = _depth;
            if (depth == 0)
                ThrowRootValue();

            ref Level level = ref _levels[depth - 1];
            switch (level.Kind)
            {
                case LevelKind.InlineMember:
                    // A scalar is on its key's line already.
                    level.Kind = LevelKind.Table;
                    goto case LevelKind.Table;

                case LevelKind.Table:
                {
                    if (!HasPendingKey)
                        ThrowValueWithoutKey();

                    TomlWriterBuffer target = InlineTarget(ref level);
                    FlushComments(target);
                    WritePendingKey(target, ref level);
                    target.Append(" = "u8);
                    ClearPendingKey();
                    endsLine = true;
                    return target;
                }

                case LevelKind.InlineTable:
                {
                    if (!HasPendingKey)
                        ThrowValueWithoutKey();

                    TomlWriterBuffer target = level.Late ? _late : _document;
                    BeginInlineEntry(ref level, target);
                    endsLine = false;
                    return target;
                }

                case LevelKind.InlineArray:
                {
                    TomlWriterBuffer target = level.Late ? _late : _document;
                    BeginInlineElement(ref level, target);
                    endsLine = false;
                    return target;
                }

                case LevelKind.TableArray when level.Count == 0 && _pendingComments is not null:
                    // The array holds a comment and turns out not to be an array of tables.
                    BufferMemberArray(ref level, depth - 1);
                    endsLine = false;
                    return null;

                case LevelKind.PendingArray:
                case LevelKind.TableArray when level.Count == 0:
                {
                    // A scalar first makes the array an inline array.
                    TomlWriterBuffer target = BeginInlineArrayLine(ref level, depth);
                    level.Count = 1;
                    endsLine = false;
                    return target;
                }

                case LevelKind.Buffered:
                    endsLine = false;
                    return null;

                default:
                    // The array's converter writes only tables into it.
                    throw new InvalidOperationException();
            }
        }

        /// <summary>
        /// Adds a scalar to the innermost buffered container, with the buffered writer's checks.
        /// </summary>
        /// <param name="node">The scalar node.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the container is a table with no pending property name.
        /// </exception>
        private void AddBufferedValue(TomlScalarWriterNode node)
        {
            _levels[_depth - 1].Buffered!.AddValue(node);
            BeginNode(node);
        }
    }
}
