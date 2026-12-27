// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlCanonicalWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Serializes the in-memory value tree assembled by <see cref="Utf8TomlWriter" /> to canonical TOML, emitting UTF-8
/// bytes directly: a table's scalar and array members are emitted first as <c>key = value</c> lines, then its
/// sub-tables under <c>[header]</c> sections and its arrays of tables under <c>[[header]]</c> sections, depth-first in
/// document order.
/// </summary>
/// <remarks>
/// <para>
/// Whether a table becomes a <c>[header]</c> block or an inline <c>{ … }</c> depends on where it sits in the finished
/// document, so emission is layout-driven rather than incremental: a sub-table member of a table surfaces as a header
/// block, whereas a table that appears as an array element is written inline. Arrays of non-table values are inline (
/// <c>[1, 2, 3]</c>); an array whose every element is a table surfaces as a run of <c>[[header]]</c> blocks.
/// </para>
/// <para>
/// Keys are bare when they match the bare-key grammar (<c>[A-Za-z0-9_-]+</c>) and basic-quoted otherwise. Strings are
/// basic-quoted with escaping; integers are decimal; floats render <c>inf</c>, <c>-inf</c>, and <c>nan</c> and
/// otherwise use their shortest round-trippable spelling with a guaranteed fractional point or exponent; date-times use
/// the RFC 3339 form matching their kind. All value formatting uses <see cref="CultureInfo.InvariantCulture" />, and
/// every formatted value is ASCII, so the bytes are written without a UTF-16 intermediate.
/// </para>
/// </remarks>
internal static class TomlCanonicalWriter
{
    /// <summary>The number of 100-nanosecond ticks in one second, used to extract the fractional-second portion of a time.</summary>
    private const long TicksPerSecond = 10_000_000L;

    /// <summary>The number of spaces an element of an array written over several lines is indented by for each array it is in.</summary>
    internal const int IndentSize = 4;

    /// <summary>
    /// Writes a document: the comments of its root table, if it has any above it, then the table's contents.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="root">The root table.</param>
    /// <remarks>
    /// The root table has no line of its own, so its inline comment follows the comments above it. A blank line
    /// separates them from the comments of the first key or table.
    /// </remarks>
    internal static void WriteDocument(ref TomlUtf8Emitter emitter, TomlTableWriterNode root)
    {
        if (root.Comments is { } comments)
        {
            WriteCommentLines(ref emitter, comments.Leading, 0);
            if (comments.Inline is { } inline)
                WriteCommentLine(ref emitter, inline, 0);

            if (root.Items.Count > 0 || comments.Trailing is not null)
                WriteBlankLine(ref emitter);

            emitter.BeginContent();
        }

        WriteTableBody(ref emitter, root, []);
    }

    /// <summary>
    /// Writes the contents of a table to canonical TOML: inline key/value lines first, then sub-table and
    /// array-of-tables sections.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="table">The table to write.</param>
    /// <param name="path">
    /// The dotted header path of the table, empty for the document root. The list is shared through the recursion -
    /// each section pushes its key before descending and pops it after - so no per-section path copy is made.
    /// </param>
    /// <remarks>
    /// A member is emitted inline when it is a scalar, a sub-table written as an inline one, or an array that is not an
    /// array of tables; it is emitted as a section when it is any other sub-table or an array of tables. Inline members
    /// are written before any section so that no key/value line is orphaned beneath a later <c>[header]</c>. The two
    /// passes over <see cref="TomlTableWriterNode.Items" /> replace partition lists: the first emits inline members,
    /// the second the sections. The table's own trailing comments come last, after a blank line when a section would
    /// otherwise seem to hold them.
    /// </remarks>
    internal static void WriteTableBody(ref TomlUtf8Emitter emitter, TomlTableWriterNode table, List<string> path)
    {
        foreach (KeyValuePair<string, TomlWriterNode> entry in table.Items)
        {
            if (!IsSection(entry.Value))
                WriteLine(ref emitter, entry.Key, entry.Value);
        }

        bool hasSection = false;
        foreach (KeyValuePair<string, TomlWriterNode> entry in table.Items)
        {
            if (!IsSection(entry.Value))
                continue;

            hasSection = true;
            path.Add(entry.Key);

            if (entry.Value is TomlTableWriterNode subTable)
            {
                WriteBlankLine(ref emitter);
                WriteHeaderLine(ref emitter, path, arrayOfTables: false, subTable.Comments);
                WriteTableBody(ref emitter, subTable, path);
            }
            else
            {
                WriteArrayOfTables(ref emitter, (TomlArrayWriterNode)entry.Value, path, default);
            }

            path.RemoveAt(path.Count - 1);
        }

        if (table.Comments?.Trailing is { } trailing)
        {
            if (hasSection)
                WriteBlankLine(ref emitter);

            WriteCommentLines(ref emitter, trailing, 0);
        }
    }

