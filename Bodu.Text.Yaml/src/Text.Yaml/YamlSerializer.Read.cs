// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializer.Read.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization.Converters;

namespace Bodu.Text.Yaml;

/// <summary>
/// Deserialization for <see cref="YamlSerializer" />.
/// </summary>
/// <remarks>
/// <para>
/// Deserialization consumes the forward-only <see cref="Utf8YamlReader" /> token stream directly rather than a
/// materialized document object model. The reader resolves anchors and aliases, expands merge keys, applies the
/// duplicate-key policy, and enforces the alias-expansion budget during its parse, so the converters observe a fully
/// composed stream and each of these behaviors is inherited unchanged.
/// </para>
/// <para>
/// The reader parses into a store each thread reuses: its source copy, rows and decoded text are rented from the shared
/// pools and returned when the deserialization ends, whether it succeeds or fails, so that a steady stream of
/// deserializations allocates nothing for the parse. A document or element the result holds views the store, which is
/// then left to it rather than reused.
/// </para>
/// </remarks>
public static partial class YamlSerializer
{
    /// <summary>
    /// Deserializes YAML text to a value of the specified type.
    /// </summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="yaml">The YAML source.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The source is valid YAML, but cannot be bound to <typeparamref name="T" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static T? Deserialize<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string yaml, YamlSerializerOptions? options = null)
    {
        ThrowHelper.ThrowIfNull(yaml);

        // The text is encoded straight into the rented source buffer the parse reads, so it is not copied again.
        YamlSerializerOptions o = options ?? s_defaultOptions;
        o.MakeReadOnly();
        YamlReaderStore store = YamlReaderStore.Rent();
        store.EncodeSource(yaml);
        return (T?)DeserializeCore(store, typeof(T), o);
    }

    /// <summary>
    /// Deserializes UTF-8 YAML to a value of the specified type.
    /// </summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML source.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The source is valid YAML, but cannot be bound to <typeparamref name="T" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static T? Deserialize<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(ReadOnlySpan<byte> utf8Yaml, YamlSerializerOptions? options = null) =>
        (T?)Deserialize(utf8Yaml, typeof(T), options);

