// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodec{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Serialization;

/// <summary>
/// Converts the values of one scalar type to and from text without boxing them: it writes exactly the text
/// <see cref="InvariantScalarCodec" /> writes, and reads exactly the values it reads, or declines.
/// </summary>
/// <typeparam name="T">The scalar type, or a <see cref="Nullable{T}" /> of one.</typeparam>
/// <remarks>
/// <para>
/// A codec reads text through the span overloads of the parsing methods that the string overloads
/// <see cref="InvariantScalarCodec" /> calls are built on, with the same styles, culture and empty-value rule. Where
/// they cannot read the text, the codec declines it rather than throwing, and the serializer converts the text with
/// <see cref="InvariantScalarCodec" /> after all, which throws the exception it always has; a codec therefore changes
/// no result and no failure, only what a conversion allocates.
/// </para>
/// <para>
/// A codec is immutable once created, apart from caches that only ever hold what they would compute, so one instance
/// serves every member, call and thread.
/// </para>
/// </remarks>
internal abstract class FlatScalarCodec<T>
{
    /// <summary>The longest text decoded onto the stack for parsing; longer text is decoded into a rented buffer.</summary>
    private const int StackDecodeLength = 128;

    /// <summary>
    /// Determines whether a value is <see langword="null" />, which every ignore condition but
    /// <see cref="IgnoreCondition.Never" /> leaves out and which is written as empty text.
    /// </summary>
    /// <param name="value">The value to test.</param>
    /// <returns>
    /// <see langword="true" /> when the value is a <see langword="null" /> reference or an empty
    /// <see cref="Nullable{T}" />; otherwise <see langword="false" />.
    /// </returns>
    internal virtual bool IsNull(T value) => false;

    /// <summary>
    /// Determines whether a value of a value type that is not a <see cref="Nullable{T}" /> equals its type's default,
    /// which <see cref="IgnoreCondition.WhenWritingDefault" /> leaves out.
    /// </summary>
    /// <param name="value">The value to test.</param>
    /// <returns><see langword="true" /> when the value equals <see langword="default" />.</returns>
    /// <remarks>
    /// The scalars' typed equality agrees with the <see cref="object.Equals(object)" /> that
    /// <see cref="FlatBinding.ShouldSkipOnWrite" /> calls on the boxed value, <c>-0.0</c> and a <see cref="DateTime" />
    /// of another kind included.
    /// </remarks>
    internal virtual bool IsDefault(T value) => EqualityComparer<T>.Default.Equals(value, default!);

    /// <summary>
    /// Attempts to read a value from text, as
    /// <see cref="InvariantScalarCodec.Parse(string, FlatScalarKind, Type, bool, InvariantScalarCodec.Policy)" /> reads
    /// it.
    /// </summary>
    /// <param name="text">The text to read.</param>
    /// <param name="policy">The parsing policy to apply.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value read.</param>
    /// <returns>
    /// <see langword="true" /> when the text reads as the value the string-based codec reads; <see langword="false" />
    /// when the string-based codec would throw, or the codec leaves the text to it.
    /// </returns>
    internal abstract bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out T value);

    /// <summary>
    /// Attempts to read a value from a string, as
    /// <see cref="TryParse(ReadOnlySpan{char}, InvariantScalarCodec.Policy, out T)" /> reads its characters.
    /// </summary>
    /// <param name="text">The text to read.</param>
    /// <param name="policy">The parsing policy to apply.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value read.</param>
    /// <returns><see langword="true" /> when the text was read; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// The string codec keeps the string itself rather than copying it.
    /// </remarks>
    internal virtual bool TryParse(string text, InvariantScalarCodec.Policy policy, out T value) =>
        TryParse(text.AsSpan(), policy, out value);

    /// <summary>
    /// Attempts to read a value from UTF-8 text, decoding it as <see cref="Encoding.UTF8" /> decodes it into a string,
    /// invalid sequences as U+FFFD, but onto the stack or into a rented buffer rather than into a string.
    /// </summary>
    /// <param name="utf8">The UTF-8 text to read.</param>
    /// <param name="policy">The parsing policy to apply.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value read.</param>
    /// <returns><see langword="true" /> when the text was read; otherwise <see langword="false" />.</returns>
    internal virtual bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out T value)
    {
        // UTF-8 never decodes to more UTF-16 code units than it has bytes.
        char[]? rented = null;
        Span<char> chars = utf8.Length <= StackDecodeLength
            ? stackalloc char[StackDecodeLength]
            : (rented = ArrayPool<char>.Shared.Rent(utf8.Length));

        int length = Encoding.UTF8.GetChars(utf8, chars);
        bool parsed = TryParse(chars[..length], policy, out value);

        if (rented is not null)
            ArrayPool<char>.Shared.Return(rented);

        return parsed;
    }

    /// <summary>
    /// Writes a value's text, as
    /// <see cref="InvariantScalarCodec.Format(object?, FlatScalarKind, InvariantScalarCodec.Policy)" /> writes it for a
    /// member of the codec's type.
    /// </summary>
    /// <param name="value">The value to write.</param>
    /// <param name="policy">The formatting policy to apply.</param>
    /// <param name="utf8">The buffer that receives the text when it is UTF-8.</param>
    /// <param name="bytesWritten">
    /// When this method returns <see cref="FlatFormatResult.Utf8" />, the number of bytes written to
    /// <paramref name="utf8" />; otherwise zero.
    /// </param>
    /// <param name="text">
    /// When this method returns <see cref="FlatFormatResult.String" />, the text; otherwise <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see cref="FlatFormatResult.Utf8" /> when the text is in <paramref name="utf8" />, which it is for a
    /// <see langword="null" /> value, as empty text, and for every number, date, time and identifier that fits it;
    /// <see cref="FlatFormatResult.String" /> when the text is <paramref name="text" />: a string, a character, the
    /// name of an enumeration value, a <see cref="Uri" />, and anything too long for the buffer.
    /// </returns>
    /// <remarks>
    /// UTF-8 text is ASCII and holds no white space, quote, backslash, <c>#</c> or line break, so DotEnv and INI write
    /// it as it is; the text of a string result is checked and quoted as any string is.
    /// </remarks>
    internal abstract FlatFormatResult Format(T value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text);
}