    /// <summary>
    /// Writes a member of a table as a <c>key = value</c> line, with the comments above it and at its end.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="key">The member's key.</param>
    /// <param name="value">The member's value.</param>
    internal static void WriteLine(ref TomlUtf8Emitter emitter, string key, TomlWriterNode value)
    {
        TomlComments? comments = value.Comments;
        WriteCommentLines(ref emitter, comments?.Leading, 0);
        if (value is TomlScalarWriterNode scalar)
        {
            WriteKey(ref emitter, key);
            emitter.Append(" = "u8);
            if (scalar.Styles != 0)
                WriteStyledScalar(ref emitter, scalar, takesLines: true);
            else
                WriteScalar(ref emitter, scalar);
        }
        else
        {
            if (value is TomlTableWriterNode table)
                WriteInlineTableComments(ref emitter, table, 0);

            WriteKey(ref emitter, key);
            emitter.Append(" = "u8);
            WriteInlineValue(ref emitter, value, 0);
        }

        WriteEndOfLine(ref emitter, comments?.Inline);
    }

    /// <summary>
    /// Writes an array of tables as a run of <c>[[header]]</c> sections.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="array">The array, whose every element is a table.</param>
    /// <param name="path">The dotted header path of the array.</param>
    /// <param name="above">
    /// Comment lines already encoded, to write above the comments of the array; empty when there are none.
    /// </param>
    /// <remarks>
    /// The array has no line of its own, so the comments above it are written above its first header, before those of
    /// its first element.
    /// </remarks>
    internal static void WriteArrayOfTables(ref TomlUtf8Emitter emitter, TomlArrayWriterNode array, List<string> path, scoped ReadOnlySpan<byte> above)
    {
        List<string>? leading = array.Comments?.Leading;
        foreach (TomlWriterNode element in array.Items)
        {
            WriteBlankLine(ref emitter);
            emitter.Append(above);
            WriteCommentLines(ref emitter, leading, 0);
            WriteHeaderLine(ref emitter, path, arrayOfTables: true, element.Comments);
            WriteTableBody(ref emitter, (TomlTableWriterNode)element, path);
            above = default;
            leading = null;
        }

        if (array.Comments?.Trailing is { } trailing)
        {
            WriteBlankLine(ref emitter);
            WriteCommentLines(ref emitter, trailing, 0);
        }
    }

    /// <summary>
    /// Writes the header line of a section, with the comments above it and at its end.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="path">The dotted key path of the header.</param>
    /// <param name="arrayOfTables">
    /// <see langword="true" /> to write an <c>[[array-of-tables]]</c> header; otherwise a <c>[table]</c> header.
    /// </param>
    /// <param name="comments">The comments of the table, or <see langword="null" /> when it has none.</param>
    private static void WriteHeaderLine(ref TomlUtf8Emitter emitter, List<string> path, bool arrayOfTables, TomlComments? comments)
    {
        WriteCommentLines(ref emitter, comments?.Leading, 0);
        emitter.Append(arrayOfTables ? "[["u8 : "["u8);
        for (int i = 0; i < path.Count; i++)
        {
            if (i > 0)
                emitter.Append((byte)'.');

            WriteKey(ref emitter, path[i]);
        }

        emitter.Append(arrayOfTables ? "]]"u8 : "]"u8);
        WriteEndOfLine(ref emitter, comments?.Inline);
    }

