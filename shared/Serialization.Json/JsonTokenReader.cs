// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonTokenReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

#if NUMERICS_JSON
using JsonResourceStrings = Bodu.Numerics.Serialization.Json.NumericsJsonResourceStrings;
#elif FINANCIAL_JSON
using JsonResourceStrings = Bodu.Financial.Serialization.Json.FinancialJsonResourceStrings;
#endif

#if NUMERICS_JSON
namespace Bodu.Numerics.Serialization.Json;
#elif FINANCIAL_JSON
namespace Bodu.Financial.Serialization.Json;
#endif

/// <summary>
/// Reads the tokens of the converters' JSON object forms, and creates the exceptions they report, without allocating
/// the strings <see cref="Utf8JsonReader.GetString" /> returns.
/// </summary>
/// <remarks>
/// <para>
/// This file lives in <c>shared/Serialization.Json/</c> and is source-compiled into
/// <c>Bodu.Numerics.Serialization.Json</c> and <c>Bodu.Financial.Serialization.Json</c>, which do not reference each
/// other. Each project selects its namespace and its resource strings with the <c>NUMERICS_JSON</c> or
/// <c>FINANCIAL_JSON</c> symbol, so every message keeps the wording of the package that reports it.
/// </para>
/// <para>
/// A token's text is copied into a stack buffer of <see cref="StackBufferLength" /> characters, or into an array when
/// it is longer, and is compared or parsed exactly as the string would have been: with the same
/// <see cref="StringComparison.OrdinalIgnoreCase" /> comparison, and with the span overload of <c>TryParse</c> that the
/// string overloads delegate to. Text that is not valid UTF-8, and an escape that leaves a surrogate unpaired, fail as
/// <see cref="Utf8JsonReader.GetString" /> fails, because <see cref="Utf8JsonReader.CopyString(Span{char})" /> reports
/// them with the same exception.
/// </para>
/// </remarks>
internal static class JsonTokenReader
{
    /// <summary>The number of characters of token text read on the stack; a longer token is copied into an array.</summary>
    internal const int StackBufferLength = 128;

    /// <summary>
    /// Advances the reader from inside an object to the value of its next property, and reports which of
    /// <paramref name="names" /> the property's name matches.
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned at the start of the object or at the end of the previous property value.
    /// </param>
    /// <param name="names">The property names the caller recognizes, compared ignoring case.</param>
    /// <param name="index">
    /// When this method returns <see langword="true" />, the index in <paramref name="names" /> of the property's name,
    /// or <c>-1</c> when the name is none of them.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the reader is positioned at a property value; <see langword="false" /> when the
    /// object, or the input, has ended.
    /// </returns>
    /// <exception cref="JsonException">
    /// The token after the previous value is not a property name, or the input ends after a property name.
    /// </exception>
    internal static bool TryReadProperty(ref Utf8JsonReader reader, scoped ReadOnlySpan<JsonEncodedText> names, out int index)
    {
        index = -1;
        if (!reader.Read() || reader.TokenType == JsonTokenType.EndObject)
            return false;

        if (reader.TokenType != JsonTokenType.PropertyName)
            throw new JsonException(JsonResourceStrings.Json_Invalid_ExpectedPropertyName);

        index = IndexOfName(ref reader, names);

        return reader.Read() ? true : throw new JsonException(JsonResourceStrings.Json_Invalid_UnexpectedEnd);
    }

    /// <summary>
    /// Attempts to parse the current number or string token as a <typeparamref name="T" /> under the invariant culture.
    /// </summary>
    /// <typeparam name="T">The numeric type to parse.</typeparam>
    /// <param name="reader">The reader positioned at the token.</param>
    /// <param name="style">The number styles the text may use.</param>
    /// <param name="value">When this method returns <see langword="true" />, the parsed value.</param>
    /// <returns>
    /// <see langword="true" /> when the token is a number or a string whose text parses; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A number token is parsed from its raw text, so a value wider or more precise than the reader's typed getters
    /// return is not truncated. That text is ASCII, which the UTF-8 overload of <c>TryParse</c> parses in place, as the
    /// UTF-16 overload parses the same characters; a string token is unescaped and parsed by the UTF-16 overload.
    /// </remarks>
    internal static bool TryParseNumber<T>(ref Utf8JsonReader reader, NumberStyles style, [MaybeNullWhen(false)] out T value)
        where T : INumberBase<T>
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number when !reader.HasValueSequence:
                return T.TryParse(reader.ValueSpan, style, CultureInfo.InvariantCulture, out value);

            case JsonTokenType.Number:
                ReadOnlySequence<byte> sequence = reader.ValueSequence;
                Span<char> buffer = sequence.Length <= StackBufferLength
                    ? stackalloc char[StackBufferLength]
                    : new char[checked((int)sequence.Length)];
                return T.TryParse(buffer[..Encoding.UTF8.GetChars(sequence, buffer)], style, CultureInfo.InvariantCulture, out value);

            case JsonTokenType.String:
                return T.TryParse(CopyString(in reader, stackalloc char[StackBufferLength]), style, CultureInfo.InvariantCulture, out value);

