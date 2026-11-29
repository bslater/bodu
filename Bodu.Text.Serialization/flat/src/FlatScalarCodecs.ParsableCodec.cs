// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.ParsableCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="Guid" />, a <see cref="DateOnly" />, a <see cref="TimeOnly" /> or a
    /// <see cref="TimeSpan" />, each of which parses with the invariant culture and no styles.
    /// </summary>
    /// <typeparam name="TValue">The scalar type.</typeparam>
    /// <remarks>
    /// The value parses through
    /// <see cref="ISpanParsable{TSelf}.TryParse(ReadOnlySpan{char}, IFormatProvider?, out TSelf)" />, which reads as
    /// the string <c>Parse(string, IFormatProvider)</c> the string-based codec calls reads, and is written with the
    /// policy's format: the general form, which <see cref="IFormattable.ToString(string?, IFormatProvider?)" /> writes
    /// for a format of <see langword="null" />, or the round-trip or constant form the policy names.
    /// </remarks>
    private sealed class ParsableCodec<TValue> : FlatScalarCodec<TValue>
        where TValue : struct, ISpanParsable<TValue>, IUtf8SpanFormattable, IFormattable
    {
        /// <summary>The format the configuration policy writes with, or <see langword="null" /> for the general form.</summary>
        private readonly string? _configurationFormat;

        /// <summary>The format the delimited policy writes with, or <see langword="null" /> for the general form.</summary>
        private readonly string? _delimitedFormat;

        /// <summary>
        /// Initializes a new instance of the <see cref="ParsableCodec{TValue}" /> class.
        /// </summary>
        /// <param name="configurationFormat">
        /// The format the configuration policy writes with, or <see langword="null" />.
        /// </param>
        /// <param name="delimitedFormat">
        /// The format the delimited policy writes with, or <see langword="null" />.
        /// </param>
        public ParsableCodec(string? configurationFormat, string? delimitedFormat)
        {
            _configurationFormat = configurationFormat;
            _delimitedFormat = delimitedFormat;
        }

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out TValue value) =>
            TValue.TryParse(text, CultureInfo.InvariantCulture, out value);

        /// <inheritdoc />
        internal override FlatFormatResult Format(TValue value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            string? format = policy == InvariantScalarCodec.Policy.Delimited ? _delimitedFormat : _configurationFormat;
            if (value.TryFormat(utf8, out bytesWritten, format, CultureInfo.InvariantCulture))
            {
                text = null;
                return FlatFormatResult.Utf8;
            }

            bytesWritten = 0;
            text = value.ToString(format, CultureInfo.InvariantCulture);
            return FlatFormatResult.String;
        }
    }
}
