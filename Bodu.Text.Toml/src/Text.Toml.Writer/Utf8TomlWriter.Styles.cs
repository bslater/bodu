// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.Styles.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// Writes the start of a table on the line of its key, as <c>key = { a = 1 }</c>, rather than as a section of the
    /// document.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The table ends with <see cref="WriteEndTable" />, and everything in it is on the same line. As the first element
    /// of an array it puts the array on one line too, which an array that holds a table is not when its every element
    /// is one: <c>key = [{ a = 1 }, { a = 2 }]</c> rather than two <c>[[key]]</c> sections.
    /// </para>
    /// <para>
    /// The table is written as <see cref="WriteStartTable()" /> writes it where that makes no difference: as the root
    /// table, and in an array or another table that is on one line already.
    /// </para>
    /// <para>
    /// An inline comment follows the start of the table, as it does for any other, and is written at the end of the
    /// line. A comment inside the table stands above the line.
    /// </para>
    /// </remarks>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the table would exceed the effective maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, or when the enclosing container is a table with no pending
    /// property name.
    /// </exception>
    public readonly void WriteStartInlineTable()
    {
        _state.RequestInline();
        WriteStartTable();
        _state.SetInline();
    }

    /// <summary>
    /// Writes a property name and the start of its table, on the same line, as a pair.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the table would exceed the configured maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, the innermost open container is not a table, another property name
    /// is already pending, or <paramref name="name" /> has already been written to the current table.
    /// </exception>
    public readonly void WriteStartInlineTable(string name)
    {
        WritePropertyName(name);
        WriteStartInlineTable();
    }

    /// <summary>
    /// Writes the start of an array on the line of its key, whatever it holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The array ends with <see cref="WriteEndArray" />. Only an array whose every element is a table is written
    /// otherwise by <see cref="WriteStartArray()" />, which writes <c>[[key]]</c> sections for it; this method writes
    /// <c>key = [{ a = 1 }, { a = 2 }]</c>.
    /// </para>
    /// <para>
    /// An array that holds a comment is still written with one element per line.
    /// </para>
    /// </remarks>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the array would exceed the effective maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the array would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteStartInlineArray()
    {
        _state.RequestInline();
        WriteStartArray();
        _state.SetInline();
    }

    /// <summary>
    /// Writes a property name and the start of its array, on the same line, as a pair.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the array would exceed the configured maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, the innermost open container is not a table, another property name
    /// is already pending, or <paramref name="name" /> has already been written to the current table.
    /// </exception>
    public readonly void WriteStartInlineArray(string name)
    {
        WritePropertyName(name);
        WriteStartInlineArray();
    }

    /// <summary>
    /// Writes a string value in the specified form.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="style">The form. A string it cannot hold is written in one that can.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="style" /> is undefined.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    /// <example>
    /// <code language="csharp">
    ///<![CDATA[
    /// writer.WriteStartTable();
    /// writer.WritePropertyName("root");
    /// writer.WriteString(@"C:\srv", TomlStringStyle.Literal);
    /// writer.WriteEndTable();
    ///
    /// // root = 'C:\srv'
    ///]]>
    /// </code>
    /// </example>
    public readonly void WriteString(string value, TomlStringStyle style)
    {
        ThrowHelper.ThrowIfNull(value);
        ThrowHelper.ThrowIfEnumValueIsUndefined(style);
        ThrowIfUnpairedSurrogate(value);

        State state = _state;
        if (state.Rendering)
            state.WriteString(value, style);
        else
            EmitScalar(TomlScalarWriterNode.FromString(value, style));
    }

    /// <summary>
    /// Writes a property name and string value, in the specified form, as a pair.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <param name="value">The string value.</param>
    /// <param name="style">The form. A string it cannot hold is written in one that can.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> or <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> or <paramref name="value" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="style" /> is undefined.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, the innermost open container is not a table, another property name
    /// is already pending, or <paramref name="name" /> has already been written to the current table.
    /// </exception>
    public readonly void WriteString(string name, string value, TomlStringStyle style)
    {
        WritePropertyName(name);
        WriteString(value, style);
    }

    /// <summary>
    /// Writes a 64-bit signed integer value in the specified base.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <param name="format">
    /// The base. A negative integer is written in decimal whatever it is, since TOML has no sign in the others.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="format" /> is undefined.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteInteger(long value, TomlIntegerFormat format)
    {
        ThrowHelper.ThrowIfEnumValueIsUndefined(format);

        State state = _state;
        if (state.Rendering)
            state.WriteInteger(value, format);
        else
            EmitScalar(TomlScalarWriterNode.FromInt64(value, format));
    }

    /// <summary>
    /// Writes a property name and integer value, in the specified base, as a pair.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <param name="value">The integer value.</param>
    /// <param name="format">The base. A negative integer is written in decimal whatever it is.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="format" /> is undefined.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, the innermost open container is not a table, another property name
    /// is already pending, or <paramref name="name" /> has already been written to the current table.
    /// </exception>
    public readonly void WriteInteger(string name, long value, TomlIntegerFormat format)
    {
        WritePropertyName(name);
        WriteInteger(value, format);
    }

    /// <summary>
    /// Begins a member that has a style, once its name is written and before its converter writes its value.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <returns>The position <see cref="EndStyle" /> takes.</returns>
    internal readonly StylePosition BeginStyle(TomlStyleAttribute style) =>
        _state.BeginStyle(style);

    /// <summary>
    /// Gives a member that has been written its style.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <param name="start">The position <see cref="BeginStyle" /> returned.</param>
    internal readonly void EndStyle(TomlStyleAttribute style, StylePosition start) =>
        _state.EndStyle(style, start);
}
