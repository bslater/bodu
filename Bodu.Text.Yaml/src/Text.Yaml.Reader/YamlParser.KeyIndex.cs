// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.KeyIndex.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// Indexes keys by their owner, a mapping, and their text, so that the keys of every mapping too large to scan can
    /// be found by one lookup each, and so that a merge can tell which keys a mapping already holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An entry names the row whose key it indexes, and the key's text is compared through that row, so the index holds
    /// no text of its own. The table is open-addressed and probed linearly, at most half full, and is rented from the
    /// shared pool and returned when the parse ends. Each entry carries the generation that added it, so
    /// <see cref="Clear" /> empties the index without touching the table.
    /// </para>
    /// <para>
    /// Keys are hashed with their owner through <see cref="HashCode" />, whose seed is chosen at random for each
    /// process, so that keys cannot be written to collide.
    /// </para>
    /// </remarks>
    private sealed partial class KeyIndex
    {
        /// <summary>The number of slots the table starts with, a power of two.</summary>
        private const int InitialCapacity = 64;

        /// <summary>The table, rented from the shared pool, of a power-of-two length; empty until the first key is added.</summary>
        private Entry[] _entries = [];

        /// <summary>The number of entries of the current generation.</summary>
        private int _count;

        /// <summary>The generation of the entries in use; a slot holding another generation is free.</summary>
        private int _generation = 1;

        /// <summary>The store whose rows the entries name.</summary>
        private YamlReaderStore _store = null!;

        /// <summary>
        /// Makes the index compare keys through the rows of the supplied store.
        /// </summary>
        /// <param name="store">The store being populated.</param>
        public void Attach(YamlReaderStore store) =>
            _store = store;

        /// <summary>
        /// Finds the row that holds a key of an owner.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="key">The key's text.</param>
        /// <returns>
        /// The row index whose key equals <paramref name="key" />, or <c>-1</c> when the owner has none.
        /// </returns>
        public int Find(int owner, YamlText key)
        {
            int slot = FindSlot(owner, key, Hash(owner, _store.GetSpan(key)));
            return slot < 0 ? -1 : _entries[slot].Row;
        }

        /// <summary>
        /// Adds a key of an owner that the index does not hold.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="key">The key's text.</param>
        /// <param name="row">The row that holds the key.</param>
        public void Add(int owner, YamlText key, int row) =>
            Insert(owner, Hash(owner, _store.GetSpan(key)), row);

        /// <summary>
        /// Adds a key of an owner unless the index already holds it.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="key">The key's text.</param>
        /// <param name="row">The row that holds the key.</param>
        /// <returns>
        /// <see langword="true" /> when the key was added; <see langword="false" /> when the owner already has it.
        /// </returns>
        public bool TryAdd(int owner, YamlText key, int row)
        {
            int hash = Hash(owner, _store.GetSpan(key));
            if (FindSlot(owner, key, hash) >= 0)
                return false;

            Insert(owner, hash, row);
            return true;
        }

        /// <summary>
        /// Makes a key of an owner that the index holds name another row with the same key.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="key">The key's text.</param>
        /// <param name="row">The row that now holds the key.</param>
        public void Replace(int owner, YamlText key, int row)
        {
            int slot = FindSlot(owner, key, Hash(owner, _store.GetSpan(key)));
            if (slot >= 0)
                _entries[slot].Row = row;
        }

        /// <summary>
        /// Empties the index, keeping its table.
        /// </summary>
        public void Clear()
        {
            _count = 0;
            if (_generation == int.MaxValue)
            {
                Array.Clear(_entries);
                _generation = 1;
                return;
            }

            _generation++;
        }

        /// <summary>
        /// Empties the index and returns its table to the shared pool.
        /// </summary>
        public void Release()
        {
            Entry[] entries = _entries;
            _entries = [];
            _count = 0;
            _generation = 1;
            _store = null!;
            if (entries.Length > 0)
                ArrayPool<Entry>.Shared.Return(entries);
        }

        /// <summary>
        /// Computes the hash under which a key of an owner is held.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="key">The key's bytes.</param>
        /// <returns>The hash.</returns>
        private static int Hash(int owner, ReadOnlySpan<byte> key)
        {
            var hash = default(HashCode);
            hash.Add(owner);
            hash.AddBytes(key);
            return hash.ToHashCode();
        }

        /// <summary>
        /// Finds the slot of the entry that holds a key of an owner.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="key">The key's text.</param>
        /// <param name="hash">The key's hash.</param>
        /// <returns>The slot index, or <c>-1</c> when the owner has no such key.</returns>
        private int FindSlot(int owner, YamlText key, int hash)
        {
            Entry[] entries = _entries;
            if (_count == 0)
                return -1;

            ReadOnlySpan<byte> text = _store.GetSpan(key);
            int mask = entries.Length - 1;
            for (int slot = hash & mask; ; slot = (slot + 1) & mask)
            {
                ref Entry entry = ref entries[slot];
                if (entry.Generation != _generation)
                    return -1;

                if (entry.Hash == hash && entry.Owner == owner && _store.GetSpan(_store[entry.Row].GetKey()).SequenceEqual(text))
                    return slot;
            }
        }

        /// <summary>
        /// Holds a row under a hash in the first free slot from the one the hash selects, growing the table first when
        /// the entry would fill more than half of it.
        /// </summary>
        /// <param name="owner">The mapping that owns the key.</param>
        /// <param name="hash">The key's hash.</param>
        /// <param name="row">The row that holds the key.</param>
        private void Insert(int owner, int hash, int row)
        {
            if ((_count + 1) * 2 > _entries.Length)
                Grow();

            Place(_entries, new Entry { Generation = _generation, Hash = hash, Owner = owner, Row = row });
            _count++;
        }

        /// <summary>
        /// Moves the entries in use to a rented table of twice as many slots, returning the outgrown table to the pool.
        /// </summary>
        private void Grow()
        {
            Entry[] previous = _entries;
            Entry[] larger = ArrayPool<Entry>.Shared.Rent(Math.Max(previous.Length * 2, InitialCapacity));
            Array.Clear(larger);
            foreach (Entry entry in previous)
            {
                if (entry.Generation == _generation)
                    Place(larger, entry);
            }

            _entries = larger;
            if (previous.Length > 0)
                ArrayPool<Entry>.Shared.Return(previous);
        }

        /// <summary>
        /// Writes an entry to the first slot from the one its hash selects that holds no entry of the current
        /// generation.
        /// </summary>
        /// <param name="entries">The table.</param>
        /// <param name="entry">The entry.</param>
        private void Place(Entry[] entries, Entry entry)
        {
            int mask = entries.Length - 1;
            int slot = entry.Hash & mask;
            while (entries[slot].Generation == _generation)
                slot = (slot + 1) & mask;

            entries[slot] = entry;
        }
    }
}
