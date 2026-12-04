// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SerializerEngine.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
using Bodu.Text.Toml.Serialization.Converters;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization;
#elif TOML
namespace Bodu.Text.Toml.Serialization;
#endif

/// <summary>
/// Drives serialization and deserialization between a strongly-typed value and the format's reader and writer,
/// resolving the root converter from the options and delegating to it.
/// </summary>
/// <remarks>
/// This type is the bridge the format's serializer facade calls once it has built a reader over the source bytes or a
/// writer over its output.
/// </remarks>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal static class SerializerEngine
{
    /// <summary>
    /// Serializes a value of type <typeparamref name="T" /> to the writer.
    /// </summary>
    /// <typeparam name="T">The type to serialize.</typeparam>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The value to serialize.</param>
    /// <param name="options">The serializer options.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    internal static void Serialize<T>(FormatWriter writer, T value, FormatOptions options)
    {
        ThrowHelper.ThrowIfNull(options);

        options.MakeReadOnly();

#if TOML
        // The write state and the writer's own state are taken from per-thread caches, so a write allocates neither
        // once the thread has written a document, and both are handed back however the write ends: the write stack
        // cleared of the path, the references in progress and the failure, and the writer's state of the document and
        // the destination. The writer is the one the serializer constructed for this write, which nothing else holds.
        FormatWriteStack state = FormatWriteStack.Rent();
        try
        {
            // The converters record a failure (an over-deep graph, or a reference cycle) cooperatively and unwind
            // through returns; the single recorded failure is thrown once here, at the shallow root boundary, rather
            // than from the deepest recursive frame.
            writer.BeginSerialization(state);

            FormatConverter converter = options.GetRootConverter(typeof(T));
            if (converter is TomlConverter<T> typed)
                typed.WriteValue(writer, value, options);
            else
                converter.WriteAsObject(writer, value, options);

            state.ThrowIfFailed();
        }
        finally
        {
            writer.EndSerialization();
            FormatWriteStack.Return(state);
        }
#else
        // Attach the serializer write state so the converters record a failure (an over-deep graph, or whatever else
        // the format's write stack detects) cooperatively and unwind through returns; the single recorded failure is
        // thrown once here, at the shallow root boundary, rather than from the deepest recursive frame.
        var state = new FormatWriteStack();
        writer.AttachWriteStack(state);

        FormatConverter converter = options.GetRootConverter(typeof(T));
        converter.WriteAsObject(writer, value, options);

        state.ThrowIfFailed();
#endif
    }

    /// <summary>
    /// Deserializes a value of type <typeparamref name="T" /> from the reader.
    /// </summary>
    /// <typeparam name="T">The type to deserialize.</typeparam>
    /// <param name="reader">The reader over the source bytes.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="FormatSerializationException">
    /// Thrown when the document cannot be bound to <typeparamref name="T" />.
    /// </exception>
    internal static T Deserialize<T>(ref FormatReader reader, FormatOptions options)
    {
        ThrowHelper.ThrowIfNull(options);

        options.MakeReadOnly();
        FormatConverter converter = options.GetConverter(typeof(T));

        if (!reader.Read())
            throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_UnexpectedEndOfInput, typeof(T)));

        // A converter of the declared type itself reads the value typed, so a value type is not boxed; any other reads it
        // as an object, as every converter once did, and the root value it returns is cast as it always was.
        var typed = new TypedConverter<T>(converter);
        return typed.IsTyped
            ? typed.Read(ref reader, options)
            : (T)converter.ReadAsObject(ref reader, typeof(T), options)!;
    }
}
