// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Provides an append-only writer that emits normalized TOML bytes to an <see cref="IBufferWriter{T}" />. Because
/// TOML's surface layout is a whole-document property, the writer is not progressive: it buffers every value into an
/// in-memory tree and serializes it when the root table is closed.
/// </summary>
/// <remarks>
/// <para>
/// The writer is a <see langword="ref struct" /> whose mutable state lives in shared managed objects - a stack of open
/// containers and the buffered value tree - so a copy taken by value continues to write to the same output. Whether a
/// table becomes a <c>[header]</c> block or an inline <c>{ … }</c> depends on where it sits in the finished document,
/// and arrays are inline, so the layout cannot be decided incrementally: the forward <c>Write*</c> calls only build the
/// tree.
/// </para>
/// <para>
/// Normalized emission happens once, when the outermost table is closed by the root <see cref="WriteEndTable" />. A
/// table's scalar and array members are written first as <c>key = value</c> lines, then its sub-tables as
/// <c>[dotted.path]</c> block headers (depth-first, in document order); an array whose every element is a table is
/// emitted as a run of <c>[[path]]</c> blocks. Arrays of non-table values are inline (<c>[1, 2, 3]</c>), and a table
/// that appears as an array element is an inline table (<c>{ a = 1, b = 2 }</c>). Keys are bare when they match the
/// bare-key grammar and basic-quoted otherwise; strings are basic-quoted with escaping; floats render <c>inf</c>,
/// <c>-inf</c>, and <c>nan</c> and otherwise use their shortest round-trippable spelling; date-times use the RFC 3339
/// form matching their kind.
/// </para>
/// <para>
/// A comment belongs to what is written around it: <see cref="WriteComment(string)" /> puts one on lines of its own
/// above what comes next, or at the end of the table or array that closes next, and
/// <see cref="WriteInlineComment(string)" /> puts one at the end of a line. It stays with that key, table or element
/// wherever the layout puts it.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var buffer = new ArrayBufferWriter<byte>();
/// var writer = new Utf8TomlWriter(buffer);
///
/// writer.WriteStartTable();             // the required root table
/// writer.WritePropertyName("name");
/// writer.WriteString("app");
/// writer.WritePropertyName("port");
/// writer.WriteInteger(8080);
///
/// writer.WritePropertyName("server");
/// writer.WriteStartTable();             // nested table, emitted as a [server] block
/// writer.WritePropertyName("host");
/// writer.WriteString("localhost");
/// writer.WriteEndTable();
///
/// writer.WriteEndTable();               // closing the root table emits the document
/// // buffer.WrittenSpan now holds the UTF-8 TOML bytes.
///]]>
/// </code>
/// </example>
public ref partial struct Utf8TomlWriter
{
    /// <summary>The writer's state, shared by every by-value copy of the writer: the destination, the depth limit, the open containers and the document written so far.</summary>
    /// <remarks>
    /// The writer holds nothing else, so a copy taken by value continues the same document, and the writer is passed to
    /// each converter in a single register.
    /// </remarks>
    private readonly State _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlWriter" /> struct.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    public Utf8TomlWriter(IBufferWriter<byte> output)
    {
        ThrowHelper.ThrowIfNull(output);

        _state = State.Rent(output, TomlLimits.AbsoluteMaxDepth, layout: null, stream: null, streamBuffer: null);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlWriter" /> struct using the supplied options.
    /// </summary>
    /// <param name="output">The destination buffer writer.</param>
    /// <param name="options">The writer options controlling the maximum nesting depth and the layout.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="output" /> is <see langword="null" />.
    /// </exception>
    /// <remarks>
    /// A <see cref="TomlWriterOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64 so that an unbounded configured value cannot drive the writer
    /// into a <see cref="StackOverflowException" />. Opening a container past that depth - a table or array nested
    /// deeper than the effective limit - throws <see cref="TomlSerializationException" />.
    /// </remarks>
    public Utf8TomlWriter(IBufferWriter<byte> output, TomlWriterOptions options)
    {
        ThrowHelper.ThrowIfNull(output);

        _state = State.Rent(output, EffectiveDepth(options), options.Layout, stream: null, streamBuffer: null);
    }

    /// <summary>
    /// Gets the serializer write state attached to this writer, or <see langword="null" /> when the writer is used
    /// directly rather than by the serializer.
    /// </summary>
    /// <value>The attached <see cref="TomlWriteStack" />, or <see langword="null" />.</value>
    internal readonly TomlWriteStack? WriteStack =>
        _state.WriteStack;

    /// <summary>
    /// Gets the current container nesting depth - the number of open tables and arrays.
    /// </summary>
    /// <value>The number of containers currently open.</value>
    internal readonly int Depth =>
        _state.Depth;

    /// <summary>
    /// Gets the effective maximum container nesting depth this writer enforces, after clamping to
    /// <see cref="TomlLimits.AbsoluteMaxDepth" />.
    /// </summary>
    /// <value>The effective maximum depth.</value>
    internal readonly int EffectiveMaxDepth =>
        _state.MaxDepth;

    /// <summary>
    /// Attaches the serializer write state to this writer so the converters can record depth and cycle failures
    /// cooperatively instead of throwing from deep in the recursion.
    /// </summary>
    /// <param name="state">The write state to attach.</param>
    internal readonly void AttachWriteStack(TomlWriteStack state) =>
        _state.WriteStack = state;

    /// <summary>
    /// Prepares a newly constructed writer for a serializer write: attaches the serializer write state and renders each
    /// value as it is written instead of buffering the document as a tree.
    /// </summary>
    /// <param name="state">The write state to attach.</param>
    /// <remarks>
    /// The document written is the one the buffered writer would write, and it reaches the destination at the same
    /// point, when the root table closes. The serializer ends the write with <see cref="EndSerialization" />.
    /// </remarks>
    internal readonly void BeginSerialization(TomlWriteStack state)
    {
        _state.WriteStack = state;
        _state.BeginRendering();
    }

    /// <summary>
    /// Ends a serializer write begun by <see cref="BeginSerialization" />, or any write by a writer that nothing else
    /// holds, whether it succeeded or failed, releasing the writer's state for reuse by the next writer constructed on
    /// this thread.
    /// </summary>
    /// <remarks>
    /// The writer, and every copy of it, must not be used afterwards: the serializer constructs a writer for each write
    /// and hands it to nothing that outlives the write, as does <see cref="Nodes.TomlNode.ToUtf8Bytes()" />.
    /// </remarks>
    internal readonly void EndSerialization() =>
        State.Return(_state);

    /// <summary>
    /// Prepares the writer for a whole document whose root table the caller is about to write: a writer that has
    /// written nothing renders each value as it is written instead of buffering the document as a tree.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the writer will render the document, which the caller then ends with
    /// <see cref="EndDocument" />; <see langword="false" /> when it already renders one, has a container open or has
    /// completed a document, and carries on as it is.
    /// </returns>
    /// <remarks>
    /// The document written is the one the buffered writer would write, and it reaches the destination at the same
    /// point, when the root table closes. A caller whose write fails leaves the document open, as a failed write leaves
    /// a buffered one, so the writer behaves the same afterwards; <see cref="Reset" /> discards either.
    /// </remarks>
    internal readonly bool BeginDocument() =>
        _state.BeginRendering();

    /// <summary>
    /// Ends the document begun by <see cref="BeginDocument" /> once its root table has closed, releasing the buffers it
    /// was rendered in. The writer stays complete.
    /// </summary>
    internal readonly void EndDocument() =>
        _state.EndRendering();

    /// <summary>
    /// Hands the table just opened the keys its object converter writes to it, each encoded once, so a writer rendering
    /// the document writes each from its encoding.
    /// </summary>
    /// <param name="keys">The keys, in the order the converter writes them.</param>
    /// <remarks>
    /// Each key is then written through <see cref="WritePropertyName(string)" /> as before, with the same checks and
    /// the same exceptions; a key that is one of these instances, at or after the last one written, simply needs
    /// neither its check for an unpaired surrogate nor, while every key of the table is one of them, its check for a
    /// duplicate. A writer that buffers its document ignores the keys.
    /// </remarks>
    internal readonly void UsePropertyKeys(TomlPropertyKeys keys)
    {
        State state = _state;
        if (state.Rendering)
            state.UseKeys(keys);
    }

    /// <summary>
    /// Writes the start of an array whose every element the caller will write as a table, which a writer rendering the
    /// document writes as a run of <c>[[header]]</c> sections as the elements arrive when the array is a table member.
    /// </summary>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the array would exceed the effective maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the array would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    /// <remarks>
    /// The array is otherwise the one <see cref="WriteStartArray()" /> starts, with the same checks; the caller must
    /// not write any element that is not a table into it.
    /// </remarks>
    internal readonly void WriteStartArrayOfTables()
    {
        State state = _state;
        if (state.Rendering)
            state.StartArray(tablesOnly: true);
        else
            WriteStartArray();
    }

    /// <summary>
    /// Writes the start of a table.
    /// </summary>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the table would exceed the effective maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, or when the enclosing container is a table with no pending
    /// property name.
    /// </exception>
    public readonly void WriteStartTable()
    {
        State state = _state;
        if (state.Rendering)
        {
            state.StartTable();
            return;
        }

        ThrowIfComplete();
        ThrowIfValueNeedsPropertyName();
        if (state.Frames.Count >= state.MaxDepth)
            throw new TomlSerializationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, state.MaxDepth));

        var frame = new TableFrame();
        state.Frames.Add(frame);
        state.BeginNode(frame.Table);
    }

    /// <summary>
    /// Writes the end of the current table.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no container is open, the innermost open container is not a table, or the table has a pending
    /// property name without a value.
    /// </exception>
    /// <remarks>
    /// Closing the outermost table serializes the buffered value tree to normalized TOML and writes the resulting UTF-8
    /// bytes to the destination buffer writer.
    /// </remarks>
    public readonly void WriteEndTable()
    {
        State state = _state;
        if (state.Rendering)
        {
            if (state.EndTable())
                state.CommitDocument();

            return;
        }

        List<Frame> frames = state.Frames;
        if (frames.Count == 0)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterNoOpenContainer);
        if (frames[^1] is not TableFrame frame)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterEndMismatch);
        if (frame.PendingKey is not null)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterPropertyNameWithoutValue);

        state.EndNode(frame.Table);
        frames.RemoveAt(frames.Count - 1);
        Emit(frame.Table);
    }

    /// <summary>
    /// Writes the start of an array.
    /// </summary>
    /// <exception cref="TomlSerializationException">
    /// Thrown when opening the array would exceed the effective maximum nesting depth.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the array would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteStartArray()
    {
        State state = _state;
        if (state.Rendering)
        {
            state.StartArray(tablesOnly: false);
            return;
        }

        ThrowIfComplete();
        if (state.Frames.Count == 0)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterRootMustBeTable);
        ThrowIfValueNeedsPropertyName();
        if (state.Frames.Count >= state.MaxDepth)
            throw new TomlSerializationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, state.MaxDepth));

        var frame = new ArrayFrame();
        state.Frames.Add(frame);
        state.BeginNode(frame.Array);
    }

    /// <summary>
    /// Writes the end of the current array.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no container is open or the innermost open container is not an array.
    /// </exception>
    public readonly void WriteEndArray()
    {
        State state = _state;
        if (state.Rendering)
        {
            state.EndArray();
            return;
        }

        List<Frame> frames = state.Frames;
        if (frames.Count == 0)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterNoOpenContainer);
        if (frames[^1] is not ArrayFrame frame)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterEndMismatch);

        state.EndNode(frame.Array);
        frames.RemoveAt(frames.Count - 1);
        Emit(frame.Array);
    }

    /// <summary>
    /// Writes the name of the table key whose value follows.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, the innermost open container is not a table, another property name
    /// is already pending, or <paramref name="name" /> has already been written to the current table.
    /// </exception>
    public readonly void WritePropertyName(string name)
    {
        ThrowHelper.ThrowIfNull(name);

        State state = _state;
        if (state.Rendering)
        {
            state.PropertyName(name);
            return;
        }

        ThrowIfUnpairedSurrogate(name);
        ThrowIfComplete();
        List<Frame> frames = state.Frames;
        if (frames.Count == 0 || frames[^1] is not TableFrame frame)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterPropertyNameOutsideTable);
        if (frame.PendingKey is not null)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterPropertyNamePending);
        if (frame.Table.ContainsKey(name))
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterDuplicateKey, name));

        frame.PendingKey = name;
    }

    /// <summary>
    /// Writes the name of the table key whose value follows, for a key the caller knows differs from every other key it
    /// writes to the current table, as <see cref="WritePropertyName(string)" /> writes it.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, the innermost open container is not a table, another property name
    /// is already pending, or <paramref name="name" /> has already been written to the current table.
    /// </exception>
    /// <remarks>
    /// A dictionary converter writes its keys here when no two of them can have the same text, so that while the table
    /// holds only those keys, a writer rendering the document need not compare each with the others. The checks and the
    /// exceptions are those of <see cref="WritePropertyName(string)" />; a writer that buffers its document writes the
    /// key through it.
    /// </remarks>
    internal readonly void WriteDistinctPropertyName(string name)
    {
        ThrowHelper.ThrowIfNull(name);

        State state = _state;
        if (state.Rendering)
            state.DistinctPropertyName(name);
        else
            WritePropertyName(name);
    }

    /// <summary>
    /// Writes a string value.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value" /> contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteString(string value)
    {
        ThrowHelper.ThrowIfNull(value);

        State state = _state;
        if (state.Rendering)
        {
            // The leading run of plain characters holds no surrogate, so only the rest of the value is checked for one,
            // and the run is copied as it is when the value is written.
            int plain = TomlTextEncoder.PlainLength(value);
            if (plain < value.Length && TomlTextEncoder.HasUnpairedSurrogate(value.AsSpan(plain)))
                throw new ArgumentException(TomlResourceStrings.Arg_Invalid_TomlUnpairedSurrogate, nameof(value));

            state.WriteString(value, plain);
            return;
        }

        ThrowIfUnpairedSurrogate(value);
        EmitScalar(TomlScalarWriterNode.FromString(value));
    }

    /// <summary>
    /// Writes a string value from the basic string it encodes to, made once by
    /// <see cref="TomlTextEncoder.EncodeString" />, so the value is written without being checked or encoded again.
    /// </summary>
    /// <param name="value">The string value, holding no unpaired surrogate.</param>
    /// <param name="encoded">
    /// The bytes <see cref="TomlTextEncoder.EncodeString" /> encodes <paramref name="value" /> to.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    /// <remarks>
    /// The value is written as <see cref="WriteString(string)" /> writes it, with the same checks of where the document
    /// stands, in the same order; the checks of the text itself, which it passes, are not made again. A writer that
    /// buffers its document writes the value through <see cref="WriteString(string)" />.
    /// </remarks>
    internal readonly void WriteEncodedString(string value, byte[] encoded)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteEncodedString(value, encoded);
        else
            WriteString(value);
    }

    /// <summary>
    /// Writes a 64-bit signed integer value.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteInteger(long value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteInteger(value);
        else
            EmitScalar(TomlScalarWriterNode.FromInt64(value));
    }

    /// <summary>
    /// Writes an IEEE 754 binary64 floating-point value.
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteFloat(double value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteFloat(value);
        else
            EmitScalar(TomlScalarWriterNode.FromDouble(value));
    }

    /// <summary>
    /// Writes a Boolean value.
    /// </summary>
    /// <param name="value">The Boolean value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteBoolean(bool value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteBoolean(value);
        else
            EmitScalar(TomlScalarWriterNode.FromBoolean(value));
    }

    /// <summary>
    /// Writes an offset date-time value in RFC 3339 form.
    /// </summary>
    /// <param name="value">The offset date-time value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteOffsetDateTime(DateTimeOffset value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteOffsetDateTime(value);
        else
            EmitScalar(TomlScalarWriterNode.FromDateTimeOffset(value));
    }

    /// <summary>
    /// Writes a local date-time value in RFC 3339 form, without any offset.
    /// </summary>
    /// <param name="value">The local date-time value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteLocalDateTime(DateTime value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteLocalDateTime(value);
        else
            EmitScalar(TomlScalarWriterNode.FromDateTime(value));
    }

    /// <summary>
    /// Writes a local date value in RFC 3339 form.
    /// </summary>
    /// <param name="value">The local date value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteLocalDate(DateOnly value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteLocalDate(value);
        else
            EmitScalar(TomlScalarWriterNode.FromDateOnly(value));
    }

    /// <summary>
    /// Writes a local time value in RFC 3339 form.
    /// </summary>
    /// <param name="value">The local time value.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the value would become the document root (the root of a TOML
    /// document must be a table), or when the enclosing container is a table with no pending property name.
    /// </exception>
    public readonly void WriteLocalTime(TimeOnly value)
    {
        State state = _state;
        if (state.Rendering)
            state.WriteLocalTime(value);
        else
            EmitScalar(TomlScalarWriterNode.FromTimeOnly(value));
    }

    /// <summary>
    /// Computes the effective maximum nesting depth for the supplied options.
    /// </summary>
    /// <param name="options">The writer options.</param>
    /// <returns>
    /// The configured depth clamped to <see cref="TomlLimits.AbsoluteMaxDepth" />, or that ceiling when the configured
    /// depth is zero or less.
    /// </returns>
    private static int EffectiveDepth(TomlWriterOptions options) =>
        options.MaxDepth <= 0 ? TomlLimits.AbsoluteMaxDepth : Math.Min(options.MaxDepth, TomlLimits.AbsoluteMaxDepth);

    /// <summary>
    /// Throws when <paramref name="value" /> contains an unpaired surrogate, which cannot be encoded as UTF-8.
    /// </summary>
    /// <param name="value">The string to validate.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value" /> contains an unpaired surrogate.
    /// </exception>
    private static void ThrowIfUnpairedSurrogate(string value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (TomlTextEncoder.HasUnpairedSurrogate(value))
            throw new ArgumentException(TomlResourceStrings.Arg_Invalid_TomlUnpairedSurrogate, paramName);
    }

    /// <summary>
    /// Throws when the document root has already been completed.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the document is complete.</exception>
    private readonly void ThrowIfComplete()
    {
        if (_state.IsComplete)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterDocumentComplete);
    }

    /// <summary>
    /// Throws when the innermost open container is a table with no pending property name, so a value cannot legally be
    /// added to it.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the enclosing table has no pending property name.
    /// </exception>
    private readonly void ThrowIfValueNeedsPropertyName()
    {
        List<Frame> frames = _state.Frames;
        if (frames.Count > 0 && frames[^1] is TableFrame { PendingKey: null })
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterValueWithoutKey);
    }

    /// <summary>
    /// Adds a scalar to the innermost open container, with the comments above it.
    /// </summary>
    /// <param name="node">The scalar.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, when the scalar would become the document root, or when the
    /// enclosing container is a table with no pending property name.
    /// </exception>
    private readonly void EmitScalar(TomlScalarWriterNode node)
    {
        Emit(node);
        _state.BeginNode(node);
    }

    /// <summary>
    /// Emits a completed value to the enclosing container, or records it as the root and serializes the document when
    /// the outermost container has been closed.
    /// </summary>
    /// <param name="node">The completed value node.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, or when the completed value would become a non-table document
    /// root.
    /// </exception>
    private readonly void Emit(TomlWriterNode node)
    {
        List<Frame> frames = _state.Frames;
        if (frames.Count == 0)
        {
            ThrowIfComplete();
            if (node is not TomlTableWriterNode table)
                throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterRootMustBeTable);

            _state.IsComplete = true;
            Serialize(table);
            return;
        }

        frames[^1].AddValue(node);
    }

    /// <summary>
    /// Serializes the completed root table to normalized TOML, emitting the UTF-8 bytes directly to the destination
    /// buffer writer without an intermediate document-sized buffer.
    /// </summary>
    /// <param name="root">The completed root table.</param>
    private readonly void Serialize(TomlTableWriterNode root)
    {
        State state = _state;
        if (state.Layout is not null)
        {
            state.CommitTree(root);
            return;
        }

        var emitter = new TomlUtf8Emitter(state.Output);
        TomlCanonicalWriter.WriteDocument(ref emitter, root);
        emitter.Complete();

        // In buffer-writer mode the bytes were delivered to the caller's writer; in stream mode they await Flush.
        if (state.Stream is null)
            state.Committed += emitter.BytesWritten;
        else
            state.Pending += emitter.BytesWritten;
    }

    /// <summary>
    /// Opens a value written on its own rather than as a document, so that the node written next, of any kind, is built
    /// as it is under a member's key and then written in its inline form by <see cref="WriteEndInlineValue" />.
    /// </summary>
    /// <remarks>
    /// The writer must be new, must write to a buffer writer, and must not be writing a serializer's document. The
    /// value is held as a document's root table holds a member's value, so it is checked, and counted against the depth
    /// limit, exactly as it is there, and an array may be written although a document's root must be a table.
    /// </remarks>
    internal readonly void WriteStartInlineValue()
    {
        State state = _state;
        Debug.Assert(state.Stream is null && !state.Rendering && state.Frames.Count == 0 && !state.IsComplete, "Only a new writer over a buffer writer writes an inline value.");

        state.Frames.Add(new InlineValueFrame());
    }

    /// <summary>
    /// Closes the value <see cref="WriteStartInlineValue" /> opened and writes it in the inline form a document writes
    /// after a member's key: a scalar in its TOML form, an array as <c>[v1, v2]</c> and a table as <c>{ k = v }</c>,
    /// with every element and member inline, completing the writer.
    /// </summary>
    internal readonly void WriteEndInlineValue()
    {
        State state = _state;
        List<Frame> frames = state.Frames;
        Debug.Assert(frames.Count == 1 && frames[0] is InlineValueFrame { Value: not null }, "One value has been written, and every container in it closed.");

        TomlWriterNode value = ((InlineValueFrame)frames[0]).Value!;
        frames.Clear();
        state.IsComplete = true;

        var emitter = new TomlUtf8Emitter(state.Output);
        TomlCanonicalWriter.WriteInlineValue(ref emitter, value, 0);
        emitter.Complete();
        state.Committed += emitter.BytesWritten;
    }
}
