// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedQuotingReference.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Delimited.Writer;

/// <summary>
/// Provides the quoting rules <see cref="Utf8DelimitedWriter" /> applied before its rules became shared static methods
/// and its quoted fields were written run by run, kept as the oracle that the current writer and the serializer's row
/// encoder are held to.
/// </summary>
internal static class DelimitedQuotingReference
{
    /// <summary>
    /// Returns the bytes the writer writes for a row: its fields, each quoted when it must be, between delimiters, and
    /// the line break that ends the row.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="options">The dialect.</param>
    /// <param name="rowWritten"><see langword="true" /> if a row has already been written to the document.</param>
    /// <returns>The row's bytes.</returns>
    public static byte[] RowBytes(IReadOnlyList<string> fields, DelimitedWriterOptions options, bool rowWritten)
    {
        var bytes = new List<byte>();
        for (int i = 0; i < fields.Count; i++)
        {
            if (i > 0)
                bytes.Add((byte)options.EffectiveDelimiter);

            bytes.AddRange(Encoding.UTF8.GetBytes(FieldText(fields[i], isFirst: i == 0, isOnly: fields.Count == 1, rowWritten, options)));
        }

        bytes.Add((byte)'\r');
        bytes.Add((byte)'\n');
        return [.. bytes];
    }

    /// <summary>
    /// Returns the text the writer writes for a field: the field itself, or the field between quotes with each quote
    /// doubled.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="isFirst"><see langword="true" /> if the field begins its row.</param>
    /// <param name="isOnly"><see langword="true" /> if the field is its row's only field.</param>
    /// <param name="rowWritten"><see langword="true" /> if a row has already been written to the document.</param>
    /// <param name="options">The dialect.</param>
    /// <returns>The text.</returns>
    public static string FieldText(string field, bool isFirst, bool isOnly, bool rowWritten, DelimitedWriterOptions options)
    {
        if (!NeedsQuoting(field, isFirst, isOnly, rowWritten, options))
            return field;

        char quote = options.EffectiveQuote;
        var builder = new StringBuilder(field.Length + 2);
        builder.Append(quote);
        foreach (char c in field)
        {
            if (c == quote)
                builder.Append(quote);

            builder.Append(c);
        }

        return builder.Append(quote).ToString();
    }

    /// <summary>
    /// Determines whether a field must be quoted to read back unchanged.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="isFirst"><see langword="true" /> if the field begins its row.</param>
    /// <param name="isOnly"><see langword="true" /> if the field is its row's only field.</param>
    /// <param name="rowWritten"><see langword="true" /> if a row has already been written to the document.</param>
    /// <param name="options">The dialect.</param>
    /// <returns><see langword="true" /> when the field must be quoted; otherwise, <see langword="false" />.</returns>
    public static bool NeedsQuoting(string field, bool isFirst, bool isOnly, bool rowWritten, DelimitedWriterOptions options)
    {
        if (field.Length == 0)
            return isOnly;

        if (isFirst && !rowWritten && field[0] == '\uFEFF')
            return true;

        if ((isFirst && field[0] == options.EffectiveCommentChar) || field[0] is ' ' or '\t' || field[^1] is ' ' or '\t')
            return true;

        char quote = options.EffectiveQuote;
        char delimiter = options.EffectiveDelimiter;
        foreach (char c in field)
        {
            if (c == delimiter || c == quote || c is '\r' or '\n')
                return true;
        }

        return false;
    }
}
