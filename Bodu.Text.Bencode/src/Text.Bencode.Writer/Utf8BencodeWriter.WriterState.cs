// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.WriterState.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using Bodu.Text.Bencode.Serialization;

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    /// <summary>
    /// Holds a writer's settings and every piece of its mutable state behind the single reference the writer carries,
    /// so by-value copies of the writer observe and advance the same document.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The bytes of every open dictionary accumulate in one buffer, the dictionary buffer: an array the state keeps
    /// between documents while they are small, and one rented from <see cref="ArrayPool{T}.Shared" /> while they are
    /// not. A nested dictionary's bytes follow the key that holds it, so when a dictionary's keys arrive in order its
    /// bytes are already final, and when they do not it is reordered in place on close. The outermost dictionary passes
    /// its bytes to the destination when it closes, so no byte of a dictionary reaches the destination before the
    /// dictionary is known to be canonical. Bytes outside every dictionary - root scalars and the lists that hold no
    /// dictionary around them - are written to the destination as they come.
    /// </para>
    /// <para>
    /// A state is taken from a per-thread cache when a writer is created, and the serializer's write state hands it
    /// back once the serializer's write has ended, when no copy of the writer can remain. A writer created directly
    /// keeps its state, which the garbage collector reclaims with it. Returning the state clears its references to the
    /// destination and the write state, and gives a rented dictionary buffer back to the pool; the state keeps the
    /// array it keeps between documents, as the pool keeps the arrays given back to it, without clearing it.
    /// </para>
    /// </remarks>
    internal sealed partial class WriterState
    {
        /// <summary>The number of frames a new state can hold before its frame array grows.</summary>
        private const int InitialFrameCapacity = 8;

        /// <summary>The number of entries a new state can record before its entry array grows.</summary>
        private const int InitialEntryCapacity = 16;

        /// <summary>The largest entry array a state keeps when it is returned to the cache; a larger one, grown by an unusually large dictionary, is dropped so the cache does not hold it.</summary>
        private const int MaxRetainedEntryCapacity = 1024;

        /// <summary>The smallest dictionary buffer a state rents.</summary>
        private const int MinimumBufferLength = 512;

        /// <summary>The length of the dictionary buffer a state keeps between documents, which holds the dictionaries of most documents of a few members without renting one.</summary>
        private const int RetainedBufferLength = 2048;

        /// <summary>The most bytes an integer token takes: <c>i</c>, a sign and twenty digits, and <c>e</c>.</summary>
        private const int MaxIntegerTokenLength = 23;

        /// <summary>The most bytes a length prefix takes: ten digits and the colon.</summary>
        private const int MaxLengthPrefixLength = 11;

        /// <summary>The state kept for the next writer created on this thread, or <see langword="null" /> when none is kept.</summary>
        [ThreadStatic]
        private static WriterState? s_threadCache;

        /// <summary>The frames of the open containers, innermost last; <see cref="Depth" /> of them are in use.</summary>
        private Frame[] _frames = new Frame[InitialFrameCapacity];

        /// <summary>The recorded entries of the open dictionaries that are sorted on close, each dictionary's entries following those of the dictionary that holds it.</summary>
        private Entry[] _entries = new Entry[InitialEntryCapacity];

        /// <summary>The dictionary buffer, or an empty array while there is none: <see cref="_retainedBuffer" />, or an array rented from the pool.</summary>
        private byte[] _buffer = [];

        /// <summary>The dictionary buffer the state keeps between documents, or <see langword="null" /> until a document first needs one no longer than <see cref="RetainedBufferLength" />.</summary>
        private byte[]? _retainedBuffer;

        /// <summary>The scratch buffer a dictionary sorted on close is copied into while its entries are reordered, or an empty array while none is rented.</summary>
        private byte[] _scratch = [];

        /// <summary>The length the next dictionary buffer is rented at: the most the previous one held, so a writer that writes documents of one size rents a buffer of that size at once.</summary>
        private int _bufferLengthHint = MinimumBufferLength;

        /// <summary>The comparison that orders recorded entries by their keys' bytes, created on the first sort and kept with the state.</summary>
        private Comparison<Entry>? _entryOrder;

        /// <summary>The destination the completed bytes are written to.</summary>
        private IBufferWriter<byte> _output = null!;

        /// <summary>The number of open dictionaries, whose bytes go to the dictionary buffer.</summary>
        private int _dictionaryDepth;

        /// <summary>The number of bytes in the dictionary buffer.</summary>
        private int _position;

        /// <summary>The number of recorded entries in use.</summary>
        private int _entryCount;

        /// <summary>The most bytes the dictionary buffer has held since it was rented.</summary>
        private int _highWater;

        /// <summary>
        /// Gets the maximum container nesting depth the writer enforces.
        /// </summary>
        /// <value>The effective maximum depth.</value>
        internal int MaxDepth { get; private set; }

        /// <summary>
        /// Gets a value indicating whether the writer accepts more than one value at the top level.
        /// </summary>
        /// <value><see langword="true" /> when multiple root values are permitted.</value>
        internal bool AllowMultipleRootValues { get; private set; }

        /// <summary>
        /// Gets the number of open containers.
        /// </summary>
        /// <value>The container depth, zero at the root.</value>
        internal int Depth { get; private set; }

        /// <summary>
        /// Gets or sets the serializer write state attached to the writer, or an unattached one when the writer is used
        /// directly.
        /// </summary>
        /// <value>The attached write state.</value>
        internal BencodeWriteStack WriteStack { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether a root value has been started or completed.
        /// </summary>
        /// <value><see langword="true" /> once the document's root value has begun.</value>
        private bool HasRootValue { get; set; }

        /// <summary>
        /// Gets the comparison that orders recorded entries by the bytes of their keys.
        /// </summary>
        /// <value>The comparison of two entries by their keys.</value>
        private Comparison<Entry> EntryOrder => _entryOrder ??= CompareEntries;

        /// <summary>
        /// Takes the state cached for this thread, or creates one, and sets it up for a new writer.
        /// </summary>
        /// <param name="output">The destination buffer writer.</param>
        /// <param name="maxDepth">The effective maximum container depth.</param>
        /// <param name="allowMultipleRootValues">Whether more than one root value is permitted.</param>
        /// <returns>A state at the root of an empty document.</returns>
        internal static WriterState Rent(IBufferWriter<byte> output, int maxDepth, bool allowMultipleRootValues)
        {
            WriterState? state = s_threadCache;
            if (state is null)
                state = new WriterState();
            else
                s_threadCache = null;

            state._output = output;
            state.MaxDepth = maxDepth;
            state.AllowMultipleRootValues = allowMultipleRootValues;
            return state;
        }

        /// <summary>
        /// Clears the state and keeps it for the next writer created on this thread, once the serializer's write that
        /// used it has ended.
        /// </summary>
        /// <remarks>
        /// The references to the destination and the write state are cleared so the cached state keeps neither alive,
        /// the dictionary and scratch buffers go back to the pool, and an entry array grown past
        /// <see cref="MaxRetainedEntryCapacity" /> is dropped. When the thread already keeps a state, as it does after
        /// a serializer call nested in another has returned its own, this one is left to the garbage collector.
        /// </remarks>
        internal void Release()
        {
            ReturnBuffers();
            _output = null!;
            WriteStack = default;
            HasRootValue = false;
            Depth = 0;
            _dictionaryDepth = 0;
            _position = 0;
            _entryCount = 0;
            if (_entries.Length > MaxRetainedEntryCapacity)
                _entries = new Entry[InitialEntryCapacity];

            s_threadCache ??= this;
        }

        /// <summary>
        /// Writes the length prefix of a byte string - the decimal length and a colon - to the start of a span.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxLengthPrefixLength" /> bytes long.</param>
        /// <param name="length">The byte string's length.</param>
        /// <returns>The number of bytes written.</returns>
        private static int WriteLengthPrefix(Span<byte> destination, int length)
        {
            // Most keys and strings are shorter than a hundred bytes; their one or two digits are written directly.
            if ((uint)length < 10)
            {
                destination[1] = (byte)':';
                destination[0] = (byte)('0' + length);
                return 2;
            }

            if ((uint)length < 100)
            {
                destination[2] = (byte)':';
                destination[1] = (byte)('0' + (length % 10));
                destination[0] = (byte)('0' + (length / 10));
                return 3;
            }

            _ = Utf8Formatter.TryFormat(length, destination, out int written);
            destination[written] = (byte)':';
            return written + 1;
        }

        /// <summary>
        /// Throws when opening another container would exceed the maximum depth.
        /// </summary>
        /// <exception cref="BencodeSerializationException">
        /// Thrown when <see cref="Depth" /> has reached <see cref="MaxDepth" />.
        /// </exception>
        private void ThrowIfMaxDepthReached()
        {
            if (Depth >= MaxDepth)
                throw new BencodeSerializationException(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterMaxDepthExceeded, MaxDepth));
        }

        /// <summary>
        /// Enforces that a value may begin at the current position, rejecting a value written directly inside a
        /// dictionary before its property name and a second root value when multiple roots are not permitted; a value
        /// beginning at the root marks the document's single root as written.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the currently open container is a dictionary with no property name awaiting a value, or when a
        /// complete root value has already been written and <see cref="BencodeWriterOptions.AllowMultipleRootValues" />
        /// is not set.
        /// </exception>
        private void EnsureValueAllowed()
        {
            if (Depth == 0)
            {
                if (HasRootValue && !AllowMultipleRootValues)
                    throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterMultipleRootValues);

                HasRootValue = true;
                return;
            }

            ref Frame top = ref _frames[Depth - 1];
            if (top.IsDictionary && !top.HasPendingKey)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterValueWithoutPropertyName);
        }

        /// <summary>
        /// Records the completion of a value: when the enclosing container is a dictionary, the pending key and the
        /// range the value occupies become a finished entry, and when the value is the root, the dictionary buffer goes
        /// back to the pool.
        /// </summary>
        private void CompleteValue()
        {
            if (Depth == 0)
            {
                ReturnBuffers();
                return;
            }

            ref Frame top = ref _frames[Depth - 1];
            if (!top.IsDictionary || !top.HasPendingKey)
                return;

            if (top.Kind == FrameKind.Dictionary)
                AppendEntry(new Entry(top.PendingKeyStart, top.PendingKeyContent, top.PendingKeyLength, _position));

            top.PendingKeyStart = -1;
        }

        /// <summary>
        /// Pushes the frame of a container being opened, growing the frame array when it is full.
        /// </summary>
        /// <param name="kind">The kind of the container.</param>
        /// <returns>A reference to the pushed frame, valid until the next frame is pushed.</returns>
        private ref Frame PushFrame(FrameKind kind)
        {
            if (Depth == _frames.Length)
                Array.Resize(ref _frames, _frames.Length * 2);

            ref Frame frame = ref _frames[Depth];
            frame = default;
            frame.Kind = kind;
            Depth++;
            return ref frame;
        }

        /// <summary>
        /// Gets a span at the end of the dictionary buffer with room for at least the requested number of bytes,
        /// renting or growing the buffer as needed.
        /// </summary>
        /// <param name="sizeHint">The number of bytes the caller writes.</param>
        /// <returns>The span after the buffer's last byte.</returns>
        /// <remarks>
        /// The span is valid until the buffer is next grown; the caller advances <see cref="_position" /> by the bytes
        /// it writes.
        /// </remarks>
        private Span<byte> GetBufferSpan(int sizeHint)
        {
            if (_buffer.Length - _position < sizeHint)
                GrowBuffer(sizeHint);

            return _buffer.AsSpan(_position);
        }

        /// <summary>
        /// Takes a dictionary buffer that holds the current bytes and the requested number more: the buffer the state
        /// keeps, for a document's first dictionary bytes when it is long enough, and otherwise one rented from the
        /// pool, returning a rented buffer it outgrows to the pool.
        /// </summary>
        /// <param name="sizeHint">The number of bytes about to be written.</param>
        private void GrowBuffer(int sizeHint)
        {
            int required = checked(_position + sizeHint);
            int length = Math.Max(required, Math.Max(_buffer.Length * 2, _bufferLengthHint));
            byte[] larger = _buffer.Length == 0 && length <= RetainedBufferLength
                ? _retainedBuffer ??= new byte[RetainedBufferLength]
                : ArrayPool<byte>.Shared.Rent(length);

            if (_buffer.Length != 0)
            {
                _buffer.AsSpan(0, _position).CopyTo(larger);
                if (!ReferenceEquals(_buffer, _retainedBuffer))
                    ArrayPool<byte>.Shared.Return(_buffer);
            }

            _buffer = larger;
        }

        /// <summary>
        /// Gives the dictionary and scratch buffers back once no dictionary is open, a rented one to the pool and the
        /// one the state keeps to the state, remembering the most the dictionary buffer held as the length the next one
        /// is taken at.
        /// </summary>
        private void ReturnBuffers()
        {
            if (_buffer.Length != 0)
            {
                _bufferLengthHint = Math.Max(MinimumBufferLength, _highWater);
                _highWater = 0;
                if (!ReferenceEquals(_buffer, _retainedBuffer))
                    ArrayPool<byte>.Shared.Return(_buffer);

                _buffer = [];
            }

            if (_scratch.Length != 0)
            {
                ArrayPool<byte>.Shared.Return(_scratch);
                _scratch = [];
            }
        }

        /// <summary>
        /// Records a completed entry of a dictionary sorted on close, growing the entry array when it is full.
        /// </summary>
        /// <param name="entry">The entry.</param>
        private void AppendEntry(Entry entry)
        {
            if (_entryCount == _entries.Length)
                Array.Resize(ref _entries, _entries.Length * 2);

            _entries[_entryCount++] = entry;
        }

        /// <summary>
        /// Compares two recorded entries by the bytes of their keys in the dictionary buffer.
        /// </summary>
        /// <param name="left">The first entry.</param>
        /// <param name="right">The second entry.</param>
        /// <returns>
        /// A negative number when the first key sorts before the second, zero when they are equal, and a positive
        /// number when it sorts after.
        /// </returns>
        private int CompareEntries(Entry left, Entry right) =>
            _buffer.AsSpan(left.KeyContent, left.KeyLength).SequenceCompareTo(_buffer.AsSpan(right.KeyContent, right.KeyLength));
    }
}