    /// <summary>
    /// Deserializes UTF-8 YAML to a value of the specified type.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML source.</param>
    /// <param name="returnType">The target type.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="returnType" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The source is valid YAML, but cannot be bound to <paramref name="returnType" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static object? Deserialize(
        ReadOnlySpan<byte> utf8Yaml,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type returnType,
        YamlSerializerOptions? options = null)
    {
        ThrowHelper.ThrowIfNull(returnType);

        YamlSerializerOptions o = options ?? s_defaultOptions;
        o.MakeReadOnly();
        YamlReaderStore store = YamlReaderStore.Rent();
        store.CopySource(utf8Yaml);
        return DeserializeCore(store, returnType, o);
    }

    /// <summary>
    /// Deserializes a value of type <typeparamref name="T" /> by reading a stream of UTF-8 YAML bytes to its end.
    /// </summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="source">The readable stream containing the UTF-8 YAML bytes.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The deserialized value.</returns>
    /// <remarks>
    /// The stream is read to its end into an in-memory buffer before parsing begins: the method buffers the complete
    /// input rather than parsing incrementally, so peak memory includes the entire document.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="source" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="source" /> does not support reading.</exception>
    /// <exception cref="YamlFormatException">The stream contents are not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The stream contents are valid YAML, but cannot be bound to <typeparamref name="T" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static T? Deserialize<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(Stream source, YamlSerializerOptions? options = null)
    {
        ThrowHelper.ThrowIfNull(source);
        ThrowHelper.ThrowIfStreamNotReadable(source);

        using var memory = new MemoryStream();
        source.CopyTo(memory);
        return DeserializeBuffered<T>(memory, options);
    }

    /// <summary>
    /// Asynchronously deserializes a value of type <typeparamref name="T" /> by reading a stream of UTF-8 YAML bytes to
    /// its end.
    /// </summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="source">The readable stream containing the UTF-8 YAML bytes.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the read.</param>
    /// <returns>A task that yields the deserialized value.</returns>
    /// <remarks>
    /// The stream is copied to an in-memory buffer in full before parsing begins: the method buffers the complete input
    /// rather than parsing incrementally, so peak memory includes the entire document. Cancellation applies to reading
    /// the stream, not to the parse and bind that follow.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="source" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="source" /> does not support reading.</exception>
    /// <exception cref="YamlFormatException">The stream contents are not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The stream contents are valid YAML, but cannot be bound to <typeparamref name="T" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    public static async ValueTask<T?> DeserializeAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(Stream source, YamlSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowHelper.ThrowIfNull(source);
        ThrowHelper.ThrowIfStreamNotReadable(source);

        using var memory = new MemoryStream();
        await source.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
        return DeserializeBuffered<T>(memory, options);
    }

    /// <summary>
    /// Deserializes a value of type <typeparamref name="T" /> from the UTF-8 YAML a stream was copied into, parsing the
    /// memory stream's own buffer rather than a copy of it.
    /// </summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="memory">The memory stream holding the copied bytes.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> for the defaults.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="YamlFormatException">The bytes are not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The bytes are valid YAML, but cannot be bound to <typeparamref name="T" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    private static T? DeserializeBuffered<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(MemoryStream memory, YamlSerializerOptions? options)
    {
        YamlSerializerOptions o = options ?? s_defaultOptions;
        o.MakeReadOnly();
        YamlReaderStore store = YamlReaderStore.Rent();
        store.SetSource(memory.GetBuffer(), (int)memory.Length);
        return (T?)DeserializeCore(store, typeof(T), o);
    }

    /// <summary>
    /// Parses the source a rented store holds and binds it to a value of the specified type, returning the store when
    /// the deserialization ends, whether it succeeds or fails.
    /// </summary>
    /// <param name="store">The store <see cref="YamlReaderStore.Rent" /> returned, holding the source.</param>
    /// <param name="returnType">The target type.</param>
    /// <param name="options">The serializer options, made read-only.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    /// <exception cref="YamlSerializationException">
    /// The source is valid YAML, but cannot be bound to <paramref name="returnType" />.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    private static object? DeserializeCore(
        YamlReaderStore store,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type returnType,
        YamlSerializerOptions options)
    {
        Utf8YamlReader reader = default;
        try
        {
            reader = new Utf8YamlReader(store, new YamlReaderOptions
            {
                SpecVersion = options.SpecVersion,
                DuplicateKeyBehavior = options.DuplicateKeyBehavior,
                MergeKeyBehavior = options.MergeKeyBehavior,
                MaxDepth = options.MaxDepth,
            });

            // An empty document deserializes to the type's default rather than failing, so the converter - which
            // requires a positioned token - is resolved only once the document is known to carry a value.
            if (!reader.Read())
                return returnType.IsValueType ? Activator.CreateInstance(returnType) : null;

            object? value;
            try
            {
                value = options.GetRootConverter(returnType).ReadAsObject(ref reader, returnType, options);
            }
            catch (YamlSerializationException ex)
            {
                // A failure of the root value itself carries no position yet, so it takes the root token's.
                reader.StampPosition(ex);
                throw;
            }
            catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
            {
                // A conversion failure of the root value is a binding failure, as it is one level down, but at the
                // root, which no key names, so it carries no path.
                throw ChildBinder.Wrap(ref reader, returnType, ex, segment: null);
            }

            // A converter with no typed form returns an object that need not be of the return type: it is converted as
            // the generic overloads' cast converts it, or reported as the root value's conversion failure, as a
            // member's is.
            return IsValueOfType(value, returnType) ? value : ConvertRootValue(ref reader, value, returnType);
        }
        finally
        {
            // No copy of the reader outlives this call, so the store can serve the next one.
            YamlReaderStore.Return(store);
        }
    }

    /// <summary>
    /// Determines whether a value the root converter returned is a value of the return type as it stands.
    /// </summary>
    /// <param name="value">The value the root converter returned.</param>
    /// <param name="returnType">The return type.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is an instance of <paramref name="returnType" />, or is
    /// <see langword="null" /> and <paramref name="returnType" /> is a reference type or a nullable value type;
    /// otherwise <see langword="false" />.
    /// </returns>
    private static bool IsValueOfType(object? value, Type returnType) =>
        value is null
            ? !returnType.IsValueType || Nullable.GetUnderlyingType(returnType) is not null
            : returnType.IsInstanceOfType(value);

    /// <summary>
    /// Converts a value the root converter returned that is not a value of the return type as it stands, as a cast of
    /// the boxed value converts it, or reports it as the root value's conversion failure.
    /// </summary>
    /// <param name="reader">The reader, on the last token of the root value.</param>
    /// <param name="value">The value the root converter returned.</param>
    /// <param name="returnType">The return type.</param>
    /// <returns>The value the cast produces, boxed as <paramref name="returnType" />.</returns>
    /// <exception cref="YamlSerializationException">
    /// <paramref name="value" /> is <see langword="null" /> and <paramref name="returnType" /> is a value type that is
    /// not nullable, the cast fails, or <paramref name="returnType" /> cannot be a type argument, such as a byref-like
    /// or open generic type, and so has no value <paramref name="value" /> could be.
    /// </exception>
    /// <remarks>
    /// The cast is <see cref="CastRootValue{T}(object)" /> constructed for the return type, so it takes exactly what
    /// the generic overloads' cast takes, an enumeration's value of its underlying type among them, which a type test
    /// refuses.
    /// </remarks>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    private static object ConvertRootValue(ref Utf8YamlReader reader, object? value, Type returnType)
    {
        if (value is null) throw ValueConversionFailure.Create(ref reader, returnType, innerException: null);

        try
        {
            return typeof(YamlSerializer).GetMethod(nameof(CastRootValue), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(returnType)
                .Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [value], culture: null)!;
        }
        catch (Exception ex) when (ex is InvalidCastException or ArgumentException or InvalidOperationException)
        {
            // The cast fails, or the method cannot be constructed for the return type (an ArgumentException) or invoked
            // once constructed (an InvalidOperationException, for an open generic type).
            throw ValueConversionFailure.Create(ref reader, returnType, ex);
        }
    }

    /// <summary>
    /// Casts a value the root converter returned to the return type.
    /// </summary>
    /// <typeparam name="T">The return type.</typeparam>
    /// <param name="value">The value to cast.</param>
    /// <returns><paramref name="value" />, cast to <typeparamref name="T" />.</returns>
    /// <exception cref="InvalidCastException">
    /// <paramref name="value" /> cannot be cast to <typeparamref name="T" />.
    /// </exception>
    private static object? CastRootValue<T>(object value) =>
        (T)value;
}
