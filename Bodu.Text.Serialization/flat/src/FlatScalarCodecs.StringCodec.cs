// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.StringCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="string" />, which is kept as written: a value read is the text, and a value written is the
    /// string, or empty text for <see langword="null" />.
    /// </summary>
    private sealed class StringCodec : FlatScalarCodec<string>
    {
        /// <inheritdoc />
        internal override bool IsNull(string value) => value is null;

        /// <inheritdoc />
        internal override bool IsDefault(string value) => false;

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out string value)
        {
            value = new string(text);
            return true;
        }

        /// <inheritdoc />
        internal override bool TryParse(string text, InvariantScalarCodec.Policy policy, out string value)
        {
            value = text;
            return true;
        }

        /// <inheritdoc />
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out string value)
        {
            value = Encoding.UTF8.GetString(utf8);
            return true;
        }

        /// <inheritdoc />
        internal override FlatFormatResult Format(string value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            bytesWritten = 0;
            if (value is null)
            {
                text = null;
                return FlatFormatResult.Utf8;
            }

            text = value;
            return FlatFormatResult.String;
        }
    }
}
