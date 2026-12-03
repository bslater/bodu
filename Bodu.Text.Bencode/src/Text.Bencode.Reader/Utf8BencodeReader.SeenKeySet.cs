// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReader.SeenKeySet.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Reader;

public ref partial struct Utf8BencodeReader
{
    /// <summary>
    /// Remembers the keys a dictionary has read, by their offsets in the source, so that a read that permits unsorted
    /// keys but not duplicates can find a repeat wherever it stands.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Up to <see cref="LinearScanLimit" /> keys, a lookup compares the key with each key seen; past that the set
    /// indexes its keys by a content hash in an open-addressing table, so that a lookup in a large dictionary compares
    /// only the keys in the key's run of buckets. Either way a key is reported as a repeat exactly when its bytes equal
    /// those of a key seen.
    /// </para>
    /// <para>
    /// The set keeps its arrays when it is cleared, so the dictionaries that open in turn at one depth of a read reuse
    /// them. It holds one dictionary's keys from the first, in the order they were read, so that a reader can tell from
    /// the offsets whether the set is the one its dictionary filled (see <see cref="ValidateUniqueKey" />).
    /// </para>
    /// </remarks>
    private sealed class SeenKeySet
    {
        /// <summary>The number of keys up to which a lookup compares the key with each key seen.</summary>
        private const int LinearScanLimit = 64;

        /// <summary>The number of keys the set holds when it is first allocated.</summary>
        private const int InitialCapacity = 8;

        /// <summary>The start offset and length of each key seen, in the order the keys were read.</summary>
        private (int Start, int Length)[] _keys = new (int Start, int Length)[InitialCapacity];

        /// <summary>The content hash of each key seen, kept while the set indexes its keys.</summary>
        private int[] _hashes = [];

        /// <summary>The hash table: each bucket holds a key's one-based index in <see cref="_keys" />, or zero when empty.</summary>
        private int[] _buckets = [];

        /// <summary>The number of keys seen.</summary>
        private int _count;

        /// <summary>Whether the keys are indexed in <see cref="_buckets" />.</summary>
        private bool _indexed;

        /// <summary>
        /// Gets the number of keys seen.
        /// </summary>
        /// <value>The number of keys the set holds.</value>
        internal int Count => _count;

        /// <summary>
        /// Forgets every key seen, keeping the arrays for the next dictionary.
        /// </summary>
        internal void Clear()
        {
            if (_indexed)
            {
                Array.Clear(_buckets);
                _indexed = false;
            }

            _count = 0;
        }

        /// <summary>
        /// Adds a key unless the set already holds a key of the same bytes.
        /// </summary>
        /// <param name="data">The source the key offsets address.</param>
        /// <param name="start">The key's start offset.</param>
        /// <param name="length">The key's length.</param>
        /// <returns>
        /// <see langword="true" /> when the key was added; <see langword="false" /> when it repeats a key seen, which
        /// leaves the set unchanged.
        /// </returns>
        internal bool TryAdd(ReadOnlySpan<byte> data, int start, int length)
        {
            ReadOnlySpan<byte> key = data.Slice(start, length);
            if (!_indexed)
            {
                if (_count < LinearScanLimit)
                {
                    for (int i = 0; i < _count; i++)
                    {
                        (int seenStart, int seenLength) = _keys[i];
                        if (seenLength == length && key.SequenceEqual(data.Slice(seenStart, seenLength)))
                            return false;
                    }

                    Append(start, length);
                    return true;
                }

                Index(data);
            }

            int hash = HashKey(key);
            int mask = _buckets.Length - 1;
            int bucket = hash & mask;
            while (_buckets[bucket] != 0)
            {
                int seen = _buckets[bucket] - 1;
                (int seenStart, int seenLength) = _keys[seen];
                if (_hashes[seen] == hash && seenLength == length && key.SequenceEqual(data.Slice(seenStart, seenLength)))
                    return false;

                bucket = (bucket + 1) & mask;
            }

            Append(start, length);
            _hashes[_count - 1] = hash;
            _buckets[bucket] = _count;

            // The table is kept at most half full, so that a run of occupied buckets stays short.
            if (_count * 2 > _buckets.Length)
                Rehash(_buckets.Length * 2);

            return true;
        }

        /// <summary>
        /// Finds a key by its start offset, among keys held in the order of their offsets.
        /// </summary>
        /// <param name="start">The key's start offset.</param>
        /// <returns>
        /// The key's index in the order it was added; or <c>-1</c> when the set holds no key at the offset.
        /// </returns>
        internal int IndexOf(int start)
        {
            int low = 0;
            int high = _count - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int seen = _keys[middle].Start;
                if (seen == start)
                    return middle;

                if (seen < start)
                    low = middle + 1;
                else
                    high = middle - 1;
            }

            return -1;
        }

        /// <summary>
        /// Gets the start offset of the key at an index.
        /// </summary>
        /// <param name="index">The key's index in the order it was added, less than <see cref="Count" />.</param>
        /// <returns>The key's start offset.</returns>
        internal int StartAt(int index) =>
            _keys[index].Start;

        /// <summary>
        /// Computes a content hash of a key's bytes (FNV-1a).
        /// </summary>
        /// <param name="key">The key bytes.</param>
        /// <returns>The 32-bit content hash.</returns>
        private static int HashKey(ReadOnlySpan<byte> key)
        {
            uint hash = 2166136261u;
            foreach (byte b in key)
                hash = (hash ^ b) * 16777619u;

            return (int)hash;
        }

        /// <summary>
        /// Records a key's offsets, growing the arrays when they are full.
        /// </summary>
        /// <param name="start">The key's start offset.</param>
        /// <param name="length">The key's length.</param>
        private void Append(int start, int length)
        {
            if (_count == _keys.Length)
            {
                Array.Resize(ref _keys, _keys.Length * 2);
                if (_indexed)
                    Array.Resize(ref _hashes, _keys.Length);
            }

            _keys[_count++] = (start, length);
        }

        /// <summary>
        /// Starts indexing the keys seen by their content hash, which the set does once a linear scan would compare a
        /// key with more than <see cref="LinearScanLimit" /> keys.
        /// </summary>
        /// <param name="data">The source the key offsets address.</param>
        private void Index(ReadOnlySpan<byte> data)
        {
            if (_hashes.Length < _keys.Length)
                _hashes = new int[_keys.Length];

            for (int i = 0; i < _count; i++)
            {
                (int seenStart, int seenLength) = _keys[i];
                _hashes[i] = HashKey(data.Slice(seenStart, seenLength));
            }

            _indexed = true;

            // A table at least four times the number of keys leaves room for this key and more before it must grow.
            int size = Math.Max(_buckets.Length, 4 * LinearScanLimit);
            while (size < 4 * _count)
                size *= 2;

            Rehash(size);
        }

        /// <summary>
        /// Rebuilds the hash table at a new size from the keys' recorded hashes.
        /// </summary>
        /// <param name="size">The number of buckets, a power of two.</param>
        private void Rehash(int size)
        {
            if (_buckets.Length == size)
                Array.Clear(_buckets);
            else
                _buckets = new int[size];

            int mask = size - 1;
            for (int i = 0; i < _count; i++)
            {
                int bucket = _hashes[i] & mask;
                while (_buckets[bucket] != 0)
                    bucket = (bucket + 1) & mask;

                _buckets[bucket] = i + 1;
            }
        }
    }
}
