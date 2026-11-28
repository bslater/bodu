// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.RowStore.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// Throws the exception a list's indexer throws for an index outside the list, which is what an access outside a
    /// document's row store threw while the rows were held in a list.
    /// </summary>
    /// <param name="index">The index outside the store.</param>
    /// <exception cref="ArgumentOutOfRangeException">Always.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowRowIndexOutOfRange(int index) =>
        _ = new List<YamlReaderRow>(0)[index];

    /// <summary>
    /// Holds the rows of the document being parsed in a buffer rented from the shared pool, so that a parse allocates
    /// no row storage beyond the exact-length array each document keeps.
    /// </summary>
    /// <remarks>
    /// The indexer returns a reference into the buffer, so the parser reads and updates a row's fields in place rather
    /// than copying the row out and back. Indices are the parser's own, always below <see cref="Count" />.
    /// </remarks>
    private sealed class RowStore
    {
        /// <summary>The smallest buffer the store rents.</summary>
        private const int MinimumCapacity = 16;

        /// <summary>The rented buffer, of which the first <see cref="_count" /> rows are in use.</summary>
        private YamlReaderRow[] _rows = [];

        /// <summary>The number of rows in use.</summary>
        private int _count;

        /// <summary>
        /// Gets the number of rows in the store, which is also the index the next appended row receives.
        /// </summary>
        /// <value>The row count.</value>
        public int Count =>
            _count;

        /// <summary>
        /// Gets a reference to the row at the supplied index.
        /// </summary>
        /// <param name="index">The row index, below <see cref="Count" />.</param>
        /// <value>A reference to the row in the buffer.</value>
        public ref YamlReaderRow this[int index] =>
            ref _rows[index];

        /// <summary>
        /// Appends a row, growing the rented buffer when it is full.
        /// </summary>
        /// <param name="row">The row to append.</param>
        public void Add(YamlReaderRow row)
        {
            if (_count == _rows.Length)
                Grow();

            _rows[_count++] = row;
        }

        /// <summary>
        /// Copies the rows in use to a new array of exactly their number.
        /// </summary>
        /// <returns>The document's row store.</returns>
        public YamlReaderRow[] ToArray() =>
            _rows.AsSpan(0, _count).ToArray();

        /// <summary>
        /// Empties the store for the next document of a stream, keeping its rented buffer.
        /// </summary>
        public void Clear()
        {
            _rows.AsSpan(0, _count).Clear();
            _count = 0;
        }

        /// <summary>
        /// Empties the store and returns its buffer to the pool, cleared so that the pool holds no reference to a row's
        /// strings.
        /// </summary>
        public void Release()
        {
            YamlReaderRow[] rows = _rows;
            Clear();
            _rows = [];
            if (rows.Length > 0)
                ArrayPool<YamlReaderRow>.Shared.Return(rows);
        }

        /// <summary>
        /// Moves the rows to a rented buffer twice the size and returns the outgrown one, cleared, to the pool.
        /// </summary>
        private void Grow()
        {
            YamlReaderRow[] previous = _rows;
            YamlReaderRow[] larger = ArrayPool<YamlReaderRow>.Shared.Rent(Math.Max(previous.Length * 2, MinimumCapacity));
            previous.AsSpan(0, _count).CopyTo(larger);
            _rows = larger;
            if (previous.Length == 0)
                return;

            previous.AsSpan(0, _count).Clear();
            ArrayPool<YamlReaderRow>.Shared.Return(previous);
        }
    }
}
