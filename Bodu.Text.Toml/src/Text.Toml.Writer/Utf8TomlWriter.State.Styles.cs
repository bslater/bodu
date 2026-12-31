// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.Styles.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    // A value is written in a form of its own in two ways. The writer's own members write a scalar in the form they are
    // given. A member of a type that has a style is written by its converter, which knows nothing of the style, and the
    // text that wrote is then written again in it, as a document with a layout is. Either way a value with no style runs
    // no code it would not run if there were none. A container is written on one line by saying so before it starts.
    private sealed partial class State
    {
        /// <summary>
        /// Writes an integer in a rendered document in the specified base.
        /// </summary>
        /// <param name="value">The integer value.</param>
        /// <param name="format">The base.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteInteger(long value, TomlIntegerFormat format)
        {
            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromInt64(value, format));
                return;
            }

            TomlTextStyler.WriteInteger(target, value, format);
            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Writes a string in a rendered document in the form a style asks for.
        /// </summary>
        /// <param name="value">The string value, holding no unpaired surrogate.</param>
        /// <param name="style">The style.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the document is already complete, when the value would become the document root, or when the
        /// enclosing container is a table with no pending property name.
        /// </exception>
        internal void WriteString(string value, TomlStringStyle style)
        {
            TomlWriterBuffer? target = BeginValue(out bool endsLine);
            if (target is null)
            {
                AddBufferedValue(TomlScalarWriterNode.FromString(value, style));
                return;
            }

            TomlWriterBuffer basic = _restyled ??= new TomlWriterBuffer();
            basic.Begin(0);
            try
            {
                TomlTextEncoder.WriteBasicString(basic, value);
                _ = TomlTextStyler.WriteString(target, basic.WrittenSpan, style, takesLines: endsLine);
            }
            finally
            {
                basic.Release();
            }

            if (endsLine)
                target.Append((byte)'\n');
        }

        /// <summary>
        /// Has the container that starts next written on one line, in a rendered document where it could otherwise be
        /// sections: as the value of a table's pending key, or as the first element of such a value.
        /// </summary>
        /// <remarks>
        /// Anywhere else the container is on one line already, or is an element of an array of tables that has begun.
        /// Nothing is done where the container cannot start, so that its start throws as it always does.
        /// </remarks>
        internal void RequestInline()
        {
            int depth = _depth;
            if (depth == 0 || depth >= MaxDepth)
                return;

            ref Level level = ref _levels[depth - 1];
            if (level.Kind == LevelKind.Table && HasPendingKey)
                level.Kind = LevelKind.InlineMember;
            else if (level.Kind == LevelKind.PendingArray)
                _ = BeginInlineArrayLine(ref level, depth);
        }

        /// <summary>
        /// Has the container that has just started written on one line, when it is a buffered one.
        /// </summary>
        internal void SetInline() =>
            SetInline(FrameAt(Depth - 1));

        /// <summary>
        /// Notes where the text of a member that has a style starts, once its name is written.
        /// </summary>
        /// <param name="style">The style.</param>
        /// <returns>The position <see cref="EndStyle" /> takes.</returns>
        internal StylePosition BeginStyle(TomlStyleAttribute style)
        {
            if (style.Inline)
                RequestInline();

            return new StylePosition(Depth, _document.Length, _late.Length);
        }

        /// <summary>
        /// Gives a member that has been written its style.
        /// </summary>
        /// <param name="style">The style.</param>
        /// <param name="start">The position <see cref="BeginStyle" /> returned.</param>
        internal void EndStyle(TomlStyleAttribute style, StylePosition start)
        {
            // A converter that left a container open, or closed one it did not open, is about to fail.
            if (Depth != start.Depth || start.Depth == 0)
                return;

            if (Rendering)
            {
                ref Level level = ref _levels[_depth - 1];
                if (level.Kind == LevelKind.InlineMember)
                    level.Kind = LevelKind.Table;

                if (level.Kind != LevelKind.Buffered)
                {
                    if (style.IntegerFormat != TomlIntegerFormat.Decimal || style.StringStyle != TomlStringStyle.Basic)
                        RewriteFrom(start, style, wholeLines: level.Kind == LevelKind.Table);

                    return;
                }
            }

            if (FrameAt(start.Depth - 1) is TableFrame { PendingKey: null } frame && frame.Table.Items.Count > 0)
            {
                TomlWriterNode value = frame.Table.Items[^1].Value;
                AddStyle(value, style);
                if (style.Inline)
                    SetInline(value);
            }
        }

        /// <summary>
        /// Marks a buffered container as one written on one line.
        /// </summary>
        /// <param name="frame">The frame of the container; <see langword="null" /> when it is not buffered.</param>
        private static void SetInline(Frame? frame)
        {
            if (frame is TableFrame table)
                table.Table.IsInline = true;
            else if (frame is ArrayFrame array)
                array.Array.IsInline = true;
        }

        /// <summary>
        /// Marks a buffered value as one written on one line, when it is a container.
        /// </summary>
        /// <param name="value">The value.</param>
        private static void SetInline(TomlWriterNode value)
        {
            if (value is TomlTableWriterNode table)
                table.IsInline = true;
            else if (value is TomlArrayWriterNode array)
                array.IsInline = true;
        }

        /// <summary>
        /// Gives a style to a buffered value and everything in it.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="style">The style.</param>
        private static void AddStyle(TomlWriterNode value, TomlStyleAttribute style)
        {
            switch (value)
            {
                case TomlScalarWriterNode scalar:
                    scalar.AddStyle(style.StringStyle, style.IntegerFormat);
                    break;

                case TomlArrayWriterNode array:
                    foreach (TomlWriterNode element in array.Items)
                        AddStyle(element, style);

                    break;

                case TomlTableWriterNode table:
                    foreach (KeyValuePair<string, TomlWriterNode> member in table.Items)
                        AddStyle(member.Value, style);

                    break;
            }
        }

        /// <summary>
        /// Writes the text of the member written last again, in its style.
        /// </summary>
        /// <param name="start">Where the text starts.</param>
        /// <param name="style">The style.</param>
        /// <param name="wholeLines">
        /// Whether the text is whole lines; otherwise, it is a part of the line of an inline container.
        /// </param>
        /// <remarks>
        /// A member is written to the document or to the late lines, never to both, and every position held for the
        /// levels still open is before its text.
        /// </remarks>
        private void RewriteFrom(StylePosition start, TomlStyleAttribute style, bool wholeLines)
        {
            bool late = _late.Length > start.Late;
            TomlWriterBuffer target = late ? _late : _document;
            int offset = late ? start.Late : start.Document;
            ReadOnlySpan<byte> text = target.WrittenSpan[offset..];
            bool lineEnded = _document.Length + _late.Length == _lineEnd;

            TomlWriterBuffer restyled = _restyled ??= new TomlWriterBuffer();
            restyled.Begin(text.Length + (text.Length >> 3));
            try
            {
                if (wholeLines)
                    TomlTextStyler.WriteLines(restyled, text, style.IntegerFormat, style.StringStyle);
                else
                    TomlTextStyler.WriteValues(restyled, text, style.IntegerFormat, style.StringStyle);

                target.Truncate(offset);
                target.Append(restyled.WrittenSpan);
            }
            finally
            {
                restyled.Release();
            }

            // A member whose end took no comment still takes none.
            if (lineEnded)
                EndLine();
        }
    }
}
