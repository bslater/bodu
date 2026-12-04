// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedSerializer.FieldTable.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Delimited;

public static partial class DelimitedSerializer
{
    /// <summary>
    /// Holds the field ranges of every record of a document, read whole before any record is bound, in two rented
    /// arrays rather than an array of strings per record.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each field is two integers: the offset of its text in the source, and its length, or the bitwise complement of
    /// its length for a quoted field that holds doubled quotes, whose text is its content with each pair collapsed.
    /// Each record is the number of fields read before its end.
    /// </para>
    /// <para>
    /// The table holds only integers; its creator returns the arrays to <see cref="ArrayPool{T}.Shared" /> with
    /// <see cref="Dispose" /> in a <see langword="finally" /> block.
    /// </para>
    /// </remarks>
    private struct FieldTable
    {
        /// <summary>The offset and length of each field, two integers per field.</summary>
        private int[] _fields;

        /// <summary>The number of fields read before the end of each record.</summary>
        private int[] _recordEnds;

        /// <summary>The number of integers used in <see cref="_fields" />.</summary>
        private int _fieldLength;

        /// <summary>
        /// Initializes a new instance of the <see cref="FieldTable" /> struct, empty.
        /// </summary>
        /// <param name="sourceLength">The length of the source, from which the initial storage is estimated.</param>
        internal FieldTable(int sourceLength)
        {
            // A field of the 15-column, 176-byte rows the serializer writes averages about a dozen bytes.
            _fields = ArrayPool<int>.Shared.Rent(Math.Clamp(sourceLength / 6, 64, 1 << 20));
            _recordEnds = ArrayPool<int>.Shared.Rent(Math.Clamp(sourceLength / 128, 16, 1 << 16));
            _fieldLength = 0;
            RecordCount = 0;
        }

        /// <summary>
        /// Gets the number of records.
        /// </summary>
        internal int RecordCount { get; private set; }

        /// <summary>
        /// Adds a record's fields.
        /// </summary>
        /// <param name="ranges">The offset and length of each field's text.</param>
        /// <param name="escapedFields">
        /// The indexes, in <paramref name="ranges" />, of the fields whose doubled quotes are collapsed, or
        /// <see langword="null" />.
        /// </param>
        internal void AddRecord(ReadOnlySpan<(int Start, int Length)> ranges, List<int>? escapedFields)
        {
            if (_fields.Length - _fieldLength < ranges.Length * 2)
                _fields = Grow(_fields, _fieldLength, _fieldLength + (ranges.Length * 2));

            int first = _fieldLength;
            foreach ((int start, int length) in ranges)
            {
                _fields[_fieldLength++] = start;
                _fields[_fieldLength++] = length;
            }

            if (escapedFields is not null)
            {
                foreach (int index in escapedFields)
                    _fields[first + (index * 2) + 1] = ~_fields[first + (index * 2) + 1];
            }

            if (RecordCount == _recordEnds.Length)
                _recordEnds = Grow(_recordEnds, RecordCount, RecordCount + 1);

            _recordEnds[RecordCount++] = _fieldLength / 2;
        }

        /// <summary>
        /// Gets the fields of a record, two integers per field.
        /// </summary>
        /// <param name="record">The index of the record.</param>
        /// <returns>The offset and length, or complemented length, of each of the record's fields.</returns>
        internal readonly ReadOnlySpan<int> GetRecord(int record)
        {
            int start = record == 0 ? 0 : _recordEnds[record - 1];
            return _fields.AsSpan(start * 2, (_recordEnds[record] - start) * 2);
        }

        /// <summary>
        /// Returns the arrays to the pool. The table must not be used afterwards.
        /// </summary>
        internal void Dispose()
        {
            ArrayPool<int>.Shared.Return(_fields);
            ArrayPool<int>.Shared.Return(_recordEnds);
            _fields = [];
            _recordEnds = [];
        }

        /// <summary>
        /// Rents a longer array, copies the used part of a full one into it, and returns the full one to the pool.
        /// </summary>
        /// <param name="array">The full array.</param>
        /// <param name="used">The number of integers in use.</param>
        /// <param name="needed">The number of integers needed.</param>
        /// <returns>The longer array.</returns>
        private static int[] Grow(int[] array, int used, int needed)
        {
            int[] grown = ArrayPool<int>.Shared.Rent(Math.Max(array.Length * 2, needed));
            array.AsSpan(0, used).CopyTo(grown);
            ArrayPool<int>.Shared.Return(array);
            return grown;
        }
    }
}
