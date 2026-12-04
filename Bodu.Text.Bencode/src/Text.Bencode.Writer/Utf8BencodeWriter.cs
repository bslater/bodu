// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Bencode.Serialization;

namespace Bodu.Text.Bencode.Writer;

/// <summary>
/// Provides a forward-only writer that emits canonical Bencode (BEP 3) bytes to an <see cref="IBufferWriter{T}" />.
/// Because the grammar requires dictionary keys in ascending bytewise order, the writer buffers each dictionary's
/// entries and sorts them when the dictionary is closed; values at the root and inside lists stream directly to the
/// destination.
/// </summary>
/// <remarks>
/// <para>
/// The writer is a <see langword="ref struct" /> whose mutable state lives in shared managed buffers, so a copy taken
/// by value continues to write to the same output. Booleans, floating-point values, and date-times have no Bencode
/// representation and must be reduced to an integer or byte string by a converter before they are written.
/// </para>
/// <para>
/// The writer validates the call sequence against the canonical grammar: a property name may only be written inside an
/// open dictionary, every dictionary value must follow a property name, container ends must match the open container
/// kind, a dictionary containing duplicate keys is rejected when it is closed, and a second root value is rejected
/// unless <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is set.
/// </para>
/// <para>
/// Scalars and lists written outside any dictionary are emitted to the destination as they are written; bytes that
/// belong to an open dictionary are held in that dictionary's buffer until it closes, because the canonical key order
/// is only known at that point. A consequence of streaming is that a write failing partway through a document leaves
/// the bytes already emitted in the destination - discard the destination when any write throws, and assert
/// <see cref="CurrentDepth" /> is zero before consuming it.
/// </para>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var output = new ArrayBufferWriter<byte>();
/// var writer = new Utf8BencodeWriter(output);
///
/// writer.WriteStartDictionary();
/// writer.WriteString("cow", "moo");   // keys are sorted on close
/// writer.WriteInteger("age", 42);
/// writer.WriteEndDictionary();
///
/// // output.WrittenSpan now holds canonical "d3:agei42e3:cow3:mooe".
///]]>
/// </code>
/// </example>
/// </remarks>
public ref partial struct Utf8BencodeWriter
{
    /// <summary>The writer's settings and mutable state - the destination, the container stack, and the buffer that holds the bytes of the open dictionaries - held behind a single reference, so that every by-value copy of the writer writes the same document and a copy costs one register.</summary>
    /// <remarks>
    /// The field is <see langword="readonly" /> and assigned once at construction. The state is taken from a cache the
    /// serializer returns it to once its write has ended, so a write through the serializer allocates no writer state
    /// once the cache holds one.
    /// </remarks>
    private readonly WriterState _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8BencodeWriter" /> struct.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8BencodeWriter(IBufferWriter<byte> output)
    {
        ThrowHelper.ThrowIfNull(output);

        _state = WriterState.Rent(output, BencodeLimits.AbsoluteMaxDepth, allowMultipleRootValues: false);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8BencodeWriter" /> struct using the supplied options.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options controlling the maximum nesting depth and root-value policy.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    /// <remarks>
    /// A <see cref="BencodeWriterOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64 so that an unbounded configured value cannot drive the writer
    /// into a <see cref="StackOverflowException" />. Opening a list or dictionary past that depth throws
    /// <see cref="BencodeSerializationException" />.
    /// </remarks>
    public Utf8BencodeWriter(IBufferWriter<byte> output, BencodeWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(output);

        int maxDepth = options.MaxDepth <= 0 ? BencodeLimits.AbsoluteMaxDepth : Math.Min(options.MaxDepth, BencodeLimits.AbsoluteMaxDepth);
        _state = WriterState.Rent(output, maxDepth, options.AllowMultipleRootValues);
    }

    /// <summary>
    /// Gets the current container nesting depth.
    /// </summary>
    /// <value>The number of open containers, where zero means the writer is at the document root.</value>
    /// <remarks>
    /// A document is complete only when the depth has returned to zero: an unclosed dictionary's bytes never reach the
    /// destination, and an unclosed list leaves the output without its terminating <c>e</c>. Callers driving the writer
    /// manually can assert this property is zero before consuming the destination.
    /// </remarks>
    public readonly int CurrentDepth =>
        _state.Depth;

    /// <summary>
    /// Gets the customizations the writer was created with.
    /// </summary>
    /// <value>
    /// The effective options, with <see cref="BencodeWriterOptions.MaxDepth" /> carrying the resolved value rather than
    /// a zero placeholder.
    /// </value>
    public readonly BencodeWriterOptions Options =>
        new()
        {
            MaxDepth = _state.MaxDepth,
            AllowMultipleRootValues = _state.AllowMultipleRootValues,
        };

    /// <summary>
    /// Gets the effective maximum container nesting depth this writer enforces, after clamping to
    /// <see cref="BencodeLimits.AbsoluteMaxDepth" />.
    /// </summary>
    /// <value>The effective maximum depth.</value>
    internal readonly int EffectiveMaxDepth =>
        _state.MaxDepth;

    /// <summary>
    /// Gets the serializer write state attached to this writer, which is not attached (its
    /// <see cref="BencodeWriteStack.IsAttached" /> is <see langword="false" />) when the writer is used directly rather
    /// than by the serializer.
    /// </summary>
    /// <value>The attached <see cref="BencodeWriteStack" />, or an unattached one.</value>
    internal readonly BencodeWriteStack WriteStack =>
        _state.WriteStack;

    /// <summary>
    /// Attaches the serializer write state to this writer so the converters can record an over-deep graph cooperatively
    /// instead of throwing from deep in the recursion, and so that the write state hands the writer's state back to its
    /// cache once the serializer's write has ended.
    /// </summary>
    /// <param name="state">The write state to attach.</param>
    internal readonly void AttachWriteStack(BencodeWriteStack state)
    {
        _state.WriteStack = state;
        state.AttachWriter(_state);
    }

    /// <summary>
    /// Writes the start of a list.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the list is opened directly inside a dictionary before a property name has been written, or when a
    /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is
    /// not set.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the list would exceed the configured maximum nesting depth.
    /// </exception>
    public readonly void WriteStartList() =>
        _state.WriteStartList();

    /// <summary>
    /// Writes the end of the current list.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no container is open, or when the currently open container is not a list.
    /// </exception>
    public readonly void WriteEndList() =>
        _state.WriteEndList();

    /// <summary>
    /// Writes the start of a dictionary.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the dictionary is opened directly inside a dictionary before a property name has been written, or
    /// when a complete root value has already been written and
    /// <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is not set.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the dictionary would exceed the configured maximum nesting depth.
    /// </exception>
    /// <remarks>
    /// No bytes are emitted until the dictionary closes: entries must be reordered into ascending bytewise key order,
    /// so the dictionary's content accumulates in a private buffer that <see cref="WriteEndDictionary" /> flushes.
    /// </remarks>
    public readonly void WriteStartDictionary() =>
        _state.WriteStartDictionary(FrameKind.Dictionary);

    /// <summary>
    /// Writes the end of the current dictionary, emitting its entries in ascending bytewise key order.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no container is open, when the currently open container is not a dictionary, or when a property name
    /// is still awaiting its value.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when the dictionary contains more than one entry for the same key, which canonical Bencode forbids.
    /// </exception>
    public readonly void WriteEndDictionary() =>
        _state.WriteEndDictionary();

    /// <summary>
    /// Writes the name of the dictionary key whose value follows.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WritePropertyName(ReadOnlySpan<byte> name) =>
        _state.WritePropertyName(name);

    /// <summary>
    /// Writes the name of the dictionary key whose value follows, encoding the name as UTF-8.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WritePropertyName(string name)
    {
        ThrowHelper.ThrowIfNull(name);
        _state.WritePropertyName(name.AsSpan());
    }

    /// <summary>
    /// Writes the name of the dictionary key whose value follows, encoding the characters as UTF-8.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WritePropertyName(ReadOnlySpan<char> name) =>
        _state.WritePropertyName(name);

    /// <summary>
    /// Writes an integer value.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the value is written directly inside a dictionary before a property name has been written, or when a
    /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is
    /// not set.
    /// </exception>
    public readonly void WriteInteger(long value) =>
        _state.WriteInteger(value);

    /// <summary>
    /// Writes an unsigned integer value, permitting the full <see cref="ulong" /> range.
    /// </summary>
    /// <param name="value">The unsigned integer value.</param>
    /// <remarks>
    /// Bencode integers are arbitrary-precision in BEP 3, so values between <see cref="long.MaxValue" /> and
    /// <see cref="ulong.MaxValue" /> are valid documents even though they exceed the writer's signed 64-bit overload. A
    /// reader consuming such a value must use <see cref="Reader.Utf8BencodeReader.GetUInt64" /> rather than
    /// <see cref="Reader.Utf8BencodeReader.GetInt64" />.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the value is written directly inside a dictionary before a property name has been written, or when a
    /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is
    /// not set.
    /// </exception>
    public readonly void WriteInteger(ulong value) =>
        _state.WriteInteger(value);

    /// <summary>
    /// Writes a byte-string value.
    /// </summary>
    /// <param name="value">The byte-string content.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the value is written directly inside a dictionary before a property name has been written, or when a
    /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is
    /// not set.
    /// </exception>
    public readonly void WriteByteString(ReadOnlySpan<byte> value) =>
        _state.WriteByteString(value);

    /// <summary>
    /// Writes a string value, encoding it as a UTF-8 byte string.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the value is written directly inside a dictionary before a property name has been written, or when a
    /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is
    /// not set.
    /// </exception>
    public readonly void WriteString(string value)
    {
        ThrowHelper.ThrowIfNull(value);
        _state.WriteString(value);
    }

    /// <summary>
    /// Writes a property name and the start of a list as its value, combining <see cref="WritePropertyName(string)" />
    /// and <see cref="WriteStartList()" />.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the list would exceed the configured maximum nesting depth.
    /// </exception>
    public readonly void WriteStartList(string name)
    {
        WritePropertyName(name);
        WriteStartList();
    }

    /// <summary>
    /// Writes a property name and the start of a list as its value.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the list would exceed the configured maximum nesting depth.
    /// </exception>
    public readonly void WriteStartList(ReadOnlySpan<byte> name)
    {
        WritePropertyName(name);
        WriteStartList();
    }

    /// <summary>
    /// Writes a property name and the start of a dictionary as its value, combining
    /// <see cref="WritePropertyName(string)" /> and <see cref="WriteStartDictionary()" />.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the dictionary would exceed the configured maximum nesting depth.
    /// </exception>
    public readonly void WriteStartDictionary(string name)
    {
        WritePropertyName(name);
        WriteStartDictionary();
    }

    /// <summary>
    /// Writes a property name and the start of a dictionary as its value.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the dictionary would exceed the configured maximum nesting depth.
    /// </exception>
    public readonly void WriteStartDictionary(ReadOnlySpan<byte> name)
    {
        WritePropertyName(name);
        WriteStartDictionary();
    }

    /// <summary>
    /// Writes a property name and an integer value in one call.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <param name="value">The integer value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteInteger(string name, long value)
    {
        WritePropertyName(name);
        WriteInteger(value);
    }

    /// <summary>
    /// Writes a property name and an integer value in one call.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <param name="value">The integer value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteInteger(ReadOnlySpan<byte> name, long value)
    {
        WritePropertyName(name);
        WriteInteger(value);
    }

    /// <summary>
    /// Writes a property name and an unsigned integer value in one call, permitting the full <see cref="ulong" />
    /// range.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <param name="value">The unsigned integer value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteInteger(string name, ulong value)
    {
        WritePropertyName(name);
        WriteInteger(value);
    }

    /// <summary>
    /// Writes a property name and an unsigned integer value in one call, permitting the full <see cref="ulong" />
    /// range.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <param name="value">The unsigned integer value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteInteger(ReadOnlySpan<byte> name, ulong value)
    {
        WritePropertyName(name);
        WriteInteger(value);
    }

    /// <summary>
    /// Writes a property name and a byte-string value in one call.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <param name="value">The byte-string content.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteByteString(string name, ReadOnlySpan<byte> value)
    {
        WritePropertyName(name);
        WriteByteString(value);
    }

    /// <summary>
    /// Writes a property name and a byte-string value in one call.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <param name="value">The byte-string content.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteByteString(ReadOnlySpan<byte> name, ReadOnlySpan<byte> value)
    {
        WritePropertyName(name);
        WriteByteString(value);
    }

    /// <summary>
    /// Writes a property name and a string value in one call, encoding both as UTF-8.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> or <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteString(string name, string value)
    {
        ThrowHelper.ThrowIfNull(value);

        WritePropertyName(name);
        WriteString(value);
    }

    /// <summary>
    /// Writes a property name and a string value in one call, encoding the value as UTF-8.
    /// </summary>
    /// <param name="name">The key bytes.</param>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    public readonly void WriteString(ReadOnlySpan<byte> name, string value)
    {
        ThrowHelper.ThrowIfNull(value);

        WritePropertyName(name);
        WriteString(value);
    }

    /// <summary>
    /// Writes a pre-encoded Bencode value verbatim. Supports round-tripping verified slices such as a torrent's
    /// <c>info</c> dictionary without re-encoding.
    /// </summary>
    /// <param name="value">The complete, already-encoded Bencode value bytes.</param>
    /// <param name="skipInputValidation">
    /// <see langword="true" /> to write the bytes without verifying they form a single complete Bencode value.
    /// </param>
    /// <exception cref="BencodeFormatException">
    /// Thrown when validation is enabled and <paramref name="value" /> is not exactly one complete, canonical Bencode
    /// value.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the value is written directly inside a dictionary before a property name has been written, or when a
    /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is
    /// not set.
    /// </exception>
    /// <remarks>
    /// Validation parses <paramref name="value" /> with a standalone <see cref="Reader.Utf8BencodeReader" /> using the
    /// default maximum depth; the payload's nesting is not counted against this writer's configured
    /// <see cref="BencodeWriterOptions.MaxDepth" />. When validation is skipped the caller is responsible for the bytes
    /// being canonical - non-canonical bytes produce a document this library's reader rejects.
    /// </remarks>
    public readonly void WriteRawValue(ReadOnlySpan<byte> value, bool skipInputValidation = false)
    {
        if (!skipInputValidation)
            ValidateRawValue(value);

        _state.WriteRawValue(value);
    }

    /// <summary>
    /// Verifies that the supplied bytes form exactly one complete Bencode value.
    /// </summary>
    /// <param name="value">The bytes to validate.</param>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the bytes are empty, malformed, or carry trailing data after the first value.
    /// </exception>
    private static void ValidateRawValue(ReadOnlySpan<byte> value)
    {
        var reader = new Reader.Utf8BencodeReader(value);
        if (!reader.Read())
            throw new BencodeFormatException(BencodeResourceStrings.Format_Invalid_BencodeUnexpectedEndOfData, 0);

        // Skip consumes the whole subtree when the first token opens a container; the trailing Read then enforces
        // that nothing follows the single root value.
        reader.Skip();
        _ = reader.Read();
    }
}
