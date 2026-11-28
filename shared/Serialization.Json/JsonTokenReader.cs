// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonTokenReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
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
/// it is longer, and is compared exactly as the string would have been. Text that is not valid UTF-8, and an escape
/// that leaves a surrogate unpaired, fail as <see cref="Utf8JsonReader.GetString" /> fails, because
/// <see cref="Utf8JsonReader.CopyString(Span{char})" /> reports them with the same exception.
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
    internal static bool TryReadProperty(ref Utf8JsonReader reader, scoped ReadOnlySpan<string> names, out int index)
    {
        index = -1;
        if (!reader.Read() || reader.TokenType == JsonTokenType.EndObject)
            return false;

        if (reader.TokenType != JsonTokenType.PropertyName)
            throw new JsonException(JsonResourceStrings.Json_Invalid_ExpectedPropertyName);

        int length = GetValueLength(ref reader);
        Span<char> buffer = length <= StackBufferLength ? stackalloc char[StackBufferLength] : new char[length];
        ReadOnlySpan<char> name = buffer[..reader.CopyString(buffer)];
        for (int i = 0; i < names.Length; i++)
        {
            if (name.Equals(names[i], StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        return reader.Read() ? true : throw new JsonException(JsonResourceStrings.Json_Invalid_UnexpectedEnd);
    }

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
    /// Returns the length of the current token's raw UTF-8 value, which bounds the length of its text: transcoding and
    /// unescaping never lengthen it.
    /// </summary>
    /// <param name="reader">The reader positioned at the token.</param>
    /// <returns>The number of bytes in the token's value.</returns>
    private static int GetValueLength(ref Utf8JsonReader reader) =>
        reader.HasValueSequence ? checked((int)reader.ValueSequence.Length) : reader.ValueSpan.Length;
}