            default:
                value = default;
                return false;
        }
    }

    /// <summary>
    /// Attempts to parse the text of the current string token as a <typeparamref name="T" /> under the invariant
    /// culture.
    /// </summary>
    /// <typeparam name="T">The type to parse.</typeparam>
    /// <param name="reader">The reader positioned at a string token.</param>
    /// <param name="value">When this method returns <see langword="true" />, the parsed value.</param>
    /// <returns><see langword="true" /> when the text parses; otherwise <see langword="false" />.</returns>
    internal static bool TryParseString<T>(ref Utf8JsonReader reader, [MaybeNullWhen(false)] out T value)
        where T : ISpanParsable<T> =>
        T.TryParse(CopyString(in reader, stackalloc char[StackBufferLength]), CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Reads the current token as a boolean property value.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="propertyName">The property name reported when the token is not a boolean.</param>
    /// <returns>The boolean value.</returns>
    /// <exception cref="JsonException">The token is not <c>true</c> or <c>false</c>.</exception>
    internal static bool ReadBoolean(ref Utf8JsonReader reader, string propertyName) =>
        reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            _ => throw new JsonException(
                string.Format(CultureInfo.CurrentCulture, JsonResourceStrings.Json_Invalid_PropertyMustBeBoolean, propertyName)),
        };

    /// <summary>
    /// Creates the exception reported for an object that repeats <paramref name="propertyName" />.
    /// </summary>
    /// <param name="propertyName">The repeated property name.</param>
    /// <returns>The exception to throw.</returns>
    internal static JsonException DuplicateProperty(string propertyName) =>
        new(string.Format(CultureInfo.CurrentCulture, JsonResourceStrings.Json_Invalid_DuplicateProperty, propertyName));

    /// <summary>
    /// Creates the exception reported for an object that lacks the required <paramref name="propertyName" />.
    /// </summary>
    /// <param name="propertyName">The missing property name.</param>
    /// <returns>The exception to throw.</returns>
    internal static JsonException MissingProperty(string propertyName) =>
        new(string.Format(CultureInfo.CurrentCulture, JsonResourceStrings.Json_Invalid_MissingProperty, propertyName));

    /// <summary>
    /// Creates the exception reported for a <paramref name="propertyName" /> value that is not a number.
    /// </summary>
    /// <param name="propertyName">The offending property name.</param>
    /// <returns>The exception to throw.</returns>
    internal static JsonException PropertyMustBeNumber(string propertyName) =>
        new(string.Format(CultureInfo.CurrentCulture, JsonResourceStrings.Json_Invalid_PropertyMustBeNumber, propertyName));

    /// <summary>
    /// Returns the index in <paramref name="names" /> of the current property name, compared ignoring case.
    /// </summary>
    /// <param name="reader">The reader positioned at a property name.</param>
    /// <param name="names">The property names to compare with.</param>
    /// <returns>The index of the name the property's name matches, or <c>-1</c> when it matches none.</returns>
    /// <exception cref="InvalidOperationException">
    /// The name is not valid UTF-8, or an escape in it leaves a surrogate unpaired.
    /// </exception>
    /// <remarks>
    /// The writers emit the names exactly, so the token is first compared with each name's UTF-8 in place, which
    /// allocates and copies nothing; a name that matches exactly also matches ignoring case, and the names differ from
    /// each other ignoring case. Any other name is unescaped and compared with the same
    /// <see cref="StringComparison.OrdinalIgnoreCase" /> comparison as before.
    /// </remarks>
    private static int IndexOfName(ref Utf8JsonReader reader, scoped ReadOnlySpan<JsonEncodedText> names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            if (reader.ValueTextEquals(names[i].EncodedUtf8Bytes))
                return i;
        }

        ReadOnlySpan<char> name = CopyString(in reader, stackalloc char[StackBufferLength]);
        for (int i = 0; i < names.Length; i++)
        {
            if (name.Equals(names[i].Value, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Copies the unescaped text of the current string or property-name token into <paramref name="buffer" /> when it
    /// fits, and into a new array otherwise.
    /// </summary>
    /// <param name="reader">The reader positioned at the token.</param>
    /// <param name="buffer">The buffer that receives the text when it fits.</param>
    /// <returns>The token's unescaped text.</returns>
    /// <exception cref="InvalidOperationException">
    /// The text is not valid UTF-8, or an escape in it leaves a surrogate unpaired.
    /// </exception>
    /// <remarks>
    /// The reader is passed by read-only reference, so the caller can pass a buffer it allocated on its own stack.
    /// </remarks>
    internal static Span<char> CopyString(ref readonly Utf8JsonReader reader, Span<char> buffer)
    {
        // The token's UTF-8 length bounds the length of its text: transcoding and unescaping never lengthen it.
        int length = reader.HasValueSequence ? checked((int)reader.ValueSequence.Length) : reader.ValueSpan.Length;
        if (length > buffer.Length)
            buffer = new char[length];

        return buffer[..reader.CopyString(buffer)];
    }
}
