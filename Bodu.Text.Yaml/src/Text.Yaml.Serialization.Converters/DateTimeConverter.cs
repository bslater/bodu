// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DateTimeConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts a <see cref="DateTime" /> to and from its ISO 8601 round-trip (<c>"o"</c>) YAML string form, preserving the
/// value's <see cref="DateTimeKind" />. A null scalar reads as the type default.
/// </summary>
internal sealed class DateTimeConverter
    : YamlConverter<DateTime>
{
    /// <inheritdoc />
    public override DateTime Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
        reader.TokenType == YamlTokenType.Null
            ? default
            : DateTime.Parse(ScalarCoercion.ReaderScalarText(ref reader), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    /// <inheritdoc />
    /// <remarks>
    /// The round-trip text, <c>yyyy-MM-ddTHH:mm:ss.fffffff</c> followed by <c>Z</c> or an offset for a value of a known
    /// kind, is always written plain: it begins with a digit, holds a <c>T</c>, which no number, Boolean or null of
    /// either schema holds, holds a colon only before a digit, and its digits run into a hyphen rather than a colon, so
    /// it is not sexagesimal. Its bytes are therefore written as they are formatted, without a string.
    /// </remarks>
    public override void Write(Utf8YamlWriter writer, DateTime value, YamlSerializerOptions options)
    {
        // The round-trip text is at most 33 bytes long.
        Span<byte> text = stackalloc byte[64];
        _ = value.TryFormat(text, out int length, "o", CultureInfo.InvariantCulture);
        writer.WriteFormattedString(text[..length], length);
    }

    /// <inheritdoc />
    internal override bool WritesScalar => true;
}
