// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializer.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Provides static methods to serialize objects to YAML and deserialize YAML to objects, in the manner of
/// <see cref="System.Text.Json.JsonSerializer" />.
/// </summary>
/// <remarks>
/// The serializer maps public properties (and optionally fields) of plain CLR types, the built-in scalar and collection
/// types, dictionaries keyed by <see cref="string" />, a fixed-width integer type, an enumeration, <see cref="Guid" />,
/// <see cref="bool" />, or <see cref="char" />, and enumerations. Mapping is driven by converters resolved through
/// <see cref="YamlSerializerOptions.GetConverter(Type)" /> over the shared serialization metadata; custom behavior is
/// supplied through <see cref="YamlConverter{T}" /> instances registered on <see cref="YamlSerializerOptions" />.
/// </remarks>
public static partial class YamlSerializer
{
    /// <summary>The shared default options used when a caller passes <see langword="null" />.</summary>
    private static readonly YamlSerializerOptions s_defaultOptions = new();

    /// <summary>
    /// Serializes a value to a YAML string.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The YAML representation of <paramref name="value" />.</returns>
    /// <exception cref="ArgumentException">A string or key in the value contains an unpaired surrogate.</exception>
    /// <exception cref="NotSupportedException">No converter is configured for a type that is encountered.</exception>
    /// <exception cref="InvalidOperationException">
    /// A type maps more than one member to the same YAML key, or a converter attribute or converter factory is
    /// misconfigured.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The value cannot be represented in YAML: it holds a reference cycle, nests deeper than
    /// <see cref="YamlSerializerOptions.MaxDepth" />, maps more than one dictionary or extension-data entry to the same
    /// key, or holds an enumeration value that its converter refuses to write.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static string Serialize<T>(T value, YamlSerializerOptions? options = null) =>
        Serialize(value, typeof(T), options);

    /// <summary>
    /// Serializes a value of the specified type to a YAML string.
    /// </summary>
    /// <param name="value">The value to serialize.</param>
    /// <param name="inputType">The declared type of the value.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The YAML representation of <paramref name="value" />.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inputType" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">A string or key in the value contains an unpaired surrogate.</exception>
    /// <exception cref="NotSupportedException">No converter is configured for a type that is encountered.</exception>
    /// <exception cref="InvalidOperationException">
    /// A type maps more than one member to the same YAML key, or a converter attribute or converter factory is
    /// misconfigured.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The value cannot be represented in YAML: it holds a reference cycle, nests deeper than
    /// <see cref="YamlSerializerOptions.MaxDepth" />, maps more than one dictionary or extension-data entry to the same
    /// key, or holds an enumeration value that its converter refuses to write.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static string Serialize(object? value, Type inputType, YamlSerializerOptions? options = null)
    {
        ThrowHelper.ThrowIfNull(inputType);

        var buffer = new ArrayBufferWriter<byte>();
        SerializeCore(buffer, value, inputType, options ?? s_defaultOptions);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Serializes a value as UTF-8 YAML to the supplied buffer writer.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="destination">The buffer writer that receives the UTF-8 YAML bytes.</param>
    /// <param name="value">The value to serialize.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="destination" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">A string or key in the value contains an unpaired surrogate.</exception>
    /// <exception cref="NotSupportedException">No converter is configured for a type that is encountered.</exception>
    /// <exception cref="InvalidOperationException">
    /// A type maps more than one member to the same YAML key, or a converter attribute or converter factory is
    /// misconfigured.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The value cannot be represented in YAML: it holds a reference cycle, nests deeper than
    /// <see cref="YamlSerializerOptions.MaxDepth" />, maps more than one dictionary or extension-data entry to the same
    /// key, or holds an enumeration value that its converter refuses to write.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static void Serialize<T>(IBufferWriter<byte> destination, T value, YamlSerializerOptions? options = null)
    {
        ThrowHelper.ThrowIfNull(destination);

        SerializeCore(destination, value, typeof(T), options ?? s_defaultOptions);
    }

    /// <summary>
    /// Asynchronously serializes a value as UTF-8 YAML to the supplied stream.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="destination">The stream that receives the UTF-8 YAML bytes.</param>
    /// <param name="value">The value to serialize.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the write.</param>
    /// <returns>A task that completes when the value has been written.</returns>
    /// <remarks>
    /// The value is serialized into an in-memory buffer in full and then written to the stream in a single asynchronous
    /// operation: the method buffers the complete output rather than streaming it, so peak memory includes the entire
    /// rendered document. Cancellation applies to the final write, not to the serialization that precedes it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="destination" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="destination" /> does not support writing, or when a string or key in the value
    /// contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="NotSupportedException">No converter is configured for a type that is encountered.</exception>
    /// <exception cref="InvalidOperationException">
    /// A type maps more than one member to the same YAML key, or a converter attribute or converter factory is
    /// misconfigured.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The value cannot be represented in YAML: it holds a reference cycle, nests deeper than
    /// <see cref="YamlSerializerOptions.MaxDepth" />, maps more than one dictionary or extension-data entry to the same
    /// key, or holds an enumeration value that its converter refuses to write.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static ValueTask SerializeAsync<T>(Stream destination, T value, YamlSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowHelper.ThrowIfNull(destination);
        ThrowHelper.ThrowIfStreamNotWritable(destination);

        var buffer = new ArrayBufferWriter<byte>();
        SerializeCore(buffer, value, typeof(T), options ?? s_defaultOptions);
        return destination.WriteAsync(buffer.WrittenMemory, cancellationToken);
    }

    /// <summary>
    /// Serializes a value as UTF-8 YAML to the supplied buffer writer, resolving the root converter from the declared
    /// type.
    /// </summary>
    /// <param name="destination">The buffer writer that receives the UTF-8 YAML bytes.</param>
    /// <param name="value">The value to serialize.</param>
    /// <param name="inputType">The declared type of the value.</param>
    /// <param name="options">The serializer options.</param>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    private static void SerializeCore(IBufferWriter<byte> destination, object? value, Type inputType, YamlSerializerOptions options)
    {
        options.MakeReadOnly();

        // The writer enforces the serializer's own depth, so a graph that nests too deep fails at MaxDepth with the
        // serializer's error rather than at the writer's default with a usage error.
        var writer = new Utf8YamlWriter(destination, new YamlWriterOptions { MaxDepth = options.EffectiveMaxDepth });

        // Attach the serializer write state so the converters report a reference cycle cooperatively and unwind
        // through returns; the single recorded failure is thrown once here at the root boundary. The state is taken
        // from a per-thread cache, so a write allocates none once the thread has written a document, and is handed
        // back cleared of the path, the references in progress and the failure however the write ends.
        YamlWriteStack state = YamlWriteStack.Rent();
        try
        {
            writer.AttachWriteStack(state);

            // A null root writes the null scalar without resolving a converter, so a null value paired with a type the
            // converter pipeline does not support still serializes, as it always has.
            if (value is null)
                writer.WriteNull();
            else
                options.GetRootConverter(inputType).WriteAsObject(writer, value, options);

            state.ThrowIfFailed();
        }
        finally
        {
            YamlWriteStack.Return(state);
        }
    }
}
