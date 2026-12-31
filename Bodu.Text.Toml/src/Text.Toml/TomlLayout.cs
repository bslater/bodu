// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayout.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml;

/// <summary>
/// Describes how a TOML document is laid out where TOML offers a choice: its indentation, how wide a line may become,
/// which strings are written without escapes, which tables are written inline, and what ends a line.
/// </summary>
/// <remarks>
/// <para>
/// A layout is given to the serializer through <see cref="TomlSerializerOptions.Layout" /> and to a writer through
/// <see cref="Writer.TomlWriterOptions.Layout" />. It changes the text of a document and never what the text says: a
/// document reads back the same, comments included, whatever its layout, and is valid under both TOML v1.0.0 and
/// v1.1.0. A layout with every property at its default gives the normalized text a writer without a layout gives.
/// </para>
/// <para>
/// The layout is applied to the finished document, in a pass over its text, so a write with a layout takes longer than
/// one without. A write without one is not affected.
/// </para>
/// <para>
/// Instances are immutable, and one can be used by any number of writers and threads at once.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var options = new TomlSerializerOptions
/// {
///     Layout = new TomlLayout
///     {
///         IndentSize = 2,
///         MaxArrayWidth = 80,
///         MaxInlineTableWidth = 60,
///         LiteralStrings = true,
///     },
/// };
///
/// string toml = TomlSerializer.Serialize(config, options);
/// // [server]
/// // root = 'C:\srv\www'
/// // limits = { cpu = 4, memory = 8192 }
/// //
/// //   [server.logging]
/// //   ...
///]]>
/// </code>
/// </example>
public sealed record TomlLayout
{
    /// <summary>The largest <see cref="IndentSize" />.</summary>
    private const int MaxIndentSize = 32;

    /// <summary>The number of spaces each level of tables is indented by.</summary>
    private readonly int _indentSize;

    /// <summary>The widest line an array may be written on, or zero for no limit.</summary>
    private readonly int _maxArrayWidth;

    /// <summary>The widest line a table may be written inline on, or zero to write none.</summary>
    private readonly int _maxInlineTableWidth;

    /// <summary>The line break.</summary>
    private readonly string _newLine = "\n";

    /// <summary>
    /// Gets the number of spaces a table is indented by for each table that encloses it.
    /// </summary>
    /// <value>The number of spaces, from 0 to 32; the default is 0, which indents nothing.</value>
    /// <remarks>
    /// The header of a table and its lines start at the same column, and the root table and the tables directly within
    /// it are never indented. The elements of an array written one to a line are indented by this many spaces more than
    /// the array, or by four when this is 0.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is less than 0 or greater than 32.
    /// </exception>
    public int IndentSize
    {
        get => _indentSize;
        init
        {
            ThrowHelper.ThrowIfOutOfRange(value, 0, MaxIndentSize);
            _indentSize = value;
        }
    }

    /// <summary>
    /// Gets the widest line, in characters, that an array is written on; an array that would take a wider one is
    /// written with one element to a line.
    /// </summary>
    /// <value>
    /// The number of characters, counting the indentation and the key but not a comment at the end of the line; the
    /// default is 0, which sets no limit.
    /// </value>
    /// <remarks>
    /// An array within an array is broken up in the same way when its own line would be too wide. An array within an
    /// inline table stays on the table's line. An array of tables is written as <c>[[header]]</c> sections, which this
    /// does not affect.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
    public int MaxArrayWidth
    {
        get => _maxArrayWidth;
        init
        {
            ThrowHelper.ThrowIfNegative(value);
            _maxArrayWidth = value;
        }
    }

    /// <summary>
    /// Gets the widest line, in characters, that a table is written inline on, as <c>key = { a = 1, b = 2 }</c>; a
    /// table that would take a wider one keeps its <c>[header]</c> section.
    /// </summary>
    /// <value>
    /// The number of characters, counting the indentation and the key; the default is 0, which writes no table inline.
    /// </value>
    /// <remarks>
    /// <para>
    /// A table is written inline when all of it fits, so one that holds another is written inline together with it or
    /// not at all. A table that holds an array of tables, a comment or a string of several lines keeps its section, as
    /// does the table that is an element of an array of tables.
    /// </para>
    /// <para>
    /// The inline tables of a table follow its other lines, in the order they were written. TOML does not order the
    /// keys of a table.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
    public int MaxInlineTableWidth
    {
        get => _maxInlineTableWidth;
        init
        {
            ThrowHelper.ThrowIfNegative(value);
            _maxInlineTableWidth = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether a string that holds a backslash or a quotation mark is written as a literal
    /// string, <c>'C:\temp'</c>, where nothing is escaped.
    /// </summary>
    /// <value>
    /// <see langword="true" /> to write such a string between apostrophes when that form can hold it; otherwise,
    /// <see langword="false" />. The default is <see langword="false" />.
    /// </value>
    /// <remarks>
    /// A literal string cannot hold an apostrophe or a control character other than a tab, so a string that has one
    /// keeps its quotation marks and escapes. Keys keep them too.
    /// </remarks>
    public bool LiteralStrings { get; init; }

    /// <summary>
    /// Gets a value indicating whether a string that holds a line feed is written on several lines, between groups of
    /// three quotation marks.
    /// </summary>
    /// <value>
    /// <see langword="true" /> to write such a string on several lines; otherwise, <see langword="false" />. The
    /// default is <see langword="false" />.
    /// </value>
    /// <remarks>
    /// <para>
    /// This applies to a string that is the value of a <c>key = value</c> line, not to one in an array or an inline
    /// table. With <see cref="LiteralStrings" /> set as well, a string that also holds a backslash or a quotation mark
    /// is written between groups of three apostrophes when that form can hold it.
    /// </para>
    /// <para>
    /// The line feeds are part of the string, so they are written as line feeds whatever <see cref="NewLine" /> is. A
    /// string that holds a carriage return stays on one line, where an editor cannot change which line breaks it has.
    /// </para>
    /// </remarks>
    public bool MultiLineStrings { get; init; }

    /// <summary>
    /// Gets the line break that ends each line.
    /// </summary>
    /// <value>
    /// A line feed, <c>"\n"</c>, or a carriage return and a line feed, <c>"\r\n"</c>; the default is a line feed on
    /// every platform.
    /// </value>
    /// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is neither <c>"\n"</c> nor <c>"\r\n"</c>, the only line breaks TOML has.
    /// </exception>
    public string NewLine
    {
        get => _newLine;
        init
        {
            ThrowHelper.ThrowIfNull(value);
            if (value is not ("\n" or "\r\n")) throw new ArgumentOutOfRangeException(nameof(value), TomlResourceStrings.Arg_OutOfRange_LayoutNewLine);

            _newLine = value;
        }
    }
}
