// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlKeyIndex.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// A hashed index of the keyed children of the tables a <see cref="TomlDocumentBuilder" /> found large, so that a key
/// in such a table is found in constant time rather than by walking the table's children.
/// </summary>
/// <remarks>
/// <para>
/// One index covers every large table of a row store: an entry maps a table's row and a key's UTF-8 bytes to the row of
/// the child that key names, and the key's bytes are read back from that row rather than copied, so an entry is twelve
/// bytes. The table is open-addressed, probed linearly, and never more than half full, so a probe always reaches a free
/// slot. A free slot holds a child row of zero, which no child can have, since row zero is the document root.
/// </para>
/// <para>
/// The slots are rented from the shared pool when the first entry is added, and <see cref="Release" /> returns them;
/// the index is a value that holds nothing else, so the store that owns it returns it once, when the store is done
/// with. The hash folds the table's row and the key's bytes through <see cref="HashCode" />, whose seed is chosen at
/// random for each process, so keys cannot be written to collide.
/// </para>
/// </remarks>
internal partial struct TomlKeyIndex
{
    /// <summary>The number of slots the index starts with, a power of two.</summary>
    private const int InitialSlotCount = 64;

    /// <summary>The slots, rented from the shared pool, of a power-of-two length, or <see langword="null" /> until the first entry is added.</summary>
    private Slot[]? _slots;

    /// <summary>The number of entries the slots hold.</summary>
    private int _count;

    /// <summary>
    /// Computes the hash under which the index holds the child that a key names in a table.
    /// </summary>
    /// <param name="table">The row of the table.</param>
    /// <param name="key">The UTF-8 bytes of the key.</param>
    /// <returns>The hash of the table's row and the key's bytes, under the seed chosen for this process.</returns>
    public static int Hash(int table, ReadOnlySpan<byte> key)
    {
        var hash = default(HashCode);
        hash.Add(table);
        hash.AddBytes(key);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Finds the child that a key names in an indexed table.
    /// </summary>
    /// <param name="table">The row of the table, which must be indexed.</param>
    /// <param name="key">The UTF-8 bytes of the key.</param>
    /// <param name="hash">
    /// The hash of <paramref name="table" /> and <paramref name="key" />, from <see cref="Hash" />.
    /// </param>
    /// <param name="rows">The row store, from whose rows the keys of the children are read.</param>
    /// <param name="source">The source the row store was parsed from.</param>
    /// <param name="escapedKeys">The store of the decoded bytes of the keys spelled with escapes.</param>
    /// <returns>The row of the child the key names, or <c>-1</c> when the table has no such key.</returns>
    public readonly int Find(int table, ReadOnlySpan<byte> key, int hash, ReadOnlySpan<TomlReaderRow> rows, ReadOnlySpan<byte> source, ReadOnlySpan<byte> escapedKeys)
    {
        Slot[]? slots = _slots;
        if (slots is null)
            return -1;

        int mask = slots.Length - 1;
        int index = hash & mask;
        while (true)
        {
            ref readonly Slot slot = ref slots[index];
            if (slot.Child == 0)
                return -1;

            if (slot.Hash == hash && slot.Table == table && rows[slot.Child].GetKey(source, escapedKeys).SequenceEqual(key))
                return slot.Child;

            index = (index + 1) & mask;
        }
    }

    /// <summary>
    /// Adds the child that a key names in a table, which the index must not yet hold.
    /// </summary>
    /// <param name="table">The row of the table.</param>
    /// <param name="child">The row of the child, which is never zero.</param>
    /// <param name="hash">The hash of the table's row and the child's key, from <see cref="Hash" />.</param>
    public void Add(int table, int child, int hash)
    {
        if (_slots is null)
            _slots = RentSlots(InitialSlotCount);
        else if ((_count + 1) * 2 > _slots.Length)
            Grow();

        Insert(_slots, new Slot(hash, table, child));
        _count++;
    }

    /// <summary>
    /// Returns the slots to the shared pool and empties the index.
    /// </summary>
    /// <remarks>
    /// The index can be used again afterwards, starting empty. Releasing an index that holds nothing has no effect.
    /// </remarks>
    public void Release()
    {
        if (_slots is { } slots)
        {
            ArrayPool<Slot>.Shared.Return(slots);
            _slots = null;
        }

        _count = 0;
    }

    /// <summary>
    /// Rents a slot array of at least the supplied length and clears it, so every slot is free.
    /// </summary>
    /// <param name="length">The number of slots required, a power of two.</param>
    /// <returns>The cleared slots, whose length is a power of two.</returns>
    private static Slot[] RentSlots(int length)
    {
        Slot[] slots = ArrayPool<Slot>.Shared.Rent(length);
        Array.Clear(slots);
        return slots;
    }

    /// <summary>
    /// Writes an entry into the first free slot from the one its hash selects.
    /// </summary>
    /// <param name="slots">The slots, which hold at least one free slot.</param>
    /// <param name="entry">The entry to write.</param>
    private static void Insert(Slot[] slots, Slot entry)
    {
        int mask = slots.Length - 1;
        int index = entry.Hash & mask;
        while (slots[index].Child != 0)
            index = (index + 1) & mask;

        slots[index] = entry;
    }

    /// <summary>
    /// Moves the entries to a rented slot array of twice the length, returning the outgrown one to the pool.
    /// </summary>
    private void Grow()
    {
        Slot[] previous = _slots!;
        Slot[] larger = RentSlots(previous.Length * 2);
        foreach (Slot entry in previous)
        {
            if (entry.Child != 0)
                Insert(larger, entry);
        }

        ArrayPool<Slot>.Shared.Return(previous);
        _slots = larger;
    }
}