    /// <summary>
    /// Writes the blank line that separates a section, or the comments after the last one, from the content above it.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    private static void WriteBlankLine(ref TomlUtf8Emitter emitter)
    {
        if (emitter.HasContent)
            emitter.Append((byte)'\n');
    }

    /// <summary>
    /// Writes comments, each on a line of its own.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="comments">The comments, or <see langword="null" /> when there are none.</param>
    /// <param name="indent">The number of spaces before each.</param>
    private static void WriteCommentLines(ref TomlUtf8Emitter emitter, List<string>? comments, int indent)
    {
        if (comments is null)
            return;

        foreach (string comment in comments)
            WriteCommentLine(ref emitter, comment, indent);
    }

    /// <summary>
    /// Writes a comment on a line of its own.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="comment">The comment.</param>
    /// <param name="indent">The number of spaces before it.</param>
    private static void WriteCommentLine(ref TomlUtf8Emitter emitter, string comment, int indent)
    {
        emitter.AppendSpaces(indent);
        emitter.Append((byte)'#');
        emitter.AppendText(comment);
        emitter.Append((byte)'\n');
    }

    /// <summary>
    /// Ends a line, after its inline comment when it has one.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="comment">The comment, or <see langword="null" /> when there is none.</param>
    private static void WriteEndOfLine(ref TomlUtf8Emitter emitter, string? comment)
    {
        if (comment is not null)
        {
            emitter.Append(" #"u8);
            emitter.AppendText(comment);
        }

        emitter.Append((byte)'\n');
    }

    /// <summary>
    /// Indicates whether a member of a table is written as sections rather than on a line.
    /// </summary>
    /// <param name="value">The member's value.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is an array of tables, or a table that was not written as
    /// an inline one; otherwise, <see langword="false" />.
    /// </returns>
    private static bool IsSection(TomlWriterNode value) =>
        value is TomlTableWriterNode table ? !table.IsInline : IsArrayOfTables(value);

    /// <summary>
    /// Indicates whether a value is a non-empty array whose every element is a table, and which was not written as an
    /// inline one, nor any table in it.
    /// </summary>
    /// <param name="value">The value to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is an array of tables; otherwise,
    /// <see langword="false" />.
    /// </returns>
    internal static bool IsArrayOfTables(TomlWriterNode value)
    {
        if (value is not TomlArrayWriterNode array || array.Items.Count == 0 || array.IsInline)
            return false;

        foreach (TomlWriterNode element in array.Items)
        {
            if (element is not TomlTableWriterNode { IsInline: false })
                return false;
        }

        return true;
    }

    /// <summary>
    /// Writes a value in its inline form, dispatching on the node kind, without the comments above it and at the end of
    /// its line.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="depth">The number of arrays the value is in.</param>
    /// <exception cref="NotSupportedException">Thrown when the value is of an unrecognized node kind.</exception>
    internal static void WriteInlineValue(ref TomlUtf8Emitter emitter, TomlWriterNode value, int depth)
    {
        switch (value)
        {
            case TomlScalarWriterNode { Styles: not 0 } scalar:
                WriteStyledScalar(ref emitter, scalar, takesLines: false);
                break;
            case TomlScalarWriterNode scalar:
                WriteScalar(ref emitter, scalar);
                break;
            case TomlArrayWriterNode array:
                WriteInlineArray(ref emitter, array, depth);
                break;
            case TomlTableWriterNode table:
                WriteInlineTable(ref emitter, table, depth);
                break;
            default:
                throw new NotSupportedException();
        }
    }

