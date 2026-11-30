// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.DateTimeOffsetCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="DateTimeOffset" />: it parses leniently with the invariant culture, keeping the offset,
    /// and is written in its round-trip form, <c>O</c>, under both policies.
    /// </summary>
    /// <remarks>
    /// Round-trip text, the form the formats write, is read by <see cref="RoundTripDateTimeParser" />, which gives
    /// exactly the lenient parser's value; any other text is left to the lenient parser.
    /// </remarks>
    private sealed class DateTimeOffsetCodec : FlatScalarCodec<DateTimeOffset>
    {
        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out DateTimeOffset value) =>
            RoundTripDateTimeParser.TryParseDateTimeOffset(text, out value)
            || DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);

        /// <inheritdoc />
        /// <remarks>
        /// Round-trip text is read from its bytes; any other text is decoded first, as the base codec decodes it.
        /// </remarks>
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out DateTimeOffset value) =>
            RoundTripDateTimeParser.TryParseDateTimeOffset(utf8, out value) || base.TryParseUtf8(utf8, policy, out value);

        /// <inheritdoc />
        internal override FlatFormatResult Format(DateTimeOffset value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            if (value.TryFormat(utf8, out bytesWritten, "O", CultureInfo.InvariantCulture))
            {
                text = null;
                return FlatFormatResult.Utf8;
            }

            bytesWritten = 0;
            text = value.ToString("O", CultureInfo.InvariantCulture);
            return FlatFormatResult.String;
        }
    }
}
