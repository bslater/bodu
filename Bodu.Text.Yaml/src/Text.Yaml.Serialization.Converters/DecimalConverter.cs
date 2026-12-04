// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DecimalConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts a <see cref="decimal" /> to and from a YAML scalar. A decimal carries more precision than a double, so it
/// writes as its exact invariant text (quoted, because that text resolves as a float) and round-trips without precision
/// loss; a null scalar reads as the type default.
/// </summary>
internal sealed class DecimalConverter
    : YamlConverter<decimal>
{
    /// <inheritdoc />
    public override decimal Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
        reader.TokenType == YamlTokenType.Null
            ? default
            : decimal.Parse(ScalarCoercion.ReaderScalarText(ref reader), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <inheritdoc />
    /// <remarks>
    /// The invariant text is formatted on the stack and written without a string.
    /// </remarks>
    public override void Write(Utf8YamlWriter writer, decimal value, YamlSerializerOptions options)
    {
        // The invariant text is at most 31 characters long: 29 digits, a sign and a decimal point.
        Span<char> text = stackalloc char[64];
        _ = value.TryFormat(text, out int length, default, CultureInfo.InvariantCulture);
        writer.WriteStringValue(text[..length]);
    }

    /// <inheritdoc />
    internal override bool WritesScalar => true;
}