    /// <summary>
    /// Writes a scalar value in its canonical TOML form, selected by its token type.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="scalar">The scalar to write.</param>
    private static void WriteScalar(ref TomlUtf8Emitter emitter, TomlScalarWriterNode scalar)
    {
        Span<char> buffer = stackalloc char[40];
        int written;

        switch (scalar.TokenType)
        {
            case TomlTokenType.String:
                WriteBasicString(ref emitter, scalar.AsString());
                break;

            case TomlTokenType.Integer:
                _ = scalar.AsInt64().TryFormat(buffer, out written, default, CultureInfo.InvariantCulture);
                emitter.AppendAscii(buffer[..written]);
                break;

            case TomlTokenType.Float:
                WriteFloat(ref emitter, scalar.AsDouble());
                break;

            case TomlTokenType.Boolean:
                emitter.Append(scalar.AsBoolean() ? "true"u8 : "false"u8);
                break;

            case TomlTokenType.OffsetDateTime:
                WriteOffsetDateTime(ref emitter, scalar.AsDateTimeOffset());
                break;

            case TomlTokenType.LocalDateTime:
                DateTime localDateTime = scalar.AsDateTime();
                _ = localDateTime.TryFormat(buffer, out written, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
                emitter.AppendAscii(buffer[..written]);
                WriteFraction(ref emitter, localDateTime.Ticks);
                break;

            case TomlTokenType.LocalDate:
                _ = scalar.AsDateOnly().TryFormat(buffer, out written, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                emitter.AppendAscii(buffer[..written]);
                break;

            default:
                TimeOnly localTime = scalar.AsTimeOnly();
                _ = localTime.TryFormat(buffer, out written, "HH:mm:ss", CultureInfo.InvariantCulture);
                emitter.AppendAscii(buffer[..written]);
                WriteFraction(ref emitter, localTime.Ticks);
                break;
        }
    }

    /// <summary>
    /// Writes a string or an integer in the first of its styles that can hold it, or as <see cref="WriteScalar" /> does
    /// when none can.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="scalar">The scalar to write, which has a style.</param>
    /// <param name="takesLines">
    /// Whether the scalar is the value of a <c>key = value</c> line, and so can take more than one line.
    /// </param>
    private static void WriteStyledScalar(ref TomlUtf8Emitter emitter, TomlScalarWriterNode scalar, bool takesLines)
    {
        if (scalar.TokenType == TomlTokenType.Integer)
        {
            Span<byte> digits = stackalloc byte[TomlTextStyler.MaxIntegerLength];
            int length = TomlTextStyler.FormatInteger(digits, scalar.AsInt64(), (TomlIntegerFormat)(scalar.Styles & 3));
            emitter.Append(digits[..length]);
            return;
        }

        var basic = new TomlWriterBuffer();
        var styled = new TomlWriterBuffer();
        basic.Begin(TomlWriterBuffer.RetainedCapacity + 1);
        styled.Begin(TomlWriterBuffer.RetainedCapacity + 1);
        try
        {
            TomlTextEncoder.WriteBasicString(basic, scalar.AsString());
            for (int styles = scalar.Styles; styles != 0; styles >>= 2)
            {
                styled.Truncate(0);
                if (TomlTextStyler.WriteString(styled, basic.WrittenSpan, (TomlStringStyle)(styles & 3), takesLines))
                    break;
            }

            emitter.Append(styled.WrittenSpan);
        }
        finally
        {
            basic.Release();
            styled.Release();
        }
    }

    /// <summary>
    /// Writes an array in inline form, as <c>[v1, v2, v3]</c>, or over several lines when it holds a comment.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="array">The array to write.</param>
    /// <param name="depth">The number of arrays the array is in.</param>
    private static void WriteInlineArray(ref TomlUtf8Emitter emitter, TomlArrayWriterNode array, int depth)
    {
        if (array.IsCommented)
        {
            WriteCommentedArray(ref emitter, array, depth);
            return;
        }

        emitter.Append((byte)'[');
        for (int i = 0; i < array.Items.Count; i++)
        {
            if (i > 0)
                emitter.Append(", "u8);

            WriteInlineValue(ref emitter, array.Items[i], depth + 1);
        }

        emitter.Append((byte)']');
    }

    /// <summary>
    /// Writes an array that holds a comment, with a line for each element and comment.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="array">The array to write.</param>
    /// <param name="depth">The number of arrays the array is in.</param>
    /// <remarks>
    /// An element's comments are written above it and after its comma. A line is indented by the arrays the element is
    /// in, whether they take one line or several, so the layout of an array depends on nothing outside it.
    /// </remarks>
    private static void WriteCommentedArray(ref TomlUtf8Emitter emitter, TomlArrayWriterNode array, int depth)
    {
        int indent = (depth + 1) * IndentSize;
        emitter.Append("[\n"u8);
        foreach (TomlWriterNode element in array.Items)
        {
            WriteCommentLines(ref emitter, element.Comments?.Leading, indent);
            if (element is TomlTableWriterNode table)
                WriteInlineTableComments(ref emitter, table, indent);

            emitter.AppendSpaces(indent);
            WriteInlineValue(ref emitter, element, depth + 1);
            emitter.Append((byte)',');
            WriteEndOfLine(ref emitter, element.Comments?.Inline);
        }

        WriteCommentLines(ref emitter, array.Comments?.Trailing, indent);
        emitter.AppendSpaces(indent - IndentSize);
        emitter.Append((byte)']');
    }

    /// <summary>
    /// Writes the comments inside a table that is written inline, which cannot hold them, above the array element the
    /// table is or is in.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="table">The table.</param>
    /// <param name="indent">The number of spaces before each comment.</param>
    /// <remarks>
    /// TOML v1.0.0 allows no line break in an inline table other than inside a value. The comments inside an array the
    /// table holds are therefore written in that array, and every other one here, in the order of the members.
    /// </remarks>
    private static void WriteInlineTableComments(ref TomlUtf8Emitter emitter, TomlTableWriterNode table, int indent)
    {
        foreach (KeyValuePair<string, TomlWriterNode> entry in table.Items)
        {
            if (entry.Value.Comments is { } comments)
            {
                WriteCommentLines(ref emitter, comments.Leading, indent);
                if (comments.Inline is { } inline)
                    WriteCommentLine(ref emitter, inline, indent);
            }

            if (entry.Value is TomlTableWriterNode inner)
                WriteInlineTableComments(ref emitter, inner, indent);
        }

        WriteCommentLines(ref emitter, table.Comments?.Trailing, indent);
    }

    /// <summary>
    /// Writes a table in inline form as <c>{ k = v, k2 = v2 }</c>, or <c>{}</c> when the table is empty.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="table">The table to write.</param>
    /// <param name="depth">The number of arrays the table is in.</param>
    private static void WriteInlineTable(ref TomlUtf8Emitter emitter, TomlTableWriterNode table, int depth)
    {
        if (table.Items.Count == 0)
        {
            emitter.Append("{}"u8);
            return;
        }

        emitter.Append("{ "u8);
        bool first = true;
        foreach (KeyValuePair<string, TomlWriterNode> pair in table.Items)
        {
            if (!first)
                emitter.Append(", "u8);

            first = false;
            WriteKey(ref emitter, pair.Key);
            emitter.Append(" = "u8);
            WriteInlineValue(ref emitter, pair.Value, depth);
        }

        emitter.Append(" }"u8);
    }

    /// <summary>
    /// Writes a single key as a bare key when possible, or as a quoted basic string otherwise.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="key">The key to write.</param>
    private static void WriteKey(ref TomlUtf8Emitter emitter, string key)
    {
        if (IsBareKey(key))
            emitter.AppendAscii(key);
        else
            WriteBasicString(ref emitter, key);
    }

    /// <summary>
    /// Indicates whether a key is a non-empty bare key composed solely of <c>A-Za-z0-9_-</c>.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="key" /> may be written without quoting; otherwise,
    /// <see langword="false" />.
    /// </returns>
    private static bool IsBareKey(string key)
    {
        if (key.Length == 0)
            return false;

        foreach (char c in key)
        {
            if (!((c is >= 'A' and <= 'Z') || (c is >= 'a' and <= 'z') || (c is >= '0' and <= '9') || c == '_' || c == '-'))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Writes a string as a basic (double-quoted) TOML string, escaping control and reserved characters and encoding
    /// the remainder as UTF-8.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="value">The string value to write.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="value" /> contains an unpaired surrogate.
    /// </exception>
    private static void WriteBasicString(ref TomlUtf8Emitter emitter, string value)
    {
        emitter.Append((byte)'"');

        // Reused across iterations for the \uXXXX escape of control characters; hoisted out of the loop so the
        // stackalloc runs once rather than on every control character (CA2014).
        Span<char> hex = stackalloc char[4];

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    throw UnpairedSurrogateError();

                emitter.Append(new Rune(c, value[++i]));
                continue;
            }

            if (char.IsLowSurrogate(c))
                throw UnpairedSurrogateError();

            switch (c)
            {
                case '"': emitter.Append("\\\""u8); break;
                case '\\': emitter.Append("\\\\"u8); break;
                case '\b': emitter.Append("\\b"u8); break;
                case '\t': emitter.Append("\\t"u8); break;
                case '\n': emitter.Append("\\n"u8); break;
                case '\f': emitter.Append("\\f"u8); break;
                case '\r': emitter.Append("\\r"u8); break;
                default:
                    if (c < 0x20 || c == 0x7F)
                    {
                        _ = ((int)c).TryFormat(hex, out _, "X4", CultureInfo.InvariantCulture);
                        emitter.Append("\\u"u8);
                        emitter.AppendAscii(hex);
                    }
                    else if (c < 0x80)
                    {
                        emitter.Append((byte)c);
                    }
                    else
                    {
                        emitter.Append(new Rune(c));
                    }

                    break;
            }
        }

        emitter.Append((byte)'"');
    }

    /// <summary>
    /// Creates the exception thrown when a key or string value contains an unpaired surrogate.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException UnpairedSurrogateError() =>
        new(TomlResourceStrings.Format_Invalid_TomlUnpairedSurrogate);

    /// <summary>
    /// Writes a double as a valid TOML float, ensuring a fractional point or exponent and the special sentinels.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="value">The value to write.</param>
    /// <remarks>
    /// The shortest round-trippable spelling is taken from the <c>"R"</c> format; a <c>.0</c> suffix is appended when
    /// the result has neither a decimal point nor an exponent so that it reads back as a float rather than an integer.
    /// </remarks>
    private static void WriteFloat(ref TomlUtf8Emitter emitter, double value)
    {
        if (double.IsNaN(value))
        {
            emitter.Append("nan"u8);
            return;
        }

        if (double.IsPositiveInfinity(value))
        {
            emitter.Append("inf"u8);
            return;
        }

        if (double.IsNegativeInfinity(value))
        {
            emitter.Append("-inf"u8);
            return;
        }

        Span<char> buffer = stackalloc char[40];
        _ = value.TryFormat(buffer, out int written, "R", CultureInfo.InvariantCulture);

        ReadOnlySpan<char> text = buffer[..written];
        emitter.AppendAscii(text);
        if (text.IndexOf('.') < 0 && text.IndexOf('e') < 0 && text.IndexOf('E') < 0)
            emitter.Append(".0"u8);
    }

    /// <summary>
    /// Writes an offset date-time in RFC 3339 form, using <c>Z</c> for a zero offset.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="value">The value to write.</param>
    private static void WriteOffsetDateTime(ref TomlUtf8Emitter emitter, DateTimeOffset value)
    {
        Span<char> buffer = stackalloc char[40];
        _ = value.TryFormat(buffer, out int written, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        emitter.AppendAscii(buffer[..written]);
        WriteFraction(ref emitter, value.Ticks);

        if (value.Offset == TimeSpan.Zero)
        {
            emitter.Append((byte)'Z');
        }
        else
        {
            emitter.Append(value.Offset < TimeSpan.Zero ? (byte)'-' : (byte)'+');
            _ = value.Offset.Duration().TryFormat(buffer, out written, "hh':'mm", CultureInfo.InvariantCulture);
            emitter.AppendAscii(buffer[..written]);
        }
    }

    /// <summary>
    /// Writes the fractional-second portion of a tick count, or nothing when there is none.
    /// </summary>
    /// <param name="emitter">The destination emitter.</param>
    /// <param name="ticks">The tick count.</param>
    private static void WriteFraction(ref TomlUtf8Emitter emitter, long ticks)
    {
        long fraction = ticks % TicksPerSecond;
        if (fraction == 0)
            return;

        Span<char> digits = stackalloc char[7];
        _ = fraction.TryFormat(digits, out _, "D7", CultureInfo.InvariantCulture);

        int length = 7;
        while (length > 1 && digits[length - 1] == '0')
            length--;

        emitter.Append((byte)'.');
        emitter.AppendAscii(digits[..length]);
    }
}
