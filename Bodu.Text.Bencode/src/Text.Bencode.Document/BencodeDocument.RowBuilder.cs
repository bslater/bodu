// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeDocument.RowBuilder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Bencode.Document;

public sealed partial class BencodeDocument
{
    /// <summary>
    /// Accumulates the rows of a document while it is parsed, in a buffer rented from the shared pool, so that the only
    /// row storage a parse allocates is the exact-length index the document keeps.
    /// </summary>
    /// <remarks>
    /// The builder is a mutable <see langword="struct" /> passed by reference through the recursive parse. The parse
    /// that creates it disposes it, whether or not the parse succeeds, which returns the rented buffer to the pool.
    /// </remarks>
    private struct RowBuilder
        : IDisposable
    {
        /// <summary>The number of rows a parse reserves before it has read anything.</summary>
        private const int InitialCapacity = 256;

        /// <summary>The rented buffer holding the rows appended so far.</summary>
        private Row[] _rows;

        /// <summary>The number of rows appended so far.</summary>
        private int _count;

        /// <summary>
        /// Initializes a new instance of the <see cref="RowBuilder" /> struct with a rented buffer.
        /// </summary>
        public RowBuilder()
        {
            _rows = ArrayPool<Row>.Shared.Rent(InitialCapacity);
            _count = 0;
        }

        /// <summary>
        /// Gets the number of rows appended so far, which is also the index the next appended row receives.
        /// </summary>
        /// <value>The row count.</value>
        public readonly int Count =>
            _count;

        /// <summary>
        /// Appends a row, growing the rented buffer when it is full.
        /// </summary>
        /// <param name="row">The row to append.</param>
        public void Add(in Row row)
        {
            if (_count == _rows.Length)
                Grow();

            _rows[_count++] = row;
        }

        /// <summary>
        /// Replaces a row appended earlier, used to complete a container's row once its children are known.
        /// </summary>
        /// <param name="index">The index of the row to replace.</param>
        /// <param name="row">The completed row.</param>
        public readonly void Set(int index, in Row row) =>
            _rows[index] = row;

        /// <summary>
        /// Copies the appended rows to a new array of exactly their length.
        /// </summary>
        /// <returns>The completed row index.</returns>
        public readonly Row[] ToArray() =>
            _rows.AsSpan(0, _count).ToArray();

        /// <summary>
        /// Returns the rented buffer to the pool.
        /// </summary>
        public void Dispose()
        {
            Row[] rows = _rows;
            _rows = [];
            _count = 0;
            if (rows.Length > 0)
                ArrayPool<Row>.Shared.Return(rows);
        }

        /// <summary>
        /// Moves the rows to a rented buffer twice the size and returns the outgrown one.
        /// </summary>
        private void Grow()
        {
            Row[] larger = ArrayPool<Row>.Shared.Rent(_rows.Length * 2);
            _rows.AsSpan(0, _count).CopyTo(larger);
            ArrayPool<Row>.Shared.Return(_rows);
            _rows = larger;
        }
    }
}
