// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// Holds the writer's state behind a single reference, so every by-value copy of the writer writes the same
    /// document: the destination and depth limit, and either the stack of open containers and the buffered value tree
    /// or, while the serializer or a <see cref="Nodes.TomlNode" /> writes the document, the document rendered so far.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A writer the serializer drives, or that a <see cref="Nodes.TomlNode" /> writes a whole document to, renders each
    /// value as it is written, into a pooled buffer, rather than buffering the document as a tree of nodes. TOML writes
    /// a table's <c>key = value</c> lines before its sub-tables, so a table opened under a key is written as a
    /// <c>[header]</c> section at once, and a line written to a table after one of its sections is held in a late
    /// buffer and inserted in front of the sections when the table closes. An array written under a key is an inline
    /// <c>key = [ … ]</c> line, or, when every element is a table, a run of <c>[[header]]</c> sections; what writes it
    /// declares the second case when it knows it, and otherwise the first element decides: a scalar or an array makes
    /// the array inline, and a table makes the writer buffer the rest of the array as nodes and render it when it
    /// closes, as the writer renders every document written through its public methods alone. Inline containers are
    /// written as they come. The rendered document reaches the destination when the root table closes, as the buffered
    /// one does, so a write that fails leaves the destination untouched.
    /// </para>
    /// <para>
    /// The serializer's writer, and that of <see cref="Nodes.TomlNode.ToUtf8Bytes()" />, takes its state from
    /// <see cref="Rent" /> and hands it back through <see cref="Return" /> when the write ends, so a write allocates no
    /// state once the thread has written a document; a writer constructed while another on the same thread holds the
    /// cached state gets a new one. <see cref="Return" /> clears the state, dropping every reference it holds to the
    /// destination and to the values written.
    /// </para>
    /// </remarks>
    private sealed partial class State
    {
        /// <summary>The number of keys at which a table's keys are also kept in a hashed set, for a constant-time duplicate check, as the buffered table does.</summary>
        private const int KeySetThreshold = 16;

        /// <summary>The state kept for reuse by the writers constructed on this thread, or <see langword="null" /> while a writer holds it or none has been returned.</summary>
        [ThreadStatic]
        private static State? s_cached;

        /// <summary>The stack of open containers of a buffered document, innermost last.</summary>
        private readonly List<Frame> _frames = [];

        /// <summary>The rendered document.</summary>
        private readonly TomlWriterBuffer _document = new();

        /// <summary>The late lines of the tables still open, each table's after those of the tables enclosing it.</summary>
        private readonly TomlWriterBuffer _late = new();

        /// <summary>The encoded keys of the open sections and member arrays, joined by dots: the header path of the innermost section.</summary>
        private readonly TomlWriterBuffer _segments = new();

        /// <summary>The open containers of a rendered document, innermost last, in the first <see cref="_depth" /> entries.</summary>
        private Level[] _levels = new Level[8];

        /// <summary>The key sets of the open tables that keep one, indexed by level; created by the first table that needs one at its level.</summary>
        private HashSet<string>?[] _keySets = new HashSet<string>?[8];

        /// <summary>The keys of the open tables of a rendered document, each table's after those of the tables enclosing it, in the first <see cref="_keysLength" /> entries.</summary>
        private string?[] _keys = new string?[16];

        /// <summary>The number of entries of <see cref="_keys" /> in use.</summary>
        private int _keysLength;

        /// <summary>The number of open containers of a rendered document.</summary>
        private int _depth;

        /// <summary>The key awaiting its value in the innermost open table of a rendered document when it was not taken from the table's keys, or <see langword="null" />.</summary>
        private string? _pendingKey;

        /// <summary>The index, in the innermost open table's keys, of the key awaiting its value when it was taken from them; otherwise -1.</summary>
        private int _pendingIndex = -1;

        /// <summary>Whether <see cref="_pendingKey" /> is a bare key, written as it is.</summary>
        private bool _pendingBare;

        /// <summary>The size of the last document rendered with this state, from which the next one sizes its buffer.</summary>
        private int _documentHint;

        /// <summary>The destination of the document, or <see langword="null" /> while the state is cached.</summary>
        private IBufferWriter<byte>? _output;

        /// <summary>
        /// Gets the destination buffer writer that receives the completed document: the caller's, or the intermediate
        /// buffer of a stream destination.
        /// </summary>
        /// <value>The destination.</value>
        internal IBufferWriter<byte> Output => _output!;

        /// <summary>
        /// Gets the maximum permitted container nesting depth.
        /// </summary>
        /// <value>The effective maximum depth, after clamping.</value>
        internal int MaxDepth { get; private set; }

        /// <summary>
        /// Gets the layout of the document, or <see langword="null" /> for the normalized one.
        /// </summary>
        /// <value>The layout, or <see langword="null" />.</value>
        internal TomlLayout? Layout { get; private set; }

        /// <summary>
        /// Gets the destination stream when the writer was constructed over one, with the rendered output awaiting a
        /// flush; otherwise <see langword="null" />.
        /// </summary>
        /// <value>The destination stream, or <see langword="null" />.</value>
        internal Stream? Stream { get; private set; }

        /// <summary>
        /// Gets the intermediate buffer that receives rendered bytes in stream mode until they are flushed; otherwise
        /// <see langword="null" />.
        /// </summary>
        /// <value>The intermediate buffer, or <see langword="null" />.</value>
        internal ArrayBufferWriter<byte>? StreamBuffer { get; private set; }

        /// <summary>
        /// Gets the stack of open containers of a buffered document, innermost last.
        /// </summary>
        /// <value>The open containers.</value>
        internal List<Frame> Frames => _frames;

        /// <summary>
        /// Gets or sets a value indicating whether the document is complete, which it is once its root table has
        /// closed.
        /// </summary>
        /// <value><see langword="true" /> once the document is complete.</value>
        internal bool IsComplete { get; set; }

        /// <summary>
        /// Gets or sets the number of bytes committed to the destination.
        /// </summary>
        /// <value>The committed byte count.</value>
        internal long Committed { get; set; }

        /// <summary>
        /// Gets or sets the number of rendered bytes buffered for a stream destination and not yet flushed.
        /// </summary>
        /// <value>The pending byte count.</value>
        internal long Pending { get; set; }

        /// <summary>
        /// Gets or sets the serializer write state attached to the writer, or <see langword="null" /> when the writer
        /// is used directly rather than by the serializer.
        /// </summary>
        /// <value>The attached write state, or <see langword="null" />.</value>
        internal TomlWriteStack? WriteStack { get; set; }

        /// <summary>
        /// Gets a value indicating whether the writer renders each value as it is written, which it does while the
        /// serializer or a <see cref="Nodes.TomlNode" /> writes the document, rather than buffering the document as a
        /// tree.
        /// </summary>
        /// <value><see langword="true" /> while the document is rendered as it is written.</value>
        internal bool Rendering { get; private set; }

        /// <summary>
        /// Gets the current container nesting depth - the number of open tables and arrays.
        /// </summary>
        /// <value>The number of containers currently open.</value>
        internal int Depth => Rendering ? _depth : _frames.Count;

        /// <summary>
        /// Takes a state for a writer being constructed, reusing the one a serializer write on this thread returned
        /// when no writer on this thread holds it.
        /// </summary>
        /// <param name="output">The destination buffer writer.</param>
        /// <param name="maxDepth">The effective maximum nesting depth.</param>
        /// <param name="layout">The layout of the document, or <see langword="null" /> for the normalized one.</param>
        /// <param name="stream">
        /// The destination stream, or <see langword="null" /> for a buffer-writer destination.
        /// </param>
        /// <param name="streamBuffer">
        /// The intermediate buffer of a stream destination, or <see langword="null" />.
        /// </param>
        /// <returns>An empty state for the writer.</returns>
        internal static State Rent(IBufferWriter<byte> output, int maxDepth, TomlLayout? layout, Stream? stream, ArrayBufferWriter<byte>? streamBuffer)
        {
            State? state = s_cached;
            if (state is null)
                state = new State();
            else
                s_cached = null;

            state._output = output;
            state.MaxDepth = maxDepth;
            state.Layout = layout;
            state.Stream = stream;
            state.StreamBuffer = streamBuffer;
            return state;
        }

        /// <summary>
        /// Hands back the state of a writer whose serializer write has ended, successfully or not, clearing it so the
        /// next writer constructed on this thread can reuse it.
        /// </summary>
        /// <param name="state">The state to return. The writer that held it must not be used again.</param>
        internal static void Return(State state)
        {
            state.Clear();
            s_cached = state;
        }

        /// <summary>
        /// Starts rendering the document as it is written, for a write by the serializer or by a
        /// <see cref="Nodes.TomlNode" />.
        /// </summary>
        /// <returns>
        /// <see langword="true" /> when this call started it; <see langword="false" /> when the writer already renders
        /// its document or has begun or completed one.
        /// </returns>
        /// <remarks>
        /// A writer that has already begun a document keeps buffering it, so rendering starts only on a writer with no
        /// open container and no completed document.
        /// </remarks>
        internal bool BeginRendering()
        {
            if (Rendering || _frames.Count > 0 || IsComplete || _pendingComments is not null)
                return false;

            Rendering = true;
            _document.Begin(_documentHint);
            return true;
        }

        /// <summary>
        /// Empties the state as <see cref="Utf8TomlWriter.Reset" /> does: open containers, the buffered or rendered
        /// document, the attached write state, unflushed stream output and the byte counts. A rendering writer buffers
        /// the documents it is given afterwards, as a writer constructed directly does.
        /// </summary>
        internal void Reset()
        {
            EndRendering();
            _frames.Clear();
            ClearNodeComments();
            IsComplete = false;
            WriteStack = null;
            StreamBuffer?.Clear();
            Committed = 0;
            Pending = 0;
        }

        /// <summary>
        /// Copies the rendered document to the destination once its root table has closed, and counts its bytes as
        /// committed, or as pending for a stream destination.
        /// </summary>
        internal void CommitDocument()
        {
            if (Layout is null)
                Commit(_document);
            else
                CommitLayout(Layout);
        }

        /// <summary>
        /// Copies a finished document to the destination, and counts its bytes as committed, or as pending for a stream
        /// destination.
        /// </summary>
        /// <param name="source">The buffer that holds the document.</param>
        private void Commit(TomlWriterBuffer source)
        {
            ReadOnlySpan<byte> document = source.WrittenSpan;
            int length = document.Length;
            IBufferWriter<byte> output = Output;
            while (!document.IsEmpty)
            {
                Span<byte> span = output.GetSpan(document.Length);

                // A destination that returns less than it was asked for takes the document a span at one time; one
                // that returns nothing fails the copy rather than being asked again forever.
                int count = Math.Min(span.Length, document.Length);
                if (count == 0)
                    count = document.Length;

                document[..count].CopyTo(span);
                output.Advance(count);
                document = document[count..];
            }

            if (Stream is null)
                Committed += length;
            else
                Pending += length;
        }

        /// <summary>
        /// Ends rendering: empties the open levels, the keys and the buffers, and releases the buffers' arrays. A
        /// document that was completed stays complete.
        /// </summary>
        internal void EndRendering()
        {
            if (!Rendering)
                return;

            // A document that completes has closed every level, which released its keys, so only a failed one leaves
            // levels and keys to clear.
            if (_depth > 0)
            {
                for (int i = 0; i < _depth; i++)
                {
                    if (_levels[i].HasKeySet)
                        _keySets[i]!.Clear();
                }

                Array.Clear(_levels, 0, _depth);
                _depth = 0;
            }

            if (_keysLength > 0)
            {
                Array.Clear(_keys, 0, _keysLength);
                _keysLength = 0;
            }

            _pendingKey = null;
            _pendingIndex = -1;
            _pendingBare = false;

            _documentHint = _document.Length;
            _document.Release();
            if (_late.IsStarted)
                _late.Release();

            if (_segments.IsStarted)
                _segments.Release();

            if (_comments.IsStarted)
                _comments.Release();

            _topLength = 0;
            _lineEnd = -1;
            ClearNodeComments();
            Rendering = false;
        }

        /// <summary>
        /// Empties the state for reuse by another writer, dropping every reference it holds.
        /// </summary>
        private void Clear()
        {
            Reset();
            _output = null;
            MaxDepth = 0;
            Layout = null;
            Stream = null;
            StreamBuffer = null;
        }
    }
}
