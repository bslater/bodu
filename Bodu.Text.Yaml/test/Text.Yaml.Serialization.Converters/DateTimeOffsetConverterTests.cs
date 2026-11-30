// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DateTimeOffsetConverterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Verifies the built-in <see cref="DateTimeOffsetConverter" />: that it reads a scalar exactly as the invariant
/// culture's lenient parser reads the scalar's text with <see cref="DateTimeStyles.RoundtripKind" />.
/// </summary>
[TestClass]
public partial class DateTimeOffsetConverterTests
{
    /// <summary>The options the converter is given.</summary>
    private static readonly YamlSerializerOptions s_options = new();

    /// <summary>
    /// Reads the root scalar of a document and describes the outcome for a comparison: the value's ticks and offset,
    /// or the type and message of the exception thrown.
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
            DateTimeOffset value = withConverter
                ? new DateTimeOffsetConverter().Read(ref reader, typeof(DateTimeOffset), s_options)
                : reader.TokenType == YamlTokenType.Null
                    ? default
                    : DateTimeOffset.Parse(ScalarCoercion.ReaderScalarText(ref reader), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

            return string.Create(CultureInfo.InvariantCulture, $"{value.Ticks} {value.Offset}");
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or YamlSerializationException)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
    }
}
