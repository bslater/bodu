// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.WriterState.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    /// key and every value are encoded straight into the span, a value that needs quoting escaped as it is encoded. A
    /// plain word given as UTF-8, as a parsed document gives its keys and values, is copied as it is.
    /// </para>
    /// <para>
    /// A destination that breaks the <see cref="IBufferWriter{T}" /> contract by returning a span shorter than it was
    /// asked for has the line written aside, on the stack or in an array from the shared pool that is cleared before it
    /// is returned, and committed a span at a time; one that returns an empty span fails the copy with an
    /// <see cref="ArgumentException" />.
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

        /// <summary>The longest line written aside on the stack for a destination whose span is too short for it; a longer one is written aside in an array from the shared pool.</summary>
        private const int StackLineLength = 256;

        /// <summary>The most UTF-8 bytes of a string value decoded on the stack; a longer one is decoded into an array from the shared pool.</summary>
        private const int StackValueLength = 128;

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

        /// <summary>The key awaiting its value in the innermost container, a mapping: its formatted scalar, or the <see cref="YamlEncodedKey" /> it was formatted once as; <see langword="null" /> when no key is pending.</summary>
        /// <remarks>
        /// Only the innermost container can have a pending key: a key is written only to it, the container opened as a
        /// key's value takes the key, and a container closes only when no key of its own is pending. So the key is held
        /// here, in one field, rather than in the innermost container's frame.
        /// </remarks>
        private object? _pendingKey;

        /// <summary>The key that holds a plain key given as UTF-8 until it is written, or <see langword="null" /> until the writer is given one.</summary>
        private YamlEncodedKey? _utf8Key;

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
            RequireMappingForKey();
            _pendingKey = FormatKey(name);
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
            RequireMappingForKey();
            _pendingKey = key;
        }

        /// <summary>
        /// Writes a mapping key given as its UTF-8 bytes, as <see cref="WritePropertyName(string)" /> writes the text
        /// they decode to. The next write supplies its value.
        /// </summary>
        /// <param name="utf8Name">The UTF-8 bytes of the key text, which are not kept.</param>
        /// <exception cref="InvalidOperationException">
        /// The current container is not a mapping, or a key is already pending.
        /// </exception>
        /// <remarks>
        /// A key that is plainly a word is held in the one <see cref="YamlEncodedKey" /> the writer keeps for such keys
        /// until it is written. The key of the mapping being written to may still be held there, as the key of a
        /// container is written only with its first entry, so the mapping's lead is written before the key is replaced;
        /// the containers around it wrote theirs when it was opened. Any other key is decoded and formatted.
        /// </remarks>
        internal void WritePropertyName(scoped ReadOnlySpan<byte> utf8Name)
        {
            if (utf8Name.Length > YamlLimits.MaxImplicitKeyLength || !IsPlainWord(utf8Name))
            {
                WritePropertyName(Encoding.UTF8.GetString(utf8Name));
                return;
            }

            RequireMappingForKey();
            EnsureStarted(Depth - 1);
            YamlEncodedKey key = _utf8Key ??= new YamlEncodedKey();
            key.Set(utf8Name);
            _pendingKey = key;
        }

        /// <summary>
        /// Writes a string scalar value given as its UTF-8 bytes, as <see cref="WriteString(ReadOnlySpan{char})" />
        /// writes the characters they decode to.
        /// </summary>
        /// <param name="utf8Value">The UTF-8 bytes of the string value.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        /// <remarks>
        /// A value that is plainly a word is copied into its line; any other is decoded on the stack, or into an array
        /// from the shared pool, for its characters to decide how it is written.
        /// </remarks>
        internal void WriteString(scoped ReadOnlySpan<byte> utf8Value)
        {
            if (IsPlainWord(utf8Value))
                EmitScalar(utf8Value, utf8Value.Length);
            else
                WriteDecodedString(utf8Value);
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
            // Most strings are printable ASCII without a colon or a number sign, which one search establishes, and are
            // written here; any other string is classified and dispatched where the rarer forms are written, so that
            // this method stays small enough for its line to be written inline.
            int stop = value.IndexOfAnyExcept(s_plainAscii);
            if (stop < 0)
            {
                if (IsPlainSafePrintableAscii(value, hasColonOrNumberSign: false))
                    EmitAsciiScalar(value);
                else
                    EmitQuoted(value);

                return;
            }

            WriteClassifiedString(value, stop);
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
            int size = prefix.MaxLength + MaxInt64Length + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                WriteIntegerInPieces(prefix, span, size, value);
                return;
            }

            // The span holds the longest line the value can take, so nothing below can run out of room.
            int written = prefix.WriteToUnchecked(span, _crLf);
            _ = value.TryFormat(span[written..], out int digits, default, CultureInfo.InvariantCulture);
            written += digits;
            written += WriteLineBreak(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), written), _crLf);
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
            int size = prefix.MaxLength + MaxDoubleLength + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                WriteDoubleInPieces(prefix, span, size, value);
                return;
            }

            int written = prefix.WriteToUnchecked(span, _crLf);
            written += FormatDouble(value, span[written..]);
            written += WriteLineBreak(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), written), _crLf);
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
            int size = prefix.MaxLength + MaxUtf8ByteCount(text.Length) + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                EmitScalarInPieces(prefix, span, size, text);
                return;
            }

            int written = prefix.WriteToUnchecked(span, _crLf);
            written += Encoding.UTF8.GetBytes(text, span[written..]);
            written += WriteLineBreak(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), written), _crLf);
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
        /// <remarks>
        /// Bytes longer than the encoding of <paramref name="length" /> characters can be, which no caller passes, are
        /// written as a line too long for the span is.
        /// </remarks>
        internal void EmitScalar(scoped ReadOnlySpan<byte> utf8, int length)
        {
            LinePrefix prefix = BeginScalar();
            int maxScalarLength = MaxUtf8ByteCount(length);
            int size = prefix.MaxLength + maxScalarLength + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size || utf8.Length > maxScalarLength)
            {
                EmitScalarInPieces(prefix, span, size, utf8);
                return;
            }

            // The literal's bytes number at most three for each of its code units, which the span holds.
            int written = prefix.WriteToUnchecked(span, _crLf);
            ref byte line = ref MemoryMarshal.GetReference(span);
            utf8.CopyTo(MemoryMarshal.CreateSpan(ref Unsafe.Add(ref line, written), utf8.Length));
            written += utf8.Length;
            written += WriteLineBreak(ref Unsafe.Add(ref line, written), _crLf);
            _output.Advance(written);
        }

        /// <summary>
        /// Writes a string scalar value given as its UTF-8 bytes, decoding them to its characters.
        /// </summary>
        /// <param name="utf8Value">The UTF-8 bytes of the string value.</param>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        /// <remarks>
        /// UTF-8 decodes to at most one UTF-16 code unit a byte. The array a longer value is decoded into is cleared
        /// before it is returned, as the one a line is written aside in is.
        /// </remarks>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WriteDecodedString(scoped ReadOnlySpan<byte> utf8Value)
        {
            char[]? rented = utf8Value.Length <= StackValueLength ? null : ArrayPool<char>.Shared.Rent(utf8Value.Length);
            Span<char> value = rented is null ? stackalloc char[StackValueLength] : rented;
            int length = 0;
            try
            {
                length = Encoding.UTF8.GetChars(utf8Value, value);
                WriteString(value[..length]);
            }
            finally
            {
                if (rented is not null)
                {
                    rented.AsSpan(0, length).Clear();
                    ArrayPool<char>.Shared.Return(rented);
                }
            }
        }

        /// <summary>
        /// Writes a string that is not printable ASCII free of colons and number signs, classifying it as
        /// <see cref="TryClassify(ReadOnlySpan{char}, out bool, out bool)" /> does: plain or double-quoted, and whether
        /// its characters are one byte each.
        /// </summary>
        /// <param name="value">The string value.</param>
        /// <param name="stop">
        /// The index of the first character that is not printable ASCII, or is a colon or a number sign.
        /// </param>
        /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WriteClassifiedString(scoped ReadOnlySpan<char> value, int stop)
        {
            if (!TryClassify(value, stop, out bool plain, out bool printableAscii))
                ThrowUnpairedSurrogate(nameof(value));

            if (!plain)
                EmitQuoted(value);
            else if (printableAscii)
                EmitAsciiScalar(value);
            else
                EmitScalar(value);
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
            int size = prefix.MaxLength + MaxUtf8ByteCount(text.Length) + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                EmitAsciiScalarInPieces(prefix, span, size, text);
                return;
            }

            // The span holds a byte for every character, so the narrowing writes them all.
            int written = prefix.WriteToUnchecked(span, _crLf);
            _ = Ascii.FromUtf16(text, span[written..], out int length);
            written += length;
            written += WriteLineBreak(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), written), _crLf);
            _output.Advance(written);
        }

        /// <summary>
        /// Writes an integer scalar's line aside and commits it a span at a time, for a destination that returned a
        /// span shorter than the line's longest form.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <param name="value">The integer value.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WriteIntegerInPieces(in LinePrefix prefix, Span<byte> span, int size, long value)
        {
            byte[]? rented = RentLine(size);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..size];
            try
            {
                int written = prefix.WriteTo(line, _crLf);
                _ = value.TryFormat(line[written..], out int digits, default, CultureInfo.InvariantCulture);
                written += digits;
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Writes a floating-point scalar's line aside and commits it a span at a time, for a destination that returned
        /// a span shorter than the line's longest form.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <param name="value">The floating-point value.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WriteDoubleInPieces(in LinePrefix prefix, Span<byte> span, int size, double value)
        {
            byte[]? rented = RentLine(size);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..size];
            try
            {
                int written = prefix.WriteTo(line, _crLf);
                written += FormatDouble(value, line[written..]);
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Writes a formatted scalar's line, given as its characters, aside and commits it a span at a time, for a
        /// destination that returned a span shorter than the line's longest form.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <param name="text">The scalar literal.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void EmitScalarInPieces(in LinePrefix prefix, Span<byte> span, int size, scoped ReadOnlySpan<char> text)
        {
            byte[]? rented = RentLine(size);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..size];
            try
            {
                int written = prefix.WriteTo(line, _crLf);
                written += Encoding.UTF8.GetBytes(text, line[written..]);
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Writes a formatted scalar's line, given as its UTF-8 bytes, aside and commits it a span at a time, for a
        /// destination that returned a span shorter than the line's longest form, or for bytes longer than the encoding
        /// of the characters the span was sized for.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <param name="utf8">The UTF-8 bytes of the scalar literal.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void EmitScalarInPieces(in LinePrefix prefix, Span<byte> span, int size, scoped ReadOnlySpan<byte> utf8)
        {
            int length = Math.Max(size, prefix.MaxLength + utf8.Length + NewLineLength);
            byte[]? rented = RentLine(length);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..length];
            try
            {
                int written = prefix.WriteTo(line, _crLf);
                utf8.CopyTo(line[written..]);
                written += utf8.Length;
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, length);
            }
        }

        /// <summary>
        /// Writes a printable ASCII scalar's line aside and commits it a span at a time, for a destination that
        /// returned a span shorter than the line's longest form.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <param name="text">The scalar literal, every character of which is in the range U+0020 to U+007E.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void EmitAsciiScalarInPieces(in LinePrefix prefix, Span<byte> span, int size, scoped ReadOnlySpan<char> text)
        {
            byte[]? rented = RentLine(size);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..size];
            try
            {
                int written = prefix.WriteTo(line, _crLf);
                _ = Ascii.FromUtf16(text, line[written..], out int length);
                written += length;
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Writes an empty container's line aside and commits it a span at a time, for a destination that returned a
        /// span shorter than the line's longest form.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <param name="empty">The container's empty form, <c>{}</c> or <c>[]</c>.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WriteEmptyInPieces(in LinePrefix prefix, Span<byte> span, int size, scoped ReadOnlySpan<byte> empty)
        {
            byte[]? rented = RentLine(size);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..size];
            try
            {
                int written = prefix.WriteTo(line, _crLf);
                empty.CopyTo(line[written..]);
                written += empty.Length;
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Writes a container's lead line aside and commits it a span at a time, for a destination that returned a span
        /// shorter than the line's longest form.
        /// </summary>
        /// <param name="prefix">The lead's key or dash, as a scalar's line would begin.</param>
        /// <param name="span">The span the destination returned.</param>
        /// <param name="size">The length of the line's longest form, which the destination was asked for.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WriteLeadInPieces(in LinePrefix prefix, Span<byte> span, int size)
        {
            byte[]? rented = RentLine(size);
            Span<byte> line = rented is null ? stackalloc byte[StackLineLength] : rented;
            line = line[..size];
            try
            {
                int written = prefix.WriteLeadTo(line, _crLf);
                written += WriteNewLine(line[written..]);
                CommitInPieces(span, line[..written]);
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Writes the pieces of a double-quoted string, from the one whose span was too short onward, each aside and
        /// then a span at a time, for a destination that returned a span shorter than a piece's longest form.
        /// </summary>
        /// <param name="prefix">The line's prefix.</param>
        /// <param name="opening">
        /// Whether the piece is the line's first, which begins with the prefix and the opening quote.
        /// </param>
        /// <param name="span">The span the destination returned for the piece.</param>
        /// <param name="size">
        /// The length of the piece's longest form, which the destination was asked for, and which no later piece's
        /// exceeds.
        /// </param>
        /// <param name="remaining">The characters not yet written.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        /// <remarks>
        /// Each later piece is asked for as <see cref="EmitQuoted" /> asks for it, written aside, and committed whole
        /// to a span that holds it, or a span at a time to spans that do not.
        /// </remarks>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void EmitQuotedInPieces(in LinePrefix prefix, bool opening, Span<byte> span, int size, scoped ReadOnlySpan<char> remaining)
        {
            byte[]? rented = RentLine(size);
            Span<byte> piece = rented is null ? stackalloc byte[StackLineLength] : rented;
            piece = piece[..size];
            try
            {
                while (true)
                {
                    int written = 0;
                    if (opening)
                    {
                        written = prefix.WriteTo(piece, _crLf);
                        piece[written++] = (byte)'"';
                        opening = false;
                    }

                    if (remaining.Length <= QuotedChunkLength)
                    {
                        written += WriteQuotedContent(remaining, piece[written..]);
                        piece[written++] = (byte)'"';
                        written += WriteNewLine(piece[written..]);
                        CommitInPieces(span, piece[..written]);
                        return;
                    }

                    int chunk = char.IsHighSurrogate(remaining[QuotedChunkLength - 1]) ? QuotedChunkLength + 1 : QuotedChunkLength;
                    written += WriteQuotedContent(remaining[..chunk], piece[written..]);
                    CommitInPieces(span, piece[..written]);
                    remaining = remaining[chunk..];
                    span = _output.GetSpan((Math.Min(remaining.Length, QuotedChunkLength + 1) * 4) + 1 + NewLineLength);
                }
            }
            finally
            {
                ReturnLine(rented, size);
            }
        }

        /// <summary>
        /// Commits a line written aside to the destination a span at a time, beginning with the span the destination
        /// returned for it.
        /// </summary>
        /// <param name="span">The span the destination returned for the line.</param>
        /// <param name="line">The line's bytes.</param>
        /// <exception cref="ArgumentException">The destination returned an empty span.</exception>
        /// <remarks>
        /// Each span takes as much of the line as it holds, and the destination is asked for a span of the rest. An
        /// empty span fails the copy, as the TOML writer's commit does, rather than being asked for again without end.
        /// </remarks>
        private void CommitInPieces(Span<byte> span, scoped ReadOnlySpan<byte> line)
        {
            while (true)
            {
                int count = Math.Min(span.Length, line.Length);
                if (count == 0)
                    count = line.Length;

                line[..count].CopyTo(span);
                _output.Advance(count);
                line = line[count..];
                if (line.IsEmpty)
                    return;

                span = _output.GetSpan(line.Length);
            }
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
            object? leadKey = null;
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
                    leadKey = _pendingKey ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterValueWithoutKey);
                    _pendingKey = null;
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

            if (_pendingKey is not null)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNameWithoutValue);

            // The closed frame's key is cleared, so the stack keeps no reference to it.
            Depth--;
            object? leadKey = top.LeadKey;
            top.LeadKey = null;
            if (top.Started)
                return;

            ReadOnlySpan<byte> empty = isMapping ? "{}"u8 : "[]"u8;
            LinePrefix prefix = top.IsRoot
                ? new LinePrefix(PrefixKind.Root, 0, null, null, 0)
                : leadKey is not null
                    ? KeyPrefix(leadKey, top.LeadIndent)
                    : new LinePrefix(PrefixKind.Entry, top.LeadIndent, null, null, 0);

            int size = prefix.MaxLength + empty.Length + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                WriteEmptyInPieces(prefix, span, size, empty);
                return;
            }

            int written = prefix.WriteToUnchecked(span, _crLf);
            ref byte line = ref MemoryMarshal.GetReference(span);
            Unsafe.Add(ref line, written) = empty[0];
            Unsafe.Add(ref line, written + 1) = empty[1];
            written += 2;
            written += WriteLineBreak(ref Unsafe.Add(ref line, written), _crLf);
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
        /// A frame holds a key only while its container is open, since closing a container clears its lead key. A frame
        /// beyond the open containers was closed, or not used since the state was last cleared, so only the frames of
        /// the containers a recorded failure left open are cleared, and after a write that closed every container,
        /// none.
        /// </para>
        /// </remarks>
        private void Release()
        {
            Array.Clear(_stack, 0, Depth);
            _pendingKey = null;
            Depth = 0;
            _rootWritten = false;
            _converterCalls = 0;
            _output = null!;
            WriteStack = null;
            s_threadCache ??= this;
        }

        /// <summary>
        /// Validates that a key may be written: the innermost open container is a mapping with no key pending.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The current container is not a mapping, or a key is already pending.
        /// </exception>
        private void RequireMappingForKey()
        {
            if (Depth == 0 || !_stack[Depth - 1].IsMapping)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNameOutsideMapping);

            if (_pendingKey is not null)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNamePending);
        }

        /// <summary>
        /// Builds the prefix of a line that begins with a key: an implicit key when its written form fits one, an
        /// explicit key otherwise.
        /// </summary>
        /// <param name="key">
        /// The key: its formatted scalar, or the <see cref="YamlEncodedKey" /> it was formatted once as.
        /// </param>
        /// <param name="indent">The number of indentation spaces.</param>
        /// <returns>The line prefix.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static LinePrefix KeyPrefix(object key, int indent)
        {
            // A key is held only as a formatted scalar or as the encoded key it was formatted once as, so anything that
            // is not the latter is the former.
            string scalar;
            byte[]? utf8;
            int utf8Length;
            if (key is YamlEncodedKey encoded)
            {
                scalar = encoded.Scalar;
                utf8 = encoded.Utf8;
                utf8Length = encoded.Utf8Length;
            }
            else
            {
                scalar = Unsafe.As<string>(key);
                utf8 = null;
                utf8Length = 0;
            }

            return new LinePrefix(FitsImplicitKey(scalar) ? PrefixKind.ImplicitKey : PrefixKind.ExplicitKey, indent, scalar, utf8, utf8Length);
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
        /// <remarks>
        /// Most scalars are an entry of a container whose lead is already written: an element of a sequence, or the
        /// value of a mapping's pending key. Those take their prefix here, where the method is compiled into its
        /// caller; every other scalar takes it through <see cref="BeginScalarSlow" />, which validates and decides it
        /// as this method always has.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private LinePrefix BeginScalar()
        {
            int depth = Depth;
            if (depth != 0)
            {
                ref Frame frame = ref _stack[depth - 1];
                if (frame.Started)
                {
                    if (!frame.IsMapping)
                        return new LinePrefix(PrefixKind.Entry, frame.EntryIndent, null, null, 0);

                    if (_pendingKey is { } key)
                    {
                        _pendingKey = null;
                        return KeyPrefix(key, frame.EntryIndent);
                    }
                }
            }

            return BeginScalarSlow();
        }

        /// <summary>
        /// Validates that a scalar may be written at the current value position and takes what precedes it on its line,
        /// for a scalar at the root, the first entry of a container, or a value with no pending key.
        /// </summary>
        /// <returns>The scalar's line prefix.</returns>
        /// <exception cref="InvalidOperationException">
        /// The document root has already been written, or the current container is a mapping with no pending key.
        /// </exception>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private LinePrefix BeginScalarSlow()
        {
            if (Depth == 0)
            {
                if (_rootWritten)
                    throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterDocumentComplete);

                _rootWritten = true;
                return new LinePrefix(PrefixKind.Root, 0, null, null, 0);
            }

            ref Frame frame = ref _stack[Depth - 1];
            if (!frame.Started)
                EnsureStarted(Depth - 1);

            if (!frame.IsMapping)
                return new LinePrefix(PrefixKind.Entry, frame.EntryIndent, null, null, 0);

            object key = _pendingKey ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterValueWithoutKey);
            _pendingKey = null;
            return KeyPrefix(key, frame.EntryIndent);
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
            int size = prefix.MaxLength + 2 + (Math.Min(remaining.Length, QuotedChunkLength + 1) * 4) + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                EmitQuotedInPieces(prefix, true, span, size, remaining);
                return;
            }

            int written = prefix.WriteTo(span, _crLf);
            span[written++] = (byte)'"';
            while (remaining.Length > QuotedChunkLength)
            {
                int chunk = char.IsHighSurrogate(remaining[QuotedChunkLength - 1]) ? QuotedChunkLength + 1 : QuotedChunkLength;
                written += WriteQuotedContent(remaining[..chunk], span[written..]);
                _output.Advance(written);
                remaining = remaining[chunk..];
                size = (Math.Min(remaining.Length, QuotedChunkLength + 1) * 4) + 1 + NewLineLength;
                span = _output.GetSpan(size);
                if (span.Length < size)
                {
                    EmitQuotedInPieces(prefix, false, span, size, remaining);
                    return;
                }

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

            if (frame.LeadKey is { } leadKey)
                WriteLead(KeyPrefix(leadKey, frame.LeadIndent));
            else if (frame.LeadDash)
                WriteLead(new LinePrefix(PrefixKind.Entry, frame.LeadIndent, null, null, 0));
        }

        /// <summary>
        /// Writes a container's lead line: its key and value indicator, or its dash, with nothing after them.
        /// </summary>
        /// <param name="prefix">The lead's key or dash, as a scalar's line would begin.</param>
        private void WriteLead(in LinePrefix prefix)
        {
            int size = prefix.MaxLength + NewLineLength;
            Span<byte> span = _output.GetSpan(size);
            if (span.Length < size)
            {
                WriteLeadInPieces(prefix, span, size);
                return;
            }

            int written = prefix.WriteLeadToUnchecked(span, _crLf);
            written += WriteLineBreak(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), written), _crLf);
            _output.Advance(written);
        }

        /// <summary>
        /// Rents an array from the shared pool for a line too long to be written aside on the stack.
        /// </summary>
        /// <param name="size">The length of the line's longest form.</param>
        /// <returns>
        /// An array of at least <paramref name="size" /> bytes, or <see langword="null" /> when the line is written
        /// aside on the stack.
        /// </returns>
        private static byte[]? RentLine(int size) =>
            size <= StackLineLength ? null : ArrayPool<byte>.Shared.Rent(size);

        /// <summary>
        /// Clears the part of an array a line was written aside in and returns the array to the shared pool.
        /// </summary>
        /// <param name="rented">
        /// The array <see cref="RentLine" /> rented, or <see langword="null" /> when it rented none.
        /// </param>
        /// <param name="size">The length of the line's longest form, the part of the array written to.</param>
        private static void ReturnLine(byte[]? rented, int size)
        {
            if (rented is null)
                return;

            rented.AsSpan(0, size).Clear();
            ArrayPool<byte>.Shared.Return(rented);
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
