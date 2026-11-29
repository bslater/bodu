// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.NumberCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text;

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a number: an integer or floating-point primitive, a <see cref="decimal" />, a native-sized integer, an
    /// <see cref="Int128" /> or <see cref="UInt128" />, a <see cref="Half" /> or a <see cref="BigInteger" />.
    /// </summary>
    /// <typeparam name="TNumber">The number type.</typeparam>
    /// <remarks>
    /// The number parses through
    /// <see cref="INumberBase{TSelf}.TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out TSelf)" />, the
    /// span parser that its string <c>Parse</c> calls, with the styles the string-based codec gives it and the
    /// invariant culture, and is written in its general invariant form, through the UTF-8 formatter that shares the
    /// string formatter's code.
    /// </remarks>
    private sealed class NumberCodec<TNumber> : FlatScalarCodec<TNumber>
        where TNumber : struct, INumberBase<TNumber>, IUtf8SpanFormattable
    {
        /// <summary>The styles the number parses with.</summary>
        private readonly NumberStyles _styles;

        /// <summary>
        /// Initializes a new instance of the <see cref="NumberCodec{TNumber}" /> class.
        /// </summary>
        /// <param name="styles">The styles the number parses with.</param>
        public NumberCodec(NumberStyles styles) => _styles = styles;

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out TNumber value) =>
            TNumber.TryParse(text, _styles, CultureInfo.InvariantCulture, out value);

        /// <inheritdoc />
        /// <remarks>
        /// ASCII text, which decodes to the same characters, is parsed from its bytes by the UTF-8 parser, which shares
        /// the character parser's code; any other text is decoded first.
        /// </remarks>
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out TNumber value) =>
            Ascii.IsValid(utf8)
                ? TNumber.TryParse(utf8, _styles, CultureInfo.InvariantCulture, out value)
                : base.TryParseUtf8(utf8, policy, out value);

        /// <inheritdoc />
        internal override FlatFormatResult Format(TNumber value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            if (value.TryFormat(utf8, out bytesWritten, default, CultureInfo.InvariantCulture))
            {
                text = null;
                return FlatFormatResult.Utf8;
            }

            // Only a number too long for the buffer, such as a large BigInteger, is written as a string.
            bytesWritten = 0;
            text = value.ToString(null, CultureInfo.InvariantCulture);
            return FlatFormatResult.String;
        }
    }
}
