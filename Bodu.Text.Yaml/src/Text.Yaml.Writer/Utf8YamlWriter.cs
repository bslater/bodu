// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Yaml.Serialization;

namespace Bodu.Text.Yaml.Writer;

/// <summary>
/// Provides a forward-only writer that emits a YAML document in block style to a UTF-8 buffer, in the manner of
/// <see cref="System.Text.Json.Utf8JsonWriter" />.
/// </summary>
/// <remarks>
/// <para>
/// The writer emits block mappings and sequences with configurable indentation, choosing the most compact safe scalar
/// presentation for each value (plain when unambiguous, otherwise double-quoted). A string is written plain only when
/// neither a YAML 1.2 nor a YAML 1.1 reader would read it as another value: a number, a boolean, null, a YAML 1.1
/// sexagesimal number such as <c>1:30</c>, or the merge key <c>&lt;&lt;</c>. Empty mappings and sequences are emitted
/// in the flow forms <c>{}</c> and <c>[]</c> so they round-trip as empty collections rather than null. A mapping key is
/// written as an implicit key (<c>key: value</c>) unless its written form is longer than the 1024 characters an
/// implicit key may hold, in which case it is written as an explicit key (<c>? key</c>), with the value indicator on
/// the next line.
/// </para>
/// <para>
/// The writer is a <see langword="ref struct" /> and cannot be boxed, stored on the heap, or captured by a lambda. Its
/// mutable state lives behind a single shared reference, so passing the writer by value hands the callee the same
/// in-progress document rather than an independent copy.
/// </para>
/// </remarks>
public ref partial struct Utf8YamlWriter
{
    /// <summary>The most characters a 64-bit integer formats to: a sign and nineteen digits.</summary>
    private const int MaxInt64Length = 20;

    /// <summary>The characters reserved for a double's round-trip form, with room for an appended <c>.0</c>.</summary>
    private const int MaxDoubleLength = 64;

    /// <summary>The writer's settings and mutable state, held behind a single reference so by-value copies of this <see langword="ref" /> <see langword="struct" /> observe and advance the same document, and a copy costs one register.</summary>
    /// <remarks>
    /// The state is taken from a cache the serializer returns it to once its write has ended, so a write through the
    /// serializer allocates no writer state once the cache holds one.
    /// </remarks>
    private readonly WriterState _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlWriter" /> struct.
    /// </summary>
    /// <param name="output">The buffer to which UTF-8 YAML is written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output" /> is <see langword="null" />.</exception>
    public Utf8YamlWriter(IBufferWriter<byte> output)
        : this(output, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlWriter" /> struct with options.
    /// </summary>
    /// <param name="output">The buffer to which UTF-8 YAML is written.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">The options specify an unsupported newline string.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options specify an out-of-range indentation width.</exception>
    public Utf8YamlWriter(IBufferWriter<byte> output, YamlWriterOptions options)
    {
        Bodu.ThrowHelper.ThrowIfNull(output);
        options.Validate();
        _state = WriterState.Rent(output, options.EffectiveIndentSize, options.EffectiveMaxDepth, options.EffectiveNewLine);
    }

    /// <summary>
    /// Gets the number of currently open containers, which the serializer consults before opening another.
    /// </summary>
    /// <value>The open container depth; zero at the document root.</value>
    internal readonly int CurrentDepth => _state.Depth;

    /// <summary>
    /// Gets the serializer write state attached to this writer, or <see langword="null" /> outside a serializer write.
    /// </summary>
    /// <value>The attached write state, or <see langword="null" />.</value>
    internal readonly YamlWriteStack? WriteStack => _state.WriteStack;

    /// <summary>
    /// Attaches the serializer's write state so converters can record an over-deep graph or a reference cycle
    /// cooperatively instead of throwing from deep in the recursion.
    /// </summary>
    /// <param name="state">The write state to attach.</param>
    /// <remarks>
    /// A writer with a write state attached is the serializer's, which writes through it only inside one converter call
    /// at the root: when that call returns, <see cref="ExitConverterCall" /> returns the writer's state to its cache.
    /// </remarks>
    internal readonly void AttachWriteStack(YamlWriteStack state) =>
        _state.WriteStack = state;

    /// <summary>
    /// Begins a block mapping at the current value position.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, the current container is a mapping with no pending key, or the
    /// container would be nested deeper than the maximum depth.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The container would be nested deeper than the maximum depth while the writer is driven by
    /// <see cref="YamlSerializer" />, which reports the failure with the path to the value.
    /// </exception>
    public void WriteStartMapping() => _state.OpenContainer(isMapping: true);

    /// <summary>
    /// Ends the current block mapping.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// There is no open container, the innermost open container is a sequence, or a key is awaiting its value.
    /// </exception>
    public void WriteEndMapping() => _state.CloseContainer(isMapping: true);

    /// <summary>
    /// Begins a block sequence at the current value position.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, the current container is a mapping with no pending key, or the
    /// container would be nested deeper than the maximum depth.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The container would be nested deeper than the maximum depth while the writer is driven by
    /// <see cref="YamlSerializer" />, which reports the failure with the path to the value.
    /// </exception>
    public void WriteStartSequence() => _state.OpenContainer(isMapping: false);

    /// <summary>
    /// Ends the current block sequence.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// There is no open container, or the innermost open container is a mapping.
    /// </exception>
    public void WriteEndSequence() => _state.CloseContainer(isMapping: false);

    /// <summary>
    /// Writes a mapping key. The next write supplies its value.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <remarks>
    /// A key whose written form, quotes included, is longer than the 1024 characters an implicit key may hold is
    /// written as an explicit key (<c>? key</c>), with the value indicator on the next line, so that the document stays
    /// readable.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="name" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="name" /> contains an unpaired surrogate.</exception>
    /// <exception cref="InvalidOperationException">
    /// The current container is not a mapping, or a key is already pending.
    /// </exception>
    public void WritePropertyName(string name)
    {
        Bodu.ThrowHelper.ThrowIfNull(name);
        _state.WritePropertyName(name);
    }

    /// <summary>
    /// Writes a string scalar value.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteString(string value)
    {
        Bodu.ThrowHelper.ThrowIfNull(value);
        _state.WriteString(value);
    }

    /// <summary>
    /// Writes an integer scalar value.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteInteger(long value) => _state.WriteInteger(value);

    /// <summary>
    /// Writes a floating-point scalar value.
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteDouble(double value) => _state.WriteDouble(value);

    /// <summary>
    /// Writes a boolean scalar value.
    /// </summary>
    /// <param name="value">The boolean value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteBoolean(bool value)
    {
        if (value)
            _state.EmitScalar("true"u8, 4);
        else
            _state.EmitScalar("false"u8, 5);
    }

    /// <summary>
    /// Writes a null scalar value.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteNull() => _state.EmitScalar("null"u8, 4);

    /// <summary>
    /// Writes a mapping key formatted once by <see cref="YamlEncodedKey.TryCreate(string)" />, as
    /// <see cref="WritePropertyName(string)" /> writes the text it was formatted from.
    /// </summary>
    /// <param name="key">The encoded key.</param>
    /// <exception cref="InvalidOperationException">
    /// The current container is not a mapping, or a key is already pending.
    /// </exception>
    internal readonly void WritePropertyName(YamlEncodedKey key) => _state.WritePropertyName(key);

    /// <summary>
    /// Writes a mapping key given as its UTF-8 bytes, as <see cref="WritePropertyName(string)" /> writes the text they
    /// decode to.
    /// </summary>
    /// <param name="utf8Name">The UTF-8 bytes of the key text, which are not kept.</param>
    /// <exception cref="InvalidOperationException">
    /// The current container is not a mapping, or a key is already pending.
    /// </exception>
    internal readonly void WritePropertyNameValue(scoped ReadOnlySpan<byte> utf8Name) =>
        _state.WritePropertyName(utf8Name);

    /// <summary>
    /// Writes a string scalar value already formatted by <see cref="TryFormatStringScalar(string, out string?)" />, as
    /// <see cref="WriteString(string)" /> writes the string it was formatted from.
    /// </summary>
    /// <param name="scalar">
    /// The scalar literal, as <see cref="TryFormatStringScalar(string, out string?)" /> gave it.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    internal readonly void WriteFormattedString(string scalar) => _state.EmitScalar(scalar);

    /// <summary>
    /// Writes a string scalar value given as its characters, as <see cref="WriteString(string)" /> writes the string
    /// they spell, so that a value formatted on the stack is written without a string.
    /// </summary>
    /// <param name="value">The characters of the string value.</param>
    /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    internal readonly void WriteStringValue(scoped ReadOnlySpan<char> value) =>
        _state.WriteString(value);

    /// <summary>
    /// Writes a string scalar value given as its UTF-8 bytes, as <see cref="WriteString(string)" /> writes the string
    /// they decode to, so that a value a document holds is written without a string.
    /// </summary>
    /// <param name="utf8Value">The UTF-8 bytes of the string value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    internal readonly void WriteStringValue(scoped ReadOnlySpan<byte> utf8Value) =>
        _state.WriteString(utf8Value);

    /// <summary>
    /// Writes a string scalar value already formatted, given as the UTF-8 bytes of the scalar literal, as
    /// <see cref="WriteFormattedString(string)" /> writes the literal they encode.
    /// </summary>
    /// <param name="utf8Scalar">
    /// The UTF-8 bytes of the scalar literal: a string's own text when <see cref="WriteString(string)" /> writes it
    /// plain, or the form <see cref="TryFormatStringScalar(string, out string?)" /> gives it.
    /// </param>
    /// <param name="scalarLength">
    /// The literal's length in UTF-16 code units, from which the span the line is written through is sized, as it is
    /// for the literal's characters.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    internal readonly void WriteFormattedString(scoped ReadOnlySpan<byte> utf8Scalar, int scalarLength) =>
        _state.EmitScalar(utf8Scalar, scalarLength);

    /// <summary>
    /// Records that a converter has begun writing through this writer.
    /// </summary>
    internal readonly void EnterConverterCall() => _state.EnterConverterCall();

    /// <summary>
    /// Records that a converter has finished writing through this writer; when the call was the serializer's at the
    /// root, the serializer's write has ended, and the writer's state returns to its cache.
    /// </summary>
    internal readonly void ExitConverterCall() => _state.ExitConverterCall();
}
