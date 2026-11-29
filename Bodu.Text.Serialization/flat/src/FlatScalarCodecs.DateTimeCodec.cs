// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.DateTimeCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="DateTime" />: it parses leniently with the invariant culture, keeping the kind, and is
    /// written in its round-trip form, <c>O</c>, under both policies.
    /// </summary>
    private sealed class DateTimeCodec : FlatScalarCodec<DateTime>
    {
        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out DateTime value) =>
            DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);

        /// <inheritdoc />
        internal override FlatFormatResult Format(DateTime value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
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
