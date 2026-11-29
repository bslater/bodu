// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCache.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

// The cache through which one parse of a TOML document decodes its keys, so that a key the document repeats is held by
// one string rather than one per occurrence. It maps a key's UTF-8 bytes to the string Encoding.UTF8 decodes from them,
// which is how TOML decodes a key without escapes.
#if TOML
using System.Buffers;
using System.Text;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Decodes the UTF-8 text of the keys one parse reads, decoding each distinct key once, so that a key a document
/// repeats, in every table of an array of tables for one, is held by one string rather than by one per occurrence.
/// </summary>
/// <remarks>
/// <para>
/// A cache belongs to a single parse and is used only on the thread that runs it. It holds nothing until it keeps its
/// first key, and <see cref="Release" /> empties it when the parse ends, returning its two tables, cleared, to the
/// shared array pools, so nothing it holds outlives the parse and a parse allocates for it no more than the strings it
/// decodes.
/// </para>
/// <para>
/// <see cref="GetString" /> returns exactly the text <see cref="Encoding.UTF8" /> decodes from the bytes; only the
/// identity of the string differs, since the reads of equal bytes share one. The cache is bounded whatever the document
/// holds: a key longer than <see cref="MaxKeyLength" /> bytes, and a key for which no slot is free within
/// <see cref="MaxProbes" /> slots of the one it hashes to, is decoded without being kept, and a key that would take the
/// cache past <see cref="MaxEntries" /> keys or <see cref="MaxByteCount" /> bytes empties it first, so that it keeps
/// the keys a document reads last.
/// </para>
/// <para>
/// A key is found by a hash of its bytes in an open-addressed table, probed linearly, at most half of whose slots are
/// in use. The hash is <see cref="HashCode" />'s, whose seed is chosen at random for each process, so keys cannot be
/// written to collide, and the probe bound keeps every lookup to a fixed number of comparisons even when keys do.
/// </para>
/// </remarks>
internal sealed partial class KeyStringCache
{
    /// <summary>The longest key, in UTF-8 bytes, that the cache keeps; a longer key is decoded every time it is read.</summary>
    internal const int MaxKeyLength = 128;

    /// <summary>The most keys the cache holds; a key kept when it holds this many empties it first.</summary>
    internal const int MaxEntries = 1024;

    /// <summary>The most bytes of key text the cache holds; a key whose bytes would take it past this many empties it first.</summary>
    internal const int MaxByteCount = 16 * 1024;

    /// <summary>The most slots a lookup or an insertion examines, from the slot a key hashes to, before it gives up.</summary>
    internal const int MaxProbes = 64;

    /// <summary>The number of slots the table starts with, a power of two.</summary>
    private const int InitialSlotCount = 32;

    /// <summary>The number of bytes the key store starts with.</summary>
    private const int InitialByteCount = 256;

    /// <summary>The table of kept keys, rented from the shared pool, of a power-of-two length; a slot whose <see cref="Entry.Value" /> is <see langword="null" /> is free. <see langword="null" /> until the first key is kept.</summary>
    private Entry[]? _slots;

    /// <summary>The UTF-8 bytes of the kept keys, end to end, in a buffer rented from the shared pool; <see langword="null" /> until the first key is kept.</summary>
    private byte[]? _bytes;

    /// <summary>The number of keys the table holds.</summary>
    private int _count;

    /// <summary>The number of bytes at the start of <see cref="_bytes" /> that hold the text of kept keys.</summary>
    private int _byteCount;

    /// <summary>
    /// Returns the string the supplied UTF-8 key text decodes to, which is the string an earlier read of the same bytes
    /// returned whenever the cache kept that one.
    /// </summary>
    /// <param name="utf8">The UTF-8 text of the key.</param>
    /// <returns>
    /// <see cref="string.Empty" /> for empty text; otherwise a string holding the text <see cref="Encoding.UTF8" />
    /// decodes from <paramref name="utf8" />.
    /// </returns>
    public string GetString(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty)
            return string.Empty;

        if (utf8.Length > MaxKeyLength)
            return Encoding.UTF8.GetString(utf8);

        int hash = Hash(utf8);
        if (_slots is { } slots)
        {
            int mask = slots.Length - 1;
            int index = hash & mask;
            for (int probe = 0; probe < MaxProbes; probe++)
            {
                ref Entry slot = ref slots[index];
                if (slot.Value is null)
                    break;

                if (slot.Hash == hash && _bytes.AsSpan(slot.Start, slot.Length).SequenceEqual(utf8))
                    return slot.Value;

                index = (index + 1) & mask;
            }
        }

