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
        /// The plainest text of an integer of at most 64 bits, or of a <see cref="double" />, is read without the
        /// parser, to exactly the value the parser gives it. Other ASCII text, which decodes to the same characters, is
        /// parsed from its bytes by the UTF-8 parser, which shares the character parser's code; any other text is
        /// decoded first.
        /// </remarks>
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out TNumber value)
        {
            if (TryParsePlain(utf8, out value))
                return true;

            return Ascii.IsValid(utf8)
                ? TNumber.TryParse(utf8, _styles, CultureInfo.InvariantCulture, out value)
                : base.TryParseUtf8(utf8, policy, out value);
        }

        /// <summary>
        /// Attempts to read the plainest text of a number of the codec's type without the parser: for an integer of at
        /// most 64 bits parsed with <see cref="NumberStyles.Integer" />, an optional <c>-</c> and up to eighteen digits
        /// whose value the type holds; for a <see cref="double" /> parsed with <see cref="FloatStyles" />, the text
        /// <see cref="TryReadPlainDouble" /> reads.
        /// </summary>
        /// <param name="utf8">The UTF-8 text.</param>
        /// <param name="value">
        /// When this method returns <see langword="true" />, the value; otherwise the default.
        /// </param>
        /// <returns>
        /// <see langword="true" /> when the text was read; <see langword="false" /> when it is left to the parser.
        /// </returns>
        /// <remarks>
        /// The type tests are constant for each instantiation, so every other number type compiles to a plain
        /// <see langword="false" />, and the integer cases to one range test.
        /// </remarks>
        private bool TryParsePlain(ReadOnlySpan<byte> utf8, out TNumber value)
        {
            if (typeof(TNumber) == typeof(double) && _styles == FloatStyles)
            {
                bool read = TryReadPlainDouble(utf8, out double number);
                value = (TNumber)(object)number;
                return read;
            }

            if ((typeof(TNumber) == typeof(sbyte) || typeof(TNumber) == typeof(byte) || typeof(TNumber) == typeof(short)
                || typeof(TNumber) == typeof(ushort) || typeof(TNumber) == typeof(int) || typeof(TNumber) == typeof(uint)
                || typeof(TNumber) == typeof(long) || typeof(TNumber) == typeof(ulong))
                && _styles == NumberStyles.Integer && TryReadPlainInteger(utf8, out long integer) && IsInRange(integer))
            {
                value = TNumber.CreateTruncating(integer);
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>
        /// Determines whether an integer is in the range of the codec's integer type.
        /// </summary>
        /// <param name="value">The integer, whose magnitude is below 10^18.</param>
        /// <returns><see langword="true" /> when the codec's type holds <paramref name="value" />.</returns>
        private static bool IsInRange(long value) =>
            typeof(TNumber) == typeof(sbyte) ? value is >= sbyte.MinValue and <= sbyte.MaxValue
            : typeof(TNumber) == typeof(byte) ? value is >= byte.MinValue and <= byte.MaxValue
            : typeof(TNumber) == typeof(short) ? value is >= short.MinValue and <= short.MaxValue
            : typeof(TNumber) == typeof(ushort) ? value is >= ushort.MinValue and <= ushort.MaxValue
            : typeof(TNumber) == typeof(int) ? value is >= int.MinValue and <= int.MaxValue
            : typeof(TNumber) == typeof(uint) ? value is >= uint.MinValue and <= uint.MaxValue
            : value >= 0 || typeof(TNumber) == typeof(long);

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
