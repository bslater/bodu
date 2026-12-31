// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlElement.WriteTo.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Document;

/// <summary>
/// Provides the <see cref="WriteTo" /> surface of <see cref="TomlElement" />, which re-serializes an element's value to
/// a <see cref="Utf8TomlWriter" />.
/// </summary>
public readonly partial struct TomlElement
{
    /// <summary>
    /// Writes this element's value to the supplied writer at the writer's current position.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this element is the default value and belongs to no document.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when the owning document has been disposed.</exception>
    /// <remarks>
    /// A scalar element writes its decoded value, an array writes its elements in order, and a table writes its
    /// key/value pairs in stored order. The writer's own state machine governs where a value may be written, so a
    /// non-table element cannot be written at a TOML document root.
    /// </remarks>
    public void WriteTo(Utf8TomlWriter writer)
    {
        if (_document is null)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_DefaultElement);

        switch (ValueKind)
        {
            case TomlValueKind.String:
                // Text without escapes is the source's own bytes, which the writer copies when it can hold them as they are.
                if (_document.TryGetUnescapedString(_index, out ReadOnlySpan<byte> utf8Text))
                    writer.WriteString(utf8Text);
                else
                    writer.WriteString(GetString());

                return;

            case TomlValueKind.Integer:
                writer.WriteInteger(GetInt64());
                return;

            case TomlValueKind.Float:
                writer.WriteFloat(GetDouble());
                return;

            case TomlValueKind.Boolean:
                writer.WriteBoolean(GetBoolean());
                return;

            case TomlValueKind.OffsetDateTime:
                writer.WriteOffsetDateTime(GetDateTimeOffset());
                return;

            case TomlValueKind.LocalDateTime:
                writer.WriteLocalDateTime(GetDateTime());
                return;

            case TomlValueKind.LocalDate:
                writer.WriteLocalDate(GetDateOnly());
                return;

            case TomlValueKind.LocalTime:
                writer.WriteLocalTime(GetTimeOnly());
                return;

            case TomlValueKind.Array:
                // Said before the first element, so that a writer rendering the document writes each table as it arrives,
                // rather than buffering the array until it ends in case another kind of value followed.
                if (HoldsOnlyTables())
                    writer.WriteStartArrayOfTables();
                else
                    writer.WriteStartArray();

                foreach (TomlElement element in EnumerateArray())
                    element.WriteTo(writer);

                writer.WriteEndArray();
                return;

            default:
                bool isDocument = writer.BeginDocument();
                writer.WriteStartTable();
                foreach (TomlProperty property in EnumerateObject())
                {
                    // The parse rejected a repeated key, so the names of a table differ.
                    writer.WriteDistinctPropertyName(property.Name);
                    property.Value.WriteTo(writer);
                }

                writer.WriteEndTable();
                if (isDocument)
                    writer.EndDocument();

                return;
        }
    }

    /// <summary>
    /// Determines whether this element, an array, holds at least one element and nothing but tables, which makes it an
    /// array of tables.
    /// </summary>
    /// <returns><see langword="true" /> when every element of a non-empty array is a table.</returns>
    private bool HoldsOnlyTables()
    {
        int row = _document.FirstChildRow(_index);
        if (row < 0)
            return false;

        for (; row >= 0; row = _document.NextSiblingRow(row))
        {
            if (_document.GetKind(row) != TomlValueKind.Table)
                return false;
        }

        return true;
    }
}
