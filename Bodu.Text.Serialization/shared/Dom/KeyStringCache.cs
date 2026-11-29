// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCache.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

// The cache through which one parse of a TOML or YAML document decodes its keys, so that a key the document repeats is
// held by one string rather than one per occurrence. It maps a key's UTF-8 bytes to the string Encoding.UTF8 decodes
// from them, which is how both formats decode a key without escapes, so it serves them as it is.
#if TOML || YAML
using System.Buffers;
using System.Buffers.Binary;
using System.Text;

#if TOML
namespace Bodu.Text.Toml.Reader;
#else
namespace Bodu.Text.Yaml.Reader;
#endif

/// <summary>
/// Decodes the UTF-8 text of the keys one parse reads, decoding each distinct key once, so that a key a document
/// repeats, in every table of an array of tables or in every mapping of a sequence, is held by one string rather than
/// by one per occurrence.
/// </summary>
/// <remarks>
/// <para>
/// A cache belongs to a single parse and is used only on the thread that runs it. It holds nothing until it keeps its
/// first key, and <see cref="Release" /> empties it when the parse ends, returning its two tables, cleared, to the
/// shared array pools, so nothing it holds outlives the parse, and a parse that finds its tables in the pools allocates
/// nothing for it beyond the cache object and the strings it decodes.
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
/// A cache that fills up having found keys again fewer times than half the keys it holds is doing little for the parse,
/// whose keys hardly repeat, so it then decodes the next <see cref="InitialBypassLength" /> keys without looking them
/// up or keeping them, twice as many each further time it fills up to as little purpose, up to
/// <see cref="MaxBypassLength" />, and the fewest again once it fills up with keys that do repeat. A document whose
/// keys never repeat therefore pays for the cache on only a small share of its keys.
/// </para>
/// <para>
/// A key is found by a hash of its bytes in an open-addressed table, probed linearly, at most half of whose slots are
/// in use. The hash folds 128-bit products of the key's bytes with a seed chosen at random for each process, so keys
/// cannot be written to collide, and the probe bound keeps every lookup to a fixed number of comparisons even when keys
/// do.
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

    /// <summary>The number of keys decoded without the cache after it first fills up with keys that hardly repeat.</summary>
    internal const int InitialBypassLength = 4 * MaxEntries;

    /// <summary>The most keys decoded without the cache after it fills up with keys that hardly repeat, however often it does.</summary>
    internal const int MaxBypassLength = 64 * MaxEntries;

    /// <summary>The number of slots the table starts with, a power of two.</summary>
    private const int InitialSlotCount = 32;

    /// <summary>The number of bytes the key store starts with.</summary>
    private const int InitialByteCount = 256;

    /// <summary>An odd 64-bit constant with well-mixed bits, folded into the first operand of each product the hash forms.</summary>
    private const ulong HashPrime0 = 0xA0761D6478BD642FUL;

    /// <summary>An odd 64-bit constant with well-mixed bits, folded into the second operand of each product the hash forms.</summary>
    private const ulong HashPrime1 = 0xE7037ED1A0B428DBUL;

    /// <summary>The seed of the hash, chosen at random once per process, so that which keys share a slot cannot be known ahead.</summary>
    private static readonly ulong s_hashSeed = (ulong)Random.Shared.NextInt64();

    /// <summary>The table of kept keys, rented from the shared pool, of a power-of-two length; a slot whose <see cref="Entry.Value" /> is <see langword="null" /> is free. <see langword="null" /> until the first key is kept.</summary>
    private Entry[]? _slots;

    /// <summary>The UTF-8 bytes of the kept keys, end to end, in a buffer rented from the shared pool; <see langword="null" /> until the first key is kept.</summary>
    private byte[]? _bytes;

    /// <summary>The number of keys the table holds.</summary>
    private int _count;

    /// <summary>The number of bytes at the start of <see cref="_bytes" /> that hold the text of kept keys.</summary>
    private int _byteCount;

    /// <summary>The number of reads since the cache last started over that found their key, counted up to the number of keys it holds, which is all that its use is judged by.</summary>
    private int _hits;

    /// <summary>The number of keys still to be decoded without the cache, after it filled up with keys that hardly repeat.</summary>
    private int _bypass;

    /// <summary>The number of keys to decode without the cache the next time it fills up with keys that hardly repeat.</summary>
    private int _bypassLength = InitialBypassLength;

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

        if (_bypass > 0)
        {
            _bypass--;
            return Encoding.UTF8.GetString(utf8);
        }

        if (utf8.Length > MaxKeyLength)
            return Encoding.UTF8.GetString(utf8);

        int hash = Hash(utf8);
        int free = -1;
        if (_slots is { } slots)
        {
            int mask = slots.Length - 1;
            int index = hash & mask;
            for (int probe = 0; probe < MaxProbes; probe++)
            {
                ref Entry slot = ref slots[index];
                if (slot.Value is null)
                {
                    free = index;
                    break;
                }

                if (slot.Hash == hash && _bytes.AsSpan(slot.Start, slot.Length).SequenceEqual(utf8))
                {
                    if (_hits < _count)
                        _hits++;

                    return slot.Value;
                }

                index = (index + 1) & mask;
            }
        }

        string value = Encoding.UTF8.GetString(utf8);
        Keep(hash, utf8, value, free);
        return value;
    }

    /// <summary>
    /// Empties the cache and returns its tables, cleared, to the shared array pools.
    /// </summary>
    /// <remarks>
    /// The cache can be used again afterwards, starting empty and looking up every key. Releasing a cache that holds
    /// nothing has no effect.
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
        _hits = 0;
        _bypass = 0;
        _bypassLength = InitialBypassLength;
    }

    /// <summary>
    /// Computes the hash by which the table finds a key.
    /// </summary>
    /// <param name="utf8">The UTF-8 text of the key, of one byte or more.</param>
    /// <returns>The hash of the bytes, under the seed chosen for this process.</returns>
    /// <remarks>
    /// The bytes are read as whole words, the first and last of them overlapping for a key whose length is not a
    /// multiple of the word, and each pair of words is folded, with the seed, into the high and low halves of their
    /// 128-bit product, whose low bits, which pick the slot, depend on every bit of both.
    /// </remarks>
    private static int Hash(ReadOnlySpan<byte> utf8)
    {
        int length = utf8.Length;
        ulong seed = s_hashSeed;
        ulong first;
        ulong last;
        if (length > 16)
        {
            for (int i = 0; i + 16 < length; i += 16)
            {
                seed = Fold(
                    BinaryPrimitives.ReadUInt64LittleEndian(utf8[i..]) ^ seed ^ HashPrime0,
                    BinaryPrimitives.ReadUInt64LittleEndian(utf8[(i + 8)..]) ^ seed ^ HashPrime1);
            }

            first = BinaryPrimitives.ReadUInt64LittleEndian(utf8[(length - 16)..]);
            last = BinaryPrimitives.ReadUInt64LittleEndian(utf8[(length - 8)..]);
        }
        else if (length >= 8)
        {
            first = BinaryPrimitives.ReadUInt64LittleEndian(utf8);
            last = BinaryPrimitives.ReadUInt64LittleEndian(utf8[(length - 8)..]);
        }
        else if (length >= 4)
        {
            first = BinaryPrimitives.ReadUInt32LittleEndian(utf8);
            last = BinaryPrimitives.ReadUInt32LittleEndian(utf8[(length - 4)..]);
        }
        else
        {
            first = ((ulong)utf8[0] << 16) | ((ulong)utf8[length >> 1] << 8) | utf8[length - 1];
            last = 0;
        }

        ulong hash = Fold(first ^ seed ^ HashPrime0, last ^ seed ^ HashPrime1);
        return (int)Fold(hash ^ HashPrime0, (ulong)length ^ HashPrime1);
    }

    /// <summary>
    /// Folds the 128-bit product of two words into one word.
    /// </summary>
    /// <param name="left">The first factor.</param>
    /// <param name="right">The second factor.</param>
    /// <returns>The high half of the product exclusive-or its low half.</returns>
    private static ulong Fold(ulong left, ulong right)
    {
        ulong high = Math.BigMul(left, right, out ulong low);
        return high ^ low;
    }

    /// <summary>
    /// Keeps a decoded key that the table does not hold: in the free slot the lookup found when the tables have room
    /// for it, and otherwise after renting the tables for the first key, emptying the cache when the key would take it
    /// past its bounds, or growing the table when half its slots are in use.
    /// </summary>
    /// <param name="hash">The hash of the key's bytes.</param>
    /// <param name="utf8">The UTF-8 text of the key.</param>
    /// <param name="value">The string the key decodes to.</param>
    /// <param name="free">The free slot the lookup stopped at, or <c>-1</c> when it found none.</param>
    /// <remarks>
    /// A key for which no slot is free within <see cref="MaxProbes" /> slots of the one it hashes to is not kept, so it
    /// is decoded again the next time it is read.
    /// </remarks>
    private void Keep(int hash, ReadOnlySpan<byte> utf8, string value, int free)
    {
        if (_slots is null)
        {
            _slots = ArrayPool<Entry>.Shared.Rent(InitialSlotCount);
            _bytes = ArrayPool<byte>.Shared.Rent(InitialByteCount);
            free = hash & (_slots.Length - 1);
        }
        else if (_count == MaxEntries || _byteCount + utf8.Length > MaxByteCount)
        {
            StartOver();
            free = hash & (_slots.Length - 1);
        }
        else if (_count >= _slots.Length / 2)
        {
            Grow();
            free = FindFreeSlot(hash);
        }

        if (free < 0)
            return;

        _slots[free] = new Entry(value, hash, Store(utf8), utf8.Length);
        _count++;
    }

    /// <summary>
    /// Finds the first free slot within <see cref="MaxProbes" /> slots of the one a key hashes to.
    /// </summary>
    /// <param name="hash">The hash of the key's bytes.</param>
    /// <returns>The index of the free slot, or <c>-1</c> when there is none.</returns>
    private int FindFreeSlot(int hash)
    {
        Entry[] slots = _slots!;
        int mask = slots.Length - 1;
        int index = hash & mask;
        for (int probe = 0; probe < MaxProbes; probe++)
        {
            if (slots[index].Value is null)
                return index;

            index = (index + 1) & mask;
        }

        return -1;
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
    /// Drops every kept key, keeping the tables, so that the cache holds the keys read from here on, and decides
    /// whether the keys it held repeated often enough for the cache to look up the keys that follow.
    /// </summary>
    /// <remarks>
    /// The cache judges itself by the reads that found their key since it last started over. When they are fewer than
    /// half the keys it held, it decodes the next keys without looking them up: <see cref="InitialBypassLength" /> of
    /// them the first time, and each time again twice as many as the time before, up to <see cref="MaxBypassLength" />.
    /// When they are not, the next such span is the shortest again.
    /// </remarks>
    private void StartOver()
    {
        if (_hits < _count / 2)
        {
            _bypass = _bypassLength;
            _bypassLength = Math.Min(_bypassLength * 2, MaxBypassLength);
        }
        else
        {
            _bypassLength = InitialBypassLength;
        }

        Array.Clear(_slots!);
        _bytes.AsSpan(0, _byteCount).Clear();
        _count = 0;
        _byteCount = 0;
        _hits = 0;
    }
}
#endif