        string value = Encoding.UTF8.GetString(utf8);
        Keep(hash, utf8, value);
        return value;
    }

    /// <summary>
    /// Empties the cache and returns its tables, cleared, to the shared array pools.
    /// </summary>
    /// <remarks>
    /// The cache can be used again afterwards, starting empty. Releasing a cache that holds nothing has no effect.
    /// </remarks>
    public void Release()
    {
        if (_slots is { } slots)
        {
            Array.Clear(slots);
            ArrayPool<Entry>.Shared.Return(slots);
            _slots = null;
        }

        if (_bytes is { } bytes)
        {
            bytes.AsSpan(0, _byteCount).Clear();
            ArrayPool<byte>.Shared.Return(bytes);
            _bytes = null;
        }

        _count = 0;
        _byteCount = 0;
    }

    /// <summary>
    /// Computes the hash by which the table finds a key.
    /// </summary>
    /// <param name="utf8">The UTF-8 text of the key.</param>
    /// <returns>The hash of the bytes, under the seed <see cref="HashCode" /> chose for this process.</returns>
    private static int Hash(ReadOnlySpan<byte> utf8)
    {
        var hash = default(HashCode);
        hash.AddBytes(utf8);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Keeps a decoded key that the table does not hold, renting the tables for the first key, growing the table when
    /// half its slots are in use, and emptying the cache first when the key would take it past its bounds.
    /// </summary>
    /// <param name="hash">The hash of the key's bytes.</param>
    /// <param name="utf8">The UTF-8 text of the key.</param>
    /// <param name="value">The string the key decodes to.</param>
    /// <remarks>
    /// A key for which no slot is free within <see cref="MaxProbes" /> slots of the one it hashes to is not kept, so it
    /// is decoded again the next time it is read.
    /// </remarks>
    private void Keep(int hash, ReadOnlySpan<byte> utf8, string value)
    {
        if (_slots is null)
        {
            _slots = ArrayPool<Entry>.Shared.Rent(InitialSlotCount);
            _bytes = ArrayPool<byte>.Shared.Rent(InitialByteCount);
        }
        else if (_count == MaxEntries || _byteCount + utf8.Length > MaxByteCount)
        {
            StartOver();
        }
        else if (_count >= _slots.Length / 2)
        {
            Grow();
        }

        Entry[] slots = _slots;
        int mask = slots.Length - 1;
        int index = hash & mask;
        for (int probe = 0; probe < MaxProbes; probe++)
        {
            ref Entry slot = ref slots[index];
            if (slot.Value is null)
            {
                slot = new Entry(value, hash, Store(utf8), utf8.Length);
                _count++;
                return;
            }

            index = (index + 1) & mask;
        }
    }

    /// <summary>
    /// Copies a key's bytes to the end of the key store, moving the store to a larger rented buffer when it is full.
    /// </summary>
    /// <param name="utf8">The UTF-8 text of the key.</param>
    /// <returns>The offset in the key store at which the copy begins.</returns>
    private int Store(ReadOnlySpan<byte> utf8)
    {
        byte[] bytes = _bytes!;
        int start = _byteCount;
        if (start + utf8.Length > bytes.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(bytes.Length * 2, start + utf8.Length));
            bytes.AsSpan(0, start).CopyTo(larger);
            bytes.AsSpan(0, start).Clear();
            ArrayPool<byte>.Shared.Return(bytes);
            _bytes = bytes = larger;
        }

        utf8.CopyTo(bytes.AsSpan(start));
        _byteCount = start + utf8.Length;
        return start;
    }

    /// <summary>
    /// Moves the kept keys to a rented table of twice as many slots, returning the outgrown table, cleared, to the
    /// pool.
    /// </summary>
    /// <remarks>
    /// A key for which the larger table has no free slot within <see cref="MaxProbes" /> slots of the one it hashes to
    /// is dropped, as a key the cache did not keep.
    /// </remarks>
    private void Grow()
    {
        Entry[] previous = _slots!;
        Entry[] larger = ArrayPool<Entry>.Shared.Rent(previous.Length * 2);
        int mask = larger.Length - 1;
        int count = 0;
        foreach (Entry entry in previous)
        {
            if (entry.Value is null)
                continue;

            int index = entry.Hash & mask;
            for (int probe = 0; probe < MaxProbes; probe++)
            {
                if (larger[index].Value is null)
                {
                    larger[index] = entry;
                    count++;
                    break;
                }

                index = (index + 1) & mask;
            }
        }

        Array.Clear(previous);
        ArrayPool<Entry>.Shared.Return(previous);
        _slots = larger;
        _count = count;
    }

    /// <summary>
    /// Drops every kept key, keeping the tables, so that the cache holds the keys read from here on.
    /// </summary>
    private void StartOver()
    {
        Array.Clear(_slots!);
        _bytes.AsSpan(0, _byteCount).Clear();
        _count = 0;
        _byteCount = 0;
    }
}
#endif
