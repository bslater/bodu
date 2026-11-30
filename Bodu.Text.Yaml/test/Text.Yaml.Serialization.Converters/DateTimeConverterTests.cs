// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DateTimeConverterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Verifies the built-in <see cref="DateTimeConverter" />: that it reads a scalar exactly as the invariant culture's
/// lenient parser reads the scalar's text with <see cref="DateTimeStyles.RoundtripKind" />.
/// </summary>
[TestClass]
public partial class DateTimeConverterTests
{
    /// <summary>The options the converter is given.</summary>
    private static readonly YamlSerializerOptions s_options = new();

    /// <summary>The documents whose root scalars the tests read.</summary>
    private static readonly string[] s_documents = CreateDocuments();

    /// <summary>
    /// Gets YAML documents whose root is a scalar: the round-trip texts of dates and times, with no zone, with <c>Z</c>
    /// and with an offset, and texts near them, each plain, single-quoted and double-quoted; texts with escapes; block
    /// and folded scalars; and an integer, a float, a boolean and a null.
    /// </summary>
    /// <value>The documents.</value>
    internal static IReadOnlyList<string> Documents => s_documents;

    /// <summary>
    /// Reads the root scalar of a document and describes the outcome for a comparison: the value's ticks and kind, or
    /// the type and message of the exception thrown.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="withConverter">
    /// <see langword="true" /> to read the scalar with the converter; <see langword="false" /> to read it as the
    /// converter has always read it: a null scalar as the default value, and any other as the value the lenient parser
    /// gives the scalar's text.
    /// </param>
    /// <returns>The description.</returns>
    private static string DescribeRead(string document, bool withConverter)
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(document));
        _ = reader.Read();
        try
        {
            DateTime value = withConverter
                ? new DateTimeConverter().Read(ref reader, typeof(DateTime), s_options)
                : reader.TokenType == YamlTokenType.Null
                    ? default
                    : DateTime.Parse(ScalarCoercion.ReaderScalarText(ref reader), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

            return string.Create(CultureInfo.InvariantCulture, $"{value.Ticks} {value.Kind}");
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or YamlSerializationException)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
    }

    /// <summary>
    /// Creates the documents.
    /// </summary>
    /// <returns>The documents.</returns>
    private static string[] CreateDocuments()
    {
        string[] stems =
        [
            "2025-04-01T09:30:15", "2026-02-03T04:05:06.1", "2026-02-03T04:05:06.123", "2026-02-03T04:05:06.1234567",
            "2026-02-03T04:05:06.0000000", "2026-02-03T04:05:06.12345678", "2024-02-29T23:59:59.9999999", "2023-02-29T00:00:00",
            "0002-01-01T00:00:00", "0050-06-15T12:00:00", "9998-12-31T23:59:59.9999999", "0001-01-01T00:00:00",
            "9999-12-31T23:59:59.9999999", "2026-02-03t04:05:06", "2026-02-03 04:05:06", "2026-02-03T24:00:00", "2026-02-03T23:59:60",
        ];

        string[] zones = ["", "Z", "z", "+00:00", "-00:00", "+10:00", "-09:30", "+14:00", "-14:00", "+14:01", "+10:60", "+1000"];

        string[] texts = [.. stems.SelectMany(stem => zones.Select(zone => stem + zone)), "2026-02-03", "2026-02-03T04:05", "04:05:06Z"];

        string[] others =
        [
            "\"2026-02-03T04:05:06\\u005A\"", "\"\\u0032026-02-03T04:05:06Z\"", "\"2026-02-03T04:05:06\\x2B10:00\"",
            "\"2026-02-03T04:05:06\\u00A0\"", "\"2026-02-03T04:05:06\\u2212\\u0030\"", "|-\n  2026-02-03T04:05:06Z\n",
            "|\n  2026-02-03T04:05:06Z\n", ">-\n  2026-02-03T04:05:06Z\n", "2026-02-03T04:05:06\n  Z\n", "\" 2026-02-03T04:05:06Z\"",
            "\"2026-02-03T04:05:06Z \"", "!!str 2026-02-03T04:05:06Z", "20260203", "2026.0203", "1e3", "-1", "true", "false", "null",
            "~", "''", "\"\"", "99999999999999999999",
        ];

        return [.. texts.SelectMany(static text => new[] { text, "'" + text + "'", "\"" + text + "\"" }), .. others];
    }
}
