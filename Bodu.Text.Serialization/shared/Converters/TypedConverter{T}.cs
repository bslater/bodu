// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TypedConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Pairs the converter resolved for <typeparamref name="T" /> with its strongly typed form, so a container converter
/// reads and writes a value of <typeparamref name="T" /> without boxing it whenever the converter derives from the
/// format's generic converter base of exactly <typeparamref name="T" />.
/// </summary>
/// <typeparam name="T">The type of the values converted.</typeparam>
/// <remarks>
/// A converter that handles <typeparamref name="T" /> through a generic base of another type - one whose
/// <c>CanConvert</c> claims a family of types - has no typed form for <typeparamref name="T" />, and is still called
/// through <see cref="FormatConverter.ReadAsObject" /> and <see cref="FormatConverter.WriteAsObject" />. The typed
/// calls apply the same checks as those members, so either path reads and writes the same value.
/// </remarks>
internal readonly struct TypedConverter<T>
{
    /// <summary>The converter resolved for <typeparamref name="T" />.</summary>
    private readonly FormatConverter _converter;

    /// <summary>The converter as the format's generic converter of <typeparamref name="T" />, or <see langword="null" /> when it converts <typeparamref name="T" /> only through boxing.</summary>
#if BENCODE
    private readonly BencodeConverter<T>? _typed;
#elif TOML
    private readonly TomlConverter<T>? _typed;
#elif YAML
    private readonly YamlConverter<T>? _typed;
#endif

    /// <summary>The type <typeparamref name="T" />, which a read passes the converter as the type to convert, held so that code shared by the reference types does not look it up on every read.</summary>
    private readonly Type _type;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedConverter{T}" /> struct.
    /// </summary>
    /// <param name="converter">The converter resolved for <typeparamref name="T" />.</param>
    internal TypedConverter(FormatConverter converter)
    {
        _converter = converter;
#if BENCODE
        _typed = converter as BencodeConverter<T>;
#elif TOML
        _typed = converter as TomlConverter<T>;
#elif YAML
        _typed = converter as YamlConverter<T>;
#endif
        _type = typeof(T);
    }

    /// <summary>
    /// Gets the converter resolved for <typeparamref name="T" />.
    /// </summary>
    /// <value>The converter.</value>
    internal FormatConverter Converter => _converter;

    /// <summary>
    /// Gets a value indicating whether the converter has a typed form, so values are read and written without boxing.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when the converter derives from the format's generic converter of exactly
    /// <typeparamref name="T" />; otherwise <see langword="false" />.
    /// </value>
    internal bool IsTyped => _typed is not null;

    /// <summary>
    /// Reads a value of <typeparamref name="T" /> from the reader.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The value read.</returns>
    /// <exception cref="FormatSerializationException">
    /// The converter has no typed form, and the value it returns cannot be converted to <typeparamref name="T" />.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The converter is passed <typeparamref name="T" /> as the type to convert, the instance <c>typeof</c> gives, read
    /// from the field that holds it rather than from the type's runtime handle, which code shared by the reference
    /// types would otherwise look up and convert on every read.
    /// </para>
    /// <para>
    /// A converter with no typed form returns the value as an <see cref="object" />, which is cast to
    /// <typeparamref name="T" />. A value the cast refuses, or <see langword="null" /> when <typeparamref name="T" />
    /// is a value type that is not nullable, is reported as the format's serialization exception naming
    /// <typeparamref name="T" />, positioned on the token the reader is on, so that the converter of the container the
    /// value belongs to adds the value's path, as it does for a failure of the converter's own.
    /// </para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T Read(ref FormatReader reader, FormatOptions options) =>
        _typed is not null
            ? _typed.Read(ref reader, _type, options)
            : ReadUntyped(ref reader, options);

    /// <summary>
    /// Writes a value of <typeparamref name="T" /> to the writer.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(FormatWriter writer, T value, FormatOptions options)
    {
        if (_typed is not null)
            _typed.WriteValue(writer, value, options);
        else
            _converter.WriteAsObject(writer, value, options);
    }

    /// <summary>
    /// Reads a value of <typeparamref name="T" /> through a converter with no typed form, which returns it as an
    /// <see cref="object" />.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The value read, cast to <typeparamref name="T" />.</returns>
    /// <exception cref="FormatSerializationException">
    /// The value cannot be cast to <typeparamref name="T" />, or is <see langword="null" /> and
    /// <typeparamref name="T" /> is a value type that is not nullable.
    /// </exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private T ReadUntyped(ref FormatReader reader, FormatOptions options)
    {
        object? value = _converter.ReadAsObject(ref reader, _type, options);
        if (value is T typed)
            return typed;

        if (value is null)
        {
            // A reference type or a nullable value type takes null; any other value type has no value to give.
            if (default(T) is null)
                return default!;

            throw ValueConversionFailure.Create(ref reader, _type, innerException: null);
        }

        try
        {
            // The cast also takes what the type test refuses, such as an enumeration's value of its underlying type.
            return (T)value;
        }
        catch (InvalidCastException ex)
        {
            throw ValueConversionFailure.Create(ref reader, _type, ex);
        }
    }
}
