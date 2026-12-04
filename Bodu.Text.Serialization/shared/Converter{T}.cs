// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Converter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
namespace Bodu.Text.Bencode.Serialization;

/// <summary>
/// Converts a value of type <typeparamref name="T" /> to and from the Bencode reader and writer. This is the base
/// authors derive to customize how a specific type is serialized.
/// </summary>
/// <typeparam name="T">The type the converter handles.</typeparam>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// public sealed class VersionConverter : BencodeConverter<Version>
/// {
///     public override Version Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options) =>
///         Version.Parse(reader.GetString());
///
///     public override void Write(Utf8BencodeWriter writer, Version value, BencodeSerializerOptions options) =>
///         writer.WriteString(value.ToString());
/// }
///]]>
/// </code>
/// </example>
public abstract class BencodeConverter<T>
    : BencodeConverter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeConverter{T}" /> class.
    /// </summary>
    protected BencodeConverter()
    {
    }
#elif TOML
namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Converts a value of type <typeparamref name="T" /> to and from the TOML reader and writer. This is the base authors
/// derive to customize how a specific type is serialized.
/// </summary>
/// <typeparam name="T">The type the converter handles.</typeparam>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// public sealed class VersionConverter : TomlConverter<Version>
/// {
///     public override Version Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
///         Version.Parse(reader.GetString());
///
///     public override void Write(Utf8TomlWriter writer, Version value, TomlSerializerOptions options) =>
///         writer.WriteString(value.ToString());
/// }
///]]>
/// </code>
/// </example>
public abstract class TomlConverter<T>
    : TomlConverter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TomlConverter{T}" /> class.
    /// </summary>
    protected TomlConverter()
    {
    }
#elif YAML
namespace Bodu.Text.Yaml.Serialization;

/// <summary>
/// Serves as the strongly-typed base for custom YAML converters that read and write values of type
/// <typeparamref name="T" />. This is the base authors derive to customize how a specific type is serialized.
/// </summary>
/// <typeparam name="T">The type handled by the converter.</typeparam>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// public sealed class VersionConverter : YamlConverter<Version>
/// {
///     public override Version Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
///         Version.Parse(reader.GetString());
///
///     public override void Write(Utf8YamlWriter writer, Version value, YamlSerializerOptions options) =>
///         writer.WriteString(value.ToString());
/// }
///]]>
/// </code>
/// </example>
public abstract class YamlConverter<T>
    : YamlConverter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YamlConverter{T}" /> class.
    /// </summary>
    protected YamlConverter()
    {
    }
#endif

    /// <summary>
    /// Determines whether the converter can convert the specified type.
    /// </summary>
    /// <param name="typeToConvert">The type to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="typeToConvert" /> is <typeparamref name="T" />; otherwise
    /// <see langword="false" />.
    /// </returns>
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert == typeof(T);

    /// <summary>
    /// Reads and converts a value of type <typeparamref name="T" /> from the reader.
    /// </summary>
    /// <param name="reader">The reader positioned on the first token of the value.</param>
    /// <param name="typeToConvert">The requested type.</param>
    /// <param name="options">The serializer options in effect.</param>
    /// <returns>The deserialized value.</returns>
    /// <remarks>
    /// On entry the reader is positioned on the value's first token. On return it must be positioned on the value's
    /// last token, so the caller can advance past the value with a single <see cref="FormatReader.Read" />.
    /// </remarks>
    public abstract T Read(ref FormatReader reader, Type typeToConvert, FormatOptions options);

    /// <summary>
    /// Writes a value of type <typeparamref name="T" /> to the writer.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options in effect.</param>
    public abstract void Write(FormatWriter writer, T value, FormatOptions options);

    /// <inheritdoc />
    internal sealed override object? ReadAsObject(ref FormatReader reader, Type typeToConvert, FormatOptions options) =>
        Read(ref reader, typeToConvert, options);

    /// <inheritdoc />
    internal sealed override void WriteAsObject(FormatWriter writer, object? value, FormatOptions options)
    {
        // Once a failure has been recorded, stop dispatching so the recursion unwinds through normal returns rather
        // than entering another converter on a document that will be discarded.
        if (writer.WriteStack is { HasFailure: true })
            return;

#if YAML
        // A null value always writes the YAML null scalar without consulting the converter. The depth ceiling is the
        // writer's: the serializer gives its writer the serializer's MaxDepth, and the writer reports a container
        // opened past it as the serializer's binding failure.
        if (value is null)
        {
            writer.WriteNull();
            return;
        }

        // The serializer writes through its writer only inside its own call of this method, at the root, so the writer
        // counts the calls in progress and returns its pooled state once the serializer's call has returned.
        writer.EnterConverterCall();
        Write(writer, (T)value, options);
        writer.ExitConverterCall();
#else
        Write(writer, (T)value!, options);
#endif
    }

    /// <summary>
    /// Writes a value of type <typeparamref name="T" /> without boxing it, applying the same checks as
    /// <see cref="WriteAsObject" /> before calling <see cref="Write" />.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options in effect.</param>
    internal void WriteValue(FormatWriter writer, T value, FormatOptions options)
    {
        if (writer.WriteStack is { HasFailure: true })
            return;

#if YAML
        if (value is null)
        {
            writer.WriteNull();
            return;
        }
#endif

        Write(writer, value, options);
    }
}
