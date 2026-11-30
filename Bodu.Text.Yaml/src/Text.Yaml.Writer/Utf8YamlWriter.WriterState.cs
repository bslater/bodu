// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.WriterState.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Serialization;

namespace Bodu.Text.Yaml.Writer;

public ref partial struct Utf8YamlWriter
{
    /// <summary>
    /// Holds a writer's settings and mutable state behind a single reference, so every by-value copy of the writer
    /// shares it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each scalar is written as one line - its indentation, its key or dash, its text, and the line break - through a
    /// single span of the destination. A key formatted once for every instance of a type is copied as UTF-8; any other
    /// key and every value are encoded straight into the span, a value that needs quoting escaped as it is encoded.
    /// </para>
    /// <para>
    /// A state is taken from a per-thread cache when a writer is created. The serializer, which attaches its write
    /// state, writes through the writer only inside one converter call at the root, and when that call returns the
    /// state is cleared of its references to the destination, the write state and the keys, and kept for the next
    /// writer created on the thread. A writer created directly keeps its state, which the garbage collector reclaims
    /// with it.
    /// </para>
    /// </remarks>
    internal sealed partial class WriterState
    {
        /// <summary>The number of frames a new state can hold before its frame array grows.</summary>
        private const int InitialFrameCapacity = 8;

        /// <summary>The longest double-quoted value written through one span; a longer one is escaped and written in pieces of this many characters.</summary>
        private const int QuotedChunkLength = 4096;

        /// <summary>The state kept for the next writer created on this thread, or <see langword="null" /> when none is kept.</summary>
        [ThreadStatic]
        private static WriterState? s_threadCache;

        /// <summary>The container tracking stack; one frame per open mapping or sequence.</summary>
        private Frame[] _stack = new Frame[InitialFrameCapacity];

        /// <summary>The buffer to which UTF-8 YAML is written.</summary>
        private IBufferWriter<byte> _output = null!;

        /// <summary>The number of spaces emitted per level of block indentation.</summary>
        private int _indentSize;

        /// <summary>The maximum container nesting depth permitted.</summary>
        private int _maxDepth;

        /// <summary>Whether a line ends with a carriage return and a line feed rather than a line feed alone.</summary>
        private bool _crLf;

        /// <summary>Whether the document's root value has been written.</summary>
        private bool _rootWritten;

        /// <summary>The number of converter calls in progress through the writer.</summary>
        private int _converterCalls;

        /// <summary>
        /// Gets the number of frames currently on the stack.
        /// </summary>
        /// <value>The open container depth.</value>
        internal int Depth { get; private set; }

        /// <summary>
        /// Gets or sets the serializer write state attached for the duration of a serializer write.
        /// </summary>
        /// <value>The attached write state, or <see langword="null" />.</value>
        internal YamlWriteStack? WriteStack { get; set; }

        /// <summary>
        /// Gets the length of the line break.
        /// </summary>
        /// <value>One for a line feed, two for a carriage return and a line feed.</value>
        private int NewLineLength => _crLf ? 2 : 1;

        /// <summary>
        /// Takes the state cached for this thread, or creates one, and sets it up for a new writer.
        /// </summary>
        /// <param name="output">The buffer to which UTF-8 YAML is written.</param>
        /// <param name="indentSize">The number of spaces per level of block indentation.</param>
        /// <param name="maxDepth">The maximum container nesting depth.</param>
        /// <param name="newLine">The line-break sequence, <c>"\n"</c> or <c>"\r\n"</c>.</param>
        /// <returns>A state at the root of an empty document.</returns>
        internal static WriterState Rent(IBufferWriter<byte> output, int indentSize, int maxDepth, string newLine)
        {
            WriterState? state = s_threadCache;
            if (state is null)
                state = new WriterState();
            else
                s_threadCache = null;

            state._output = output;
            state._indentSize = indentSize;
            state._maxDepth = maxDepth;
            state._crLf = newLine.Length == 2;
            return state;
        }

        /// <summary>
        /// Records that a converter has begun writing through the writer.
        /// </summary>
        internal void EnterConverterCall() =>
            _converterCalls++;

        /// <summary>
        /// Records that a converter has finished writing through the writer, returning the state to the cache when the
        /// call was the serializer's at the root.
        /// </summary>
        /// <remarks>
        /// A call that throws never finishes, so a state whose write failed is never returned; one that a converter's
        /// own catch outlives stays counted and is not returned either.
        /// </remarks>
        internal void ExitConverterCall()
        {
            if (--_converterCalls == 0 && WriteStack is not null)
                Release();
        }

        /// <summary>
        /// Writes a mapping key. The next write supplies its value.
        /// </summary>
        /// <param name="name">The key text.</param>
        /// <exception cref="ArgumentException"><paramref name="name" /> contains an unpaired surrogate.</exception>
        /// <exception cref="InvalidOperationException">
        /// The current container is not a mapping, or a key is already pending.
        /// </exception>
        internal void WritePropertyName(string name)
        {
            ref Frame frame = ref RequireMappingForKey();
            frame.PendingKey = FormatScalar(name);
            frame.PendingKeyUtf8 = null;
        }

        /// <summary>
        /// Writes a mapping key formatted once.
        /// </summary>
        /// <param name="key">The encoded key.</param>
        /// <exception cref="InvalidOperationException">
        /// The current container is not a mapping, or a key is already pending.
        /// </exception>
        internal void WritePropertyName(YamlEncodedKey key)
        {
            ref Frame frame = ref RequireMappingForKey();
            frame.PendingKey = key.Scalar;
            frame.PendingKeyUtf8 = key.Utf8;
        }

        /// <summary>
        /// Writes a string scalar value, plain when that is safe and double-quoted otherwise.
        /// </summary>
        /// <param name="value">The string value.</param>
        /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        internal void WriteString(scoped ReadOnlySpan<char> value)
        {
            if (!TryClassify(value, out bool plain, out bool printableAscii))
                ThrowUnpairedSurrogate(value);

            if (!plain)
                EmitQuoted(value);
            else if (printableAscii)
                EmitAsciiScalar(value);
            else
                EmitScalar(value);
        }

        /// <summary>
        /// Writes an integer scalar value, its digits formatted straight into the line.
        /// </summary>
        /// <param name="value">The integer value.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        internal void WriteInteger(long value)
        {
            LinePrefix prefix = BeginScalar();
            Span<byte> span = _output.GetSpan(prefix.MaxLength + MaxInt64Length + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            _ = value.TryFormat(span[written..], out int digits, default, CultureInfo.InvariantCulture);
            written += digits;
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Writes a floating-point scalar value in YAML canonical form, formatted straight into the line.
        /// </summary>
        /// <param name="value">The floating-point value.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        internal void WriteDouble(double value)
        {
            LinePrefix prefix = BeginScalar();
            Span<byte> span = _output.GetSpan(prefix.MaxLength + MaxDoubleLength + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            written += FormatDouble(value, span[written..]);
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Emits an already-formatted scalar at the current value position, prefixing the mapping key or sequence dash.
        /// </summary>
        /// <param name="text">The scalar literal.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        internal void EmitScalar(scoped ReadOnlySpan<char> text)
        {
            LinePrefix prefix = BeginScalar();
            Span<byte> span = _output.GetSpan(prefix.MaxLength + Encoding.UTF8.GetMaxByteCount(text.Length) + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            written += Encoding.UTF8.GetBytes(text, span[written..]);
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Emits a scalar of printable ASCII characters at the current value position, prefixing the mapping key or
        /// sequence dash, as <see cref="EmitScalar(ReadOnlySpan{char})" /> emits it.
        /// </summary>
        /// <param name="text">The scalar literal, every character of which is in the range U+0020 to U+007E.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        /// <remarks>
        /// Each character of the text is one byte of UTF-8, so the text is narrowed into the line rather than encoded,
        /// through a span sized as it is for the encoding.
        /// </remarks>
        private void EmitAsciiScalar(scoped ReadOnlySpan<char> text)
        {
            LinePrefix prefix = BeginScalar();
            Span<byte> span = _output.GetSpan(prefix.MaxLength + Encoding.UTF8.GetMaxByteCount(text.Length) + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            _ = Ascii.FromUtf16(text, span[written..], out int length);
            written += length;
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Emits an already-formatted scalar, given as its UTF-8 bytes, at the current value position, prefixing the
        /// mapping key or sequence dash, as <see cref="EmitScalar(ReadOnlySpan{char})" /> emits the scalar's
        /// characters.
        /// </summary>
        /// <param name="utf8">The UTF-8 bytes of the scalar literal.</param>
        /// <param name="length">
        /// The literal's length in UTF-16 code units, from which the span is sized as it is for the literal's
        /// characters, so the destination is asked for the same span either way.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        internal void EmitScalar(scoped ReadOnlySpan<byte> utf8, int length)
        {
            LinePrefix prefix = BeginScalar();
            Span<byte> span = _output.GetSpan(prefix.MaxLength + Encoding.UTF8.GetMaxByteCount(length) + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            utf8.CopyTo(span[written..]);
            written += utf8.Length;
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Begins a block container as the current value, deferring its lead until the first entry.
        /// </summary>
        /// <param name="isMapping">Whether the container is a mapping.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, the current container is a mapping with no pending key, or the
        /// container would be nested deeper than the maximum depth.
        /// </exception>
        /// <exception cref="YamlSerializationException">
        /// The container would be nested deeper than the maximum depth while the writer is driven by the serializer.
        /// </exception>
        internal void OpenContainer(bool isMapping)
        {
            bool isRoot = false;
            bool leadDash = false;
            int leadIndent = 0;
            int entryIndent = 0;
            string? leadKey = null;
            byte[]? leadKeyUtf8 = null;
            if (Depth == 0)
            {
                if (_rootWritten)
                    throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterDocumentComplete);

                isRoot = true;
                _rootWritten = true;
            }
            else
            {
                if (Depth >= _maxDepth)
                {
                    // Under the serializer the limit is the serializer's own MaxDepth, which it reports as a binding
                    // failure carrying the path to the value; a writer used directly reports a usage error.
                    if (WriteStack is { } stack)
                    {
                        stack.SetFailure(string.Format(
                            CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlNestingTooDeep, _maxDepth));
                        stack.ThrowIfFailed();
                    }

                    throw new InvalidOperationException(string.Format(
                        CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, _maxDepth));
                }

                EnsureStarted(Depth - 1);
                ref Frame parent = ref _stack[Depth - 1];
                leadIndent = parent.EntryIndent;
                entryIndent = parent.EntryIndent + _indentSize;

                if (parent.IsMapping)
                {
                    leadKey = parent.PendingKey ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterValueWithoutKey);
                    leadKeyUtf8 = parent.PendingKeyUtf8;
                    parent.PendingKey = null;
                    parent.PendingKeyUtf8 = null;
                }
                else
                {
                    leadDash = true;
                }
            }

            if (Depth == _stack.Length)
                Array.Resize(ref _stack, _stack.Length * 2);

            // The frame is filled in place, field by field: copying a whole frame, which holds references, would go
            // through the runtime's bulk copy with write barriers.
            ref Frame child = ref _stack[Depth];
            child.IsMapping = isMapping;
            child.IsRoot = isRoot;
            child.Started = false;
            child.LeadDash = leadDash;
            child.LeadIndent = leadIndent;
            child.EntryIndent = entryIndent;
            child.LeadKey = leadKey;
            child.LeadKeyUtf8 = leadKeyUtf8;
            child.PendingKey = null;
            child.PendingKeyUtf8 = null;
            Depth++;
        }

        /// <summary>
        /// Closes the current container, emitting an inline empty form when no entries were written.
        /// </summary>
        /// <param name="isMapping">Whether the expected container is a mapping.</param>
        /// <exception cref="InvalidOperationException">
        /// There is no open container, the innermost open container is of the other kind, or a key is awaiting its
        /// value.
        /// </exception>
        internal void CloseContainer(bool isMapping)
        {
            if (Depth == 0)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterNoOpenContainer);

            ref Frame top = ref _stack[Depth - 1];
            if (top.IsMapping != isMapping)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterEndMismatch);

            if (top.PendingKey is not null)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNameWithoutValue);

            // The closed frame's key is cleared, so the stack keeps no reference to it.
            Depth--;
            string? leadKey = top.LeadKey;
            byte[]? leadKeyUtf8 = top.LeadKeyUtf8;
            top.LeadKey = null;
            top.LeadKeyUtf8 = null;
            if (top.Started)
                return;

            ReadOnlySpan<byte> empty = isMapping ? "{}"u8 : "[]"u8;
            LinePrefix prefix = top.IsRoot
                ? new LinePrefix(PrefixKind.Root, 0, null, null)
                : leadKey is not null
                    ? new LinePrefix(FitsImplicitKey(leadKey) ? PrefixKind.ImplicitKey : PrefixKind.ExplicitKey, top.LeadIndent, leadKey, leadKeyUtf8)
                    : new LinePrefix(PrefixKind.Entry, top.LeadIndent, null, null);

            Span<byte> span = _output.GetSpan(prefix.MaxLength + empty.Length + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            empty.CopyTo(span[written..]);
            written += empty.Length;
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Clears the state and keeps it for the next writer created on this thread, once the serializer's write that
        /// used it has ended.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The references to the destination, the write state and the frames' keys are cleared so the cached state
        /// keeps none of them alive. When the thread already keeps a state, as it does after a serializer call nested
        /// in another has returned its own, this one is left to the garbage collector.
        /// </para>
        /// <para>
        /// A frame holds a key only while its container is open: closing a container clears its lead key, and a
        /// container closes only when no key of its own is pending. A frame beyond the open containers was closed, or
        /// not used since the state was last cleared, so only the frames of the containers a recorded failure left open
        /// are cleared, and after a write that closed every container, none.
        /// </para>
        /// </remarks>
        private void Release()
        {
            Array.Clear(_stack, 0, Depth);
            Depth = 0;
            _rootWritten = false;
            _converterCalls = 0;
            _output = null!;
            WriteStack = null;
            s_threadCache ??= this;
        }

        /// <summary>
        /// Resolves the open mapping a key may be written to.
        /// </summary>
        /// <returns>A reference to the innermost open mapping's frame.</returns>
        /// <exception cref="InvalidOperationException">
        /// The current container is not a mapping, or a key is already pending.
        /// </exception>
        private ref Frame RequireMappingForKey()
        {
            if (Depth == 0 || !_stack[Depth - 1].IsMapping)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNameOutsideMapping);

            ref Frame frame = ref _stack[Depth - 1];
            if (frame.PendingKey is not null)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNamePending);

            return ref frame;
        }

        /// <summary>
        /// Validates that a scalar may be written at the current value position and takes what precedes it on its line:
        /// nothing at the root, the dash in a sequence, or the pending key in a mapping, whose container lead is
        /// emitted first when this is its first entry.
        /// </summary>
        /// <returns>The scalar's line prefix.</returns>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        private LinePrefix BeginScalar()
        {
            if (Depth == 0)
            {
                if (_rootWritten)
                    throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterDocumentComplete);

                _rootWritten = true;
                return new LinePrefix(PrefixKind.Root, 0, null, null);
            }

            ref Frame frame = ref _stack[Depth - 1];
            if (!frame.Started)
                EnsureStarted(Depth - 1);

            if (!frame.IsMapping)
                return new LinePrefix(PrefixKind.Entry, frame.EntryIndent, null, null);

            string key = frame.PendingKey ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterValueWithoutKey);
            byte[]? keyUtf8 = frame.PendingKeyUtf8;
            frame.PendingKey = null;
            frame.PendingKeyUtf8 = null;
            return new LinePrefix(FitsImplicitKey(key) ? PrefixKind.ImplicitKey : PrefixKind.ExplicitKey, frame.EntryIndent, key, keyUtf8);
        }

        /// <summary>
        /// Emits a string that must be double-quoted at the current value position, escaping it as it is encoded.
        /// </summary>
        /// <param name="value">The string value, which holds no unpaired surrogate.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        private void EmitQuoted(scoped ReadOnlySpan<char> value)
        {
            LinePrefix prefix = BeginScalar();

            // A character escapes to at most four bytes, and a surrogate pair encodes to four, so four bytes a character
            // bound the content; a long value is written a piece at a time, never splitting a surrogate pair.
            ReadOnlySpan<char> remaining = value;
            Span<byte> span = _output.GetSpan(prefix.MaxLength + 2 + (Math.Min(remaining.Length, QuotedChunkLength + 1) * 4) + NewLineLength);
            int written = prefix.WriteTo(span, _crLf);
            span[written++] = (byte)'"';
            while (remaining.Length > QuotedChunkLength)
            {
                int chunk = char.IsHighSurrogate(remaining[QuotedChunkLength - 1]) ? QuotedChunkLength + 1 : QuotedChunkLength;
                written += WriteQuotedContent(remaining[..chunk], span[written..]);
                _output.Advance(written);
                remaining = remaining[chunk..];
                span = _output.GetSpan((Math.Min(remaining.Length, QuotedChunkLength + 1) * 4) + 1 + NewLineLength);
                written = 0;
            }

            written += WriteQuotedContent(remaining, span[written..]);
            span[written++] = (byte)'"';
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Emits a container's deferred lead (<c>key:</c> or <c>-</c> on its own line) before its first entry.
        /// </summary>
        /// <param name="frameIndex">The stack index of the container.</param>
        private void EnsureStarted(int frameIndex)
        {
            ref Frame frame = ref _stack[frameIndex];
            if (frame.Started)
                return;

            frame.Started = true;
            if (frame.IsRoot)
                return;

            if (frame.LeadKey is not null)
                WriteLead(new LinePrefix(FitsImplicitKey(frame.LeadKey) ? PrefixKind.ImplicitKey : PrefixKind.ExplicitKey, frame.LeadIndent, frame.LeadKey, frame.LeadKeyUtf8));
            else if (frame.LeadDash)
                WriteLead(new LinePrefix(PrefixKind.Entry, frame.LeadIndent, null, null));
        }

        /// <summary>
        /// Writes a container's lead line: its key and value indicator, or its dash, with nothing after them.
        /// </summary>
        /// <param name="prefix">The lead's key or dash, as a scalar's line would begin.</param>
        private void WriteLead(in LinePrefix prefix)
        {
            Span<byte> span = _output.GetSpan(prefix.MaxLength + NewLineLength);
            int written = prefix.WriteLeadTo(span, _crLf);
            written += WriteNewLine(span[written..]);
            _output.Advance(written);
        }

        /// <summary>
        /// Writes the line break at the start of a span.
        /// </summary>
        /// <param name="destination">The span.</param>
        /// <returns>The number of bytes written.</returns>
        private int WriteNewLine(Span<byte> destination)
        {
            if (_crLf)
            {
                destination[1] = (byte)'\n';
                destination[0] = (byte)'\r';
                return 2;
            }

            destination[0] = (byte)'\n';
            return 1;
        }
    }
}
