// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DotEnvQuotingReference.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.DotEnv.Writer;

/// <summary>
/// Provides the quoting rules <see cref="Utf8DotEnvWriter" /> applied before its value search was vectorized and its
/// quoted values were written run by run, kept as the oracle that the current writer's text is held to.
/// </summary>
internal static class DotEnvQuotingReference
{
    /// <summary>
    /// Returns the text the writer writes for a value, before the line feed that ends the entry: the value itself, or the
    /// value double-quoted with its quotes, backslashes, line breaks and tabs escaped.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string ValueText(string value) =>
        NeedsQuoting(value) ? Quote(value) : value;

    /// <summary>
    /// Determines whether a value must be double-quoted to round-trip.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true" /> when the value must be quoted; otherwise, <see langword="false" />.</returns>
    public static bool NeedsQuoting(string value)
    {
        if (value.Length == 0)
            return false;

        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
            return true;

        if (value[0] is '"' or '\'')
            return true;

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c is '\n' or '\r' or '"' or '\\')
                return true;

            if (c == '#' && i > 0 && char.IsWhiteSpace(value[i - 1]))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Double-quotes a value, escaping its quotes, backslashes, line breaks and tabs.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The quoted text.</returns>
    public static string Quote(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('"');

        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    builder.Append('\\').Append('"');
                    break;

                case '\\':
                    builder.Append('\\').Append('\\');
                    break;

                case '\n':
                    builder.Append('\\').Append('n');
                    break;

                case '\r':
                    builder.Append('\\').Append('r');
                    break;

                case '\t':
                    builder.Append('\\').Append('t');
                    break;

                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.Append('"').ToString();
    }
}
