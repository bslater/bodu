// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.NullableCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="Nullable{T}" /> through the codec of the type it makes nullable: an empty value reads as
    /// <see langword="null" />, and <see langword="null" /> is written as empty text.
    /// </summary>
    /// <typeparam name="TValue">The type the nullable type makes nullable.</typeparam>
    /// <remarks>
    /// Empty text is always an empty value; under <see cref="InvariantScalarCodec.Policy.Delimited" />, so is text of
    /// white space only, except for a nullable <see cref="char" />, which reads one white-space character as a value.
    /// </remarks>
    private sealed class NullableCodec<TValue> : FlatScalarCodec<TValue?>
        where TValue : struct
    {
        /// <summary>The codec of <typeparamref name="TValue" />.</summary>
        private readonly FlatScalarCodec<TValue> _inner;

        /// <summary>Whether <typeparamref name="TValue" /> is <see cref="char" />, which white space does not leave empty.</summary>
        private readonly bool _isChar;

        /// <summary>
        /// Initializes a new instance of the <see cref="NullableCodec{TValue}" /> class.
        /// </summary>
        /// <param name="inner">The codec of the type the nullable type makes nullable.</param>
        /// <param name="isChar">Whether that type is <see cref="char" />.</param>
        public NullableCodec(FlatScalarCodec<TValue> inner, bool isChar)
        {
            _inner = inner;
            _isChar = isChar;
        }

        /// <inheritdoc />
        internal override bool IsNull(TValue? value) => !value.HasValue;

        /// <inheritdoc />
        internal override bool IsDefault(TValue? value) => false;

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out TValue? value)
        {
            if (text.Length == 0 || (policy == InvariantScalarCodec.Policy.Delimited && !_isChar && text.IsWhiteSpace()))
            {
                value = null;
                return true;
            }

            if (_inner.TryParse(text, policy, out TValue inner))
            {
                value = inner;
                return true;
            }

            value = null;
            return false;
        }

        /// <inheritdoc />
        internal override FlatFormatResult Format(TValue? value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            if (!value.HasValue)
            {
                bytesWritten = 0;
                text = null;
                return FlatFormatResult.Utf8;
            }

            return _inner.Format(value.GetValueOrDefault(), policy, utf8, out bytesWritten, out text);
        }
    }
}
