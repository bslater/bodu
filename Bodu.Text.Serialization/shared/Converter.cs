// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Converter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
namespace Bodu.Text.Bencode.Serialization;

/// <summary>
/// Serves as the non-generic base for every Bencode converter. The hierarchy is closed to two extension points:
/// <see cref="BencodeConverter{T}" />, which converts a single type, and <see cref="BencodeConverterFactory" />, which
/// produces a converter for a family of types.
/// </summary>
/// <remarks>
/// <para>
/// For a given type the serializer selects the converter named by a member-level converter attribute first, then a
/// type-level converter attribute, then the first matching converter registered on the options, and finally the
/// built-in converters. A converter factory in any of these positions is asked to create the concrete converter for the
/// requested type.
/// </para>
/// <para>
/// The constructor is inaccessible outside this assembly, so external code extends the model through
/// <see cref="BencodeConverter{T}" /> or <see cref="BencodeConverterFactory" /> rather than deriving from this type
/// directly.
/// </para>
/// </remarks>
public abstract class BencodeConverter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeConverter" /> class.
    /// </summary>
    private protected BencodeConverter()
    {
    }
#elif TOML
namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Serves as the non-generic base for every TOML converter. The hierarchy is closed to two extension points:
/// <see cref="TomlConverter{T}" />, which converts a single type, and <see cref="TomlConverterFactory" />, which
/// produces a converter for a family of types.
/// </summary>
/// <remarks>
/// <para>
/// For a given type the serializer selects the converter named by a member-level converter attribute first, then a
/// type-level converter attribute, then the first matching converter registered on the options, and finally the
/// built-in converters. A converter factory in any of these positions is asked to create the concrete converter for the
/// requested type.
/// </para>
/// <para>
/// The constructor is inaccessible outside this assembly, so external code extends the model through
/// <see cref="TomlConverter{T}" /> or <see cref="TomlConverterFactory" /> rather than deriving from this type directly.
/// </para>
/// </remarks>
public abstract class TomlConverter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TomlConverter" /> class.
    /// </summary>
    private protected TomlConverter()
    {
    }
#elif YAML
namespace Bodu.Text.Yaml.Serialization;

/// <summary>
/// Serves as the non-generic base for custom YAML converters, in the manner of
/// <see cref="System.Text.Json.Serialization.JsonConverter" />.
/// </summary>
/// <remarks>
/// The constructor is inaccessible outside this assembly, so external code extends the model through
/// <see cref="YamlConverter{T}" /> rather than deriving from this type directly.
/// </remarks>
public abstract class YamlConverter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YamlConverter" /> class.
    /// </summary>
    private protected YamlConverter()
    {
    }
#endif

    /// <summary>
    /// Determines whether the converter can convert the specified type.
    /// </summary>
    /// <param name="typeToConvert">The type to test.</param>
    /// <returns>
    /// <see langword="true" /> when the converter handles <paramref name="typeToConvert" />; otherwise
    /// <see langword="false" />.
    /// </returns>
    public abstract bool CanConvert(Type typeToConvert);

    /// <summary>
    /// Reads a value of the converter's type from the reader as a boxed object.
    /// </summary>
    /// <param name="reader">The reader positioned on the first token of the value.</param>
    /// <param name="typeToConvert">The requested type.</param>
    /// <param name="options">The serializer options in effect.</param>
    /// <returns>The deserialized value, boxed.</returns>
    internal abstract object? ReadAsObject(ref FormatReader reader, Type typeToConvert, FormatOptions options);

    /// <summary>
    /// Writes a boxed value of the converter's type to the writer.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The value to write, boxed.</param>
    /// <param name="options">The serializer options in effect.</param>
    internal abstract void WriteAsObject(FormatWriter writer, object? value, FormatOptions options);
#if YAML

    /// <summary>
    /// Gets a value indicating whether the converter writes every value as one scalar, never opening a mapping or a
    /// sequence, so that no write of it records a failure: only opening a container past the depth limit, or entering a
    /// reference already being written, does.
    /// </summary>
    /// <value>
    /// <see langword="true" /> for the library's scalar converters; otherwise <see langword="false" />, as for every
    /// converter of the caller's.
    /// </value>
    internal virtual bool WritesScalar => false;
#endif
}
