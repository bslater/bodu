// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.UriCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="Uri" />, which needs its text as a string either way, by the string-based codec's own
    /// code: it leaves every text to <see cref="InvariantScalarCodec" /> to read, and writes the text that codec
    /// writes.
    /// </summary>
    private sealed class UriCodec : FlatScalarCodec<Uri>
    {
        /// <inheritdoc />
        internal override bool IsNull(Uri value) => value is null;

        /// <inheritdoc />
        internal override bool IsDefault(Uri value) => false;

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out Uri value)
        {
            value = null!;
            return false;
        }

        /// <inheritdoc />
        internal override bool TryParse(string text, InvariantScalarCodec.Policy policy, out Uri value)
        {
            value = null!;
            return false;
        }

        /// <inheritdoc />
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out Uri value)
        {
            value = null!;
            return false;
        }

        /// <inheritdoc />
        internal override FlatFormatResult Format(Uri value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            bytesWritten = 0;
            if (value is null)
            {
                text = null;
                return FlatFormatResult.Utf8;
            }

            text = InvariantScalarCodec.Format(value, FlatScalarKind.Uri, policy);
            return FlatFormatResult.String;
        }
    }
}
