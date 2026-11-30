// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.BooleanCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="bool" />: it parses as <see cref="bool.Parse(string)" /> parses, and is written
    /// <c>true</c> or <c>false</c>.
    /// </summary>
    private sealed class BooleanCodec : FlatScalarCodec<bool>
    {
        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out bool value) =>
            bool.TryParse(text, out value);

        /// <inheritdoc />
        /// <remarks>
        /// The text the codec writes, <c>true</c> or <c>false</c>, is read from its bytes, to the value
        /// <see cref="bool.TryParse(ReadOnlySpan{char}, out bool)" /> gives it; any other text is decoded first, as the
        /// base codec decodes it.
        /// </remarks>
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out bool value)
        {
            if (utf8.SequenceEqual("true"u8))
            {
                value = true;
                return true;
            }

            if (utf8.SequenceEqual("false"u8))
            {
                value = false;
                return true;
            }

            return base.TryParseUtf8(utf8, policy, out value);
        }

        /// <inheritdoc />
        internal override FlatFormatResult Format(bool value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            ReadOnlySpan<byte> literal = value ? "true"u8 : "false"u8;
            if (!literal.TryCopyTo(utf8))
            {
                bytesWritten = 0;
                text = value ? "true" : "false";
                return FlatFormatResult.String;
            }

            bytesWritten = literal.Length;
            text = null;
            return FlatFormatResult.Utf8;
        }
    }
}
