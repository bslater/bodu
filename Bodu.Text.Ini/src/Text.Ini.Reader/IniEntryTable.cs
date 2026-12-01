// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTable.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.Ini.Reader;

/// <summary>
/// Normalizes an INI document as <see cref="IniNormalizedDocument" /> normalizes it, with the same duplicate-section
/// and duplicate-key policies and the same global-key collision check, but keeps each section name, key and value as a
/// range of the source in rented tables, so that no text is decoded until a binder asks for it.
/// </summary>
/// <remarks>
/// <para>
/// Two names or keys are the same when their decoded text is ordinally equal, as the string-keyed dictionaries of
/// <see cref="IniNormalizedDocument" /> find them: ASCII text is compared on its bytes, and any other text decoded, so
/// that two invalid UTF-8 sequences that both decode to U+FFFD are the same key, as they are as strings.
/// </para>
/// <para>
/// The table is a <see langword="ref" /> structure that its creator owns: it takes its storage from the last table its
/// thread disposed, or makes its own, holds no reference to any object but those arrays, and leaves them for the next
/// table on <see cref="Dispose" />, which the creator calls in a <see langword="finally" /> block, whatever is thrown.
/// </para>
/// </remarks>
internal ref partial struct IniEntryTable
{
    /// <summary>The index of the global section, which holds the entries before the first section header.</summary>
    internal const int GlobalSection = 0;

    /// <summary>The longest text decoded onto the stack to compare it; longer text is decoded into a rented buffer.</summary>
    private const int StackDecodeLength = 128;

    /// <summary>The most entries whose storage a thread keeps for its next table; a larger table's is let go.</summary>
    private const int MaxKeptEntries = 1024;

    /// <summary>The most sections whose storage a thread keeps for its next table; a larger table's is let go.</summary>
    private const int MaxKeptSections = 256;

    /// <summary>The storage the last table the thread disposed left for the next, or <see langword="null" /> while a table holds it.</summary>
    [ThreadStatic]
    private static Storage? s_kept;

    /// <summary>The source bytes the ranges index.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The holder the table leaves its storage in for the next table its thread creates.</summary>
    private readonly Storage _storage;

    /// <summary>The entries, in the order their keys first appeared, each linked to the next of its section.</summary>
    private Entry[] _entries;

    /// <summary>The number of entries.</summary>
    private int _entryCount;

    /// <summary>The sections, the global section first and then in the order their names first appeared.</summary>
    private Section[] _sections;

    /// <summary>The number of sections, the global section included.</summary>
    private int _sectionCount;

    /// <summary>For each bucket of the entry hash, the index of the first entry in it, or <c>-1</c>.</summary>
    private int[] _entryBuckets;

    /// <summary>For each bucket of the section hash, the index of the first section in it, or <c>-1</c>.</summary>
    private int[] _sectionBuckets;

    /// <summary>The number of entry buckets in use, a power of two no greater than the length of <see cref="_entryBuckets" />.</summary>
    private int _entryBucketCount;

    /// <summary>The number of section buckets in use, a power of two no greater than the length of <see cref="_sectionBuckets" />.</summary>
    private int _sectionBucketCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="IniEntryTable" /> struct over a source, holding only the empty
    /// global section.
    /// </summary>
    /// <param name="source">The INI source bytes, which the table's ranges index.</param>
    /// <remarks>
    /// The table takes the storage the last table on the thread left, so that a document on a thread that has read one
    /// before allocates nothing, and leaves the thread's slot empty while it holds it, so that a table created while
    /// another is in use, by a nested call, makes its own.
    /// </remarks>
    internal IniEntryTable(ReadOnlySpan<byte> source)
    {
        Storage? kept = s_kept;
        s_kept = null;

        _source = source;
        _storage = kept ?? new Storage();
        _entries = _storage.Entries ?? new Entry[16];
        _sections = _storage.Sections ?? new Section[4];
        int[] entryBuckets = _storage.EntryBuckets ?? new int[32];
        int[] sectionBuckets = _storage.SectionBuckets ?? new int[8];

        // A table starts with the fewest buckets, whatever the storage left behind holds, and empties only those.
        _entryBuckets = entryBuckets;
        _sectionBuckets = sectionBuckets;
        _entryBucketCount = 32;
        _sectionBucketCount = 8;
        entryBuckets.AsSpan(0, _entryBucketCount).Fill(-1);
        sectionBuckets.AsSpan(0, _sectionBucketCount).Fill(-1);

        _sections[GlobalSection] = new Section { First = -1, Last = -1, BucketNext = -1 };
        _sectionCount = 1;
    }

    /// <summary>
    /// Gets the number of sections other than the global section.
    /// </summary>
    /// <value>The number of named sections, which are numbered from one.</value>
    internal readonly int NamedSectionCount => _sectionCount - 1;

    /// <summary>
    /// Reads a document into the table, applying the duplicate-section and duplicate-key policies, and rejects a global
    /// key that is also the name of a section, as <see cref="IniNormalizedDocument.Parse" /> does.
    /// </summary>
    /// <param name="options">The document-model duplicate policies.</param>
    /// <exception cref="IniFormatException">
    /// Thrown when the bytes are not valid INI, or when a duplicate section, duplicate key, or global-key/section-name
    /// collision violates the configured policies, with the message, line and offset
    /// <see cref="IniNormalizedDocument.Parse" /> reports.
    /// </exception>
    internal void Fill(IniDocumentOptions options)
    {
        var reader = new Utf8IniReader(_source, IniReaderOptions.Default, raw: true);
        int current = GlobalSection;
        int pendingKeyStart = 0;
        int pendingKeyLength = 0;
        int pendingKeyLine = 0;
        int pendingKeyOffset = 0;

        while (true)
        {
            // An entry line is read in one step, its key and value together; any other line, and an entry line the
            // reader declines to read so, is read token by token.
            if (reader.TryReadRawEntry(out int keyStart, out int keyLength, out int valueStart, out int valueLength, out int keyLine))
            {
                AddEntry(current, keyStart, keyLength, valueStart, valueLength, options.DuplicateKeyBehavior, keyLine, keyStart);
                continue;
            }

            if (!reader.Read())
                break;

            switch (reader.TokenType)
            {
                case IniTokenType.SectionHeader:
                    int nameStart = reader.RawStart;
                    int nameLength = reader.RawSpan.Length;
                    int existing = FindSection(nameStart, nameLength, Hash(_source.Slice(nameStart, nameLength), out bool nameIsAscii), nameIsAscii);
                    if (existing >= 0)
                    {
                        if (options.DuplicateSectionBehavior == IniDuplicateSectionBehavior.Disallowed)
                        {
                            throw new IniFormatException(
                                string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Format_Invalid_IniDuplicateSection, Decode(nameStart, nameLength)),
                                reader.LineNumber,
                                reader.TokenStartIndex);
                        }

                        current = existing;
                    }
                    else
                    {
                        current = AddSection(nameStart, nameLength);
                    }

                    break;

                case IniTokenType.PropertyName:
                    // A duplicate key is found on the value that follows, but it is reported at the key.
                    pendingKeyStart = reader.RawStart;
                    pendingKeyLength = reader.RawSpan.Length;
                    pendingKeyLine = reader.LineNumber;
                    pendingKeyOffset = reader.TokenStartIndex;
                    break;

                case IniTokenType.String:
                    AddEntry(current, pendingKeyStart, pendingKeyLength, reader.RawStart, reader.RawSpan.Length, options.DuplicateKeyBehavior, pendingKeyLine, pendingKeyOffset);
                    break;

                default:
                    break;
            }
        }

        // Only a named section can collide with a global key.
        for (int entry = _sectionCount > 1 ? FirstEntry(GlobalSection) : -1; entry >= 0; entry = NextEntry(entry))
        {
            ref Entry global = ref _entries[entry];
            if (FindSection(global.KeyStart, global.KeyLength, global.KeyHash, global.KeyIsAscii) >= 0)
            {
                throw new IniFormatException(
                    string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Format_Invalid_IniGlobalKeyCollision, Decode(global.KeyStart, global.KeyLength)));
            }
        }
    }

    /// <summary>
    /// Gets the first entry of a section, in the order its keys first appeared.
    /// </summary>
    /// <param name="section">The section: <see cref="GlobalSection" />, or a named section from one.</param>
    /// <returns>The index of the entry, or <c>-1</c> when the section has none.</returns>
    internal readonly int FirstEntry(int section) => _sections[section].First;

    /// <summary>
    /// Gets the entry that follows an entry in its section.
    /// </summary>
    /// <param name="entry">The index of the entry.</param>
    /// <returns>The index of the next entry, or <c>-1</c> after the last.</returns>
    internal readonly int NextEntry(int entry) => _entries[entry].Next;

    /// <summary>
    /// Gets the bytes of an entry's key.
    /// </summary>
    /// <param name="entry">The index of the entry.</param>
    /// <returns>The key's bytes in the source, trimmed as the reader trims them.</returns>
    internal readonly ReadOnlySpan<byte> GetKey(int entry) => _source.Slice(_entries[entry].KeyStart, _entries[entry].KeyLength);

    /// <summary>
    /// Gets a value indicating whether an entry's key is ASCII.
    /// </summary>
    /// <param name="entry">The index of the entry.</param>
    /// <returns><see langword="true" /> when every byte of the key is ASCII.</returns>
    internal readonly bool IsKeyAscii(int entry) => _entries[entry].KeyIsAscii;

    /// <summary>
    /// Gets the bytes of an entry's value: the value the duplicate-key policy kept.
    /// </summary>
    /// <param name="entry">The index of the entry.</param>
    /// <returns>The value's bytes in the source, trimmed as the reader trims them.</returns>
    internal readonly ReadOnlySpan<byte> GetValue(int entry) => _source.Slice(_entries[entry].ValueStart, _entries[entry].ValueLength);

    /// <summary>
    /// Gets the bytes of a named section's name.
    /// </summary>
    /// <param name="section">The index of the section, from one.</param>
    /// <returns>The name's bytes in the source, from the header the section first appeared under.</returns>
    internal readonly ReadOnlySpan<byte> GetSectionName(int section) => _source.Slice(_sections[section].NameStart, _sections[section].NameLength);

    /// <summary>
    /// Leaves the table's storage for the next table the thread creates, unless it has grown beyond what a thread
    /// keeps. The table must not be used afterwards.
    /// </summary>
    /// <remarks>
    /// The storage holds only offsets, lengths, hashes and links, never a reference to an object, so nothing is
    /// cleared.
    /// </remarks>
    internal void Dispose()
    {
        _storage.Entries = _entries.Length <= MaxKeptEntries ? _entries : null;
        _storage.Sections = _sections.Length <= MaxKeptSections ? _sections : null;
        _storage.EntryBuckets = _entryBuckets.Length <= MaxKeptEntries * 2 ? _entryBuckets : null;
        _storage.SectionBuckets = _sectionBuckets.Length <= MaxKeptSections * 2 ? _sectionBuckets : null;
        s_kept = _storage;

        _entries = [];
        _sections = [];
        _entryBuckets = [];
        _sectionBuckets = [];
    }

    /// <summary>
    /// Makes an array twice as long as a full one and copies its items into it.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="array">The full array.</param>
    /// <param name="count">The number of items in it.</param>
    /// <returns>The longer array.</returns>
    private static T[] Grow<T>(T[] array, int count)
    {
        var grown = new T[array.Length * 2];
        array.AsSpan(0, count).CopyTo(grown);
        return grown;
    }

    /// <summary>
    /// Hashes text so that two texts that decode to the same string have the same hash: ASCII text on its bytes, and
    /// any other text on its decoded characters.
    /// </summary>
    /// <param name="text">The text's bytes.</param>
    /// <param name="isAscii">When this method returns, whether the text is ASCII.</param>
    /// <returns>The hash.</returns>
    private static int Hash(ReadOnlySpan<byte> text, out bool isAscii)
    {
        // The hash of ASCII text is found as the text is tested, in one pass over its bytes.
        isAscii = FlatHash.TryAscii(text, out int asciiHash);
        if (isAscii)
            return asciiHash;

        uint hash = 2166136261;
        char[]? rented = null;
        Span<char> chars = text.Length <= StackDecodeLength
            ? stackalloc char[StackDecodeLength]
            : (rented = ArrayPool<char>.Shared.Rent(text.Length));

        foreach (char value in chars[..Encoding.UTF8.GetChars(text, chars)])
            hash = (hash ^ value) * 16777619;

        if (rented is not null)
            ArrayPool<char>.Shared.Return(rented);

        return (int)hash;
    }

    /// <summary>
    /// Determines whether two ranges of the source decode to ordinally equal text.
    /// </summary>
    /// <param name="firstStart">The offset of the first range.</param>
    /// <param name="firstLength">The length of the first range.</param>
    /// <param name="firstIsAscii">Whether the first range is ASCII.</param>
    /// <param name="secondStart">The offset of the second range.</param>
    /// <param name="secondLength">The length of the second range.</param>
    /// <param name="secondIsAscii">Whether the second range is ASCII.</param>
    /// <returns><see langword="true" /> when the decoded texts are equal.</returns>
    /// <remarks>
    /// ASCII text decodes to itself, and text with any other byte decodes to text with a character beyond ASCII, so
    /// ASCII text equals only ASCII text, byte for byte. Other text equals byte for byte when its bytes do, and is
    /// otherwise decoded, since invalid sequences decode alike.
    /// </remarks>
    private readonly bool TextEquals(int firstStart, int firstLength, bool firstIsAscii, int secondStart, int secondLength, bool secondIsAscii)
    {
        if (firstIsAscii != secondIsAscii)
            return false;

        ReadOnlySpan<byte> first = _source.Slice(firstStart, firstLength);
        ReadOnlySpan<byte> second = _source.Slice(secondStart, secondLength);
        if (first.SequenceEqual(second))
            return true;

        return !firstIsAscii && DecodedEquals(first, second);
    }

    /// <summary>
    /// Determines whether two texts decode to ordinally equal strings.
    /// </summary>
    /// <param name="first">The first text's bytes.</param>
    /// <param name="second">The second text's bytes.</param>
    /// <returns><see langword="true" /> when the decoded texts are equal.</returns>
    private static bool DecodedEquals(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        char[]? rentedFirst = null;
        char[]? rentedSecond = null;
        Span<char> firstChars = first.Length <= StackDecodeLength
            ? stackalloc char[StackDecodeLength]
            : (rentedFirst = ArrayPool<char>.Shared.Rent(first.Length));
        Span<char> secondChars = second.Length <= StackDecodeLength
            ? stackalloc char[StackDecodeLength]
            : (rentedSecond = ArrayPool<char>.Shared.Rent(second.Length));

        bool equal = firstChars[..Encoding.UTF8.GetChars(first, firstChars)].SequenceEqual(secondChars[..Encoding.UTF8.GetChars(second, secondChars)]);

        if (rentedFirst is not null)
            ArrayPool<char>.Shared.Return(rentedFirst);

        if (rentedSecond is not null)
            ArrayPool<char>.Shared.Return(rentedSecond);

        return equal;
    }

    /// <summary>
    /// Decodes a range of the source, as the reader decodes a token's text.
    /// </summary>
    /// <param name="start">The offset of the range.</param>
    /// <param name="length">The length of the range.</param>
    /// <returns>The decoded text.</returns>
    private readonly string Decode(int start, int length) =>
        Encoding.UTF8.GetString(_source.Slice(start, length));

    /// <summary>
    /// Empties a larger set of entry buckets, in the storage the table holds when it is long enough, and links every
    /// entry into it again.
    /// </summary>
    /// <param name="count">The new number of buckets, a power of two.</param>
    private void RehashEntries(int count)
    {
        if (_entryBuckets.Length < count)
            _entryBuckets = new int[count];

        _entryBuckets.AsSpan(0, count).Fill(-1);
        _entryBucketCount = count;

        for (int entry = 0; entry < _entryCount; entry++)
        {
            ref Entry item = ref _entries[entry];
            int bucket = (item.KeyHash ^ (item.Section * -1640531535)) & (count - 1);
            item.BucketNext = _entryBuckets[bucket];
            _entryBuckets[bucket] = entry;
        }
    }

    /// <summary>
    /// Empties a larger set of section buckets, in the storage the table holds when it is long enough, and links every
    /// named section into it again.
    /// </summary>
    /// <param name="count">The new number of buckets, a power of two.</param>
    private void RehashSections(int count)
    {
        if (_sectionBuckets.Length < count)
            _sectionBuckets = new int[count];

        _sectionBuckets.AsSpan(0, count).Fill(-1);
        _sectionBucketCount = count;

        for (int section = GlobalSection + 1; section < _sectionCount; section++)
        {
            ref Section item = ref _sections[section];
            int bucket = item.NameHash & (count - 1);
            item.BucketNext = _sectionBuckets[bucket];
            _sectionBuckets[bucket] = section;
        }
    }

    /// <summary>
    /// Finds the named section whose name decodes to the same text as a range of the source.
    /// </summary>
    /// <param name="nameStart">The offset of the name.</param>
    /// <param name="nameLength">The length of the name.</param>
    /// <param name="nameHash">The name's hash, from <see cref="Hash" />.</param>
    /// <param name="nameIsAscii">Whether the name is ASCII.</param>
    /// <returns>The index of the section, or <c>-1</c> when there is none.</returns>
    private readonly int FindSection(int nameStart, int nameLength, int nameHash, bool nameIsAscii)
    {
        for (int section = _sectionBuckets[nameHash & (_sectionBucketCount - 1)]; section >= 0; section = _sections[section].BucketNext)
        {
            ref Section candidate = ref _sections[section];
            if (candidate.NameHash == nameHash && TextEquals(candidate.NameStart, candidate.NameLength, candidate.NameIsAscii, nameStart, nameLength, nameIsAscii))
                return section;
        }

        return -1;
    }

    /// <summary>
    /// Adds a named section, after the last, with no entries.
    /// </summary>
    /// <param name="nameStart">The offset of the name.</param>
    /// <param name="nameLength">The length of the name.</param>
    /// <returns>The index of the section.</returns>
    private int AddSection(int nameStart, int nameLength)
    {
        if (_sectionCount == _sections.Length)
            _sections = Grow(_sections, _sectionCount);

        if (_sectionCount >= _sectionBucketCount)
            RehashSections(_sectionBucketCount * 2);

        int hash = Hash(_source.Slice(nameStart, nameLength), out bool isAscii);
        int bucket = hash & (_sectionBucketCount - 1);
        int section = _sectionCount++;
        _sections[section] = new Section
        {
            NameStart = nameStart,
            NameLength = nameLength,
            NameHash = hash,
            NameIsAscii = isAscii,
            First = -1,
            Last = -1,
            BucketNext = _sectionBuckets[bucket],
        };
        _sectionBuckets[bucket] = section;
        return section;
    }

    /// <summary>
    /// Adds an entry to a section, or resolves a duplicate key by the policy, as <see cref="IniNormalizedDocument" />
    /// does.
    /// </summary>
    /// <param name="section">The section the entry belongs to.</param>
    /// <param name="keyStart">The offset of the key.</param>
    /// <param name="keyLength">The length of the key.</param>
    /// <param name="valueStart">The offset of the value.</param>
    /// <param name="valueLength">The length of the value.</param>
    /// <param name="behavior">The duplicate-key policy.</param>
    /// <param name="line">The 1-based line of the entry's key, at which a policy violation is reported.</param>
    /// <param name="offset">The byte offset of the entry's key, at which a policy violation is reported.</param>
    /// <exception cref="IniFormatException">
    /// Thrown when the key is a duplicate and the policy is <see cref="IniDuplicateKeyBehavior.Disallowed" />.
    /// </exception>
    /// <remarks>
    /// A duplicate under <see cref="IniDuplicateKeyBehavior.LastWins" /> keeps its place, at the key's first
    /// appearance, and takes the later value; under <see cref="IniDuplicateKeyBehavior.FirstWins" /> it is passed over.
    /// </remarks>
    private void AddEntry(int section, int keyStart, int keyLength, int valueStart, int valueLength, IniDuplicateKeyBehavior behavior, int line, int offset)
    {
        int hash = Hash(_source.Slice(keyStart, keyLength), out bool isAscii);
        int bucketHash = hash ^ (section * -1640531535);

        for (int entry = _entryBuckets[bucketHash & (_entryBucketCount - 1)]; entry >= 0; entry = _entries[entry].BucketNext)
        {
            ref Entry candidate = ref _entries[entry];
            if (candidate.Section != section || candidate.KeyHash != hash || !TextEquals(candidate.KeyStart, candidate.KeyLength, candidate.KeyIsAscii, keyStart, keyLength, isAscii))
                continue;

            switch (behavior)
            {
                case IniDuplicateKeyBehavior.LastWins:
                    candidate.ValueStart = valueStart;
                    candidate.ValueLength = valueLength;
                    break;

                case IniDuplicateKeyBehavior.FirstWins:
                    break;

                default:
                    string sectionName = section == GlobalSection ? string.Empty : Decode(_sections[section].NameStart, _sections[section].NameLength);
                    throw new IniFormatException(
                        string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Format_Invalid_IniDuplicateKey, sectionName, Decode(keyStart, keyLength)),
                        line,
                        offset);
            }

            return;
        }

        if (_entryCount == _entries.Length)
            _entries = Grow(_entries, _entryCount);

        if (_entryCount >= _entryBucketCount)
            RehashEntries(_entryBucketCount * 2);

        int bucket = bucketHash & (_entryBucketCount - 1);
        int added = _entryCount++;
        _entries[added] = new Entry
        {
            Section = section,
            KeyStart = keyStart,
            KeyLength = keyLength,
            KeyHash = hash,
            KeyIsAscii = isAscii,
            ValueStart = valueStart,
            ValueLength = valueLength,
            Next = -1,
            BucketNext = _entryBuckets[bucket],
        };
        _entryBuckets[bucket] = added;

        ref Section owner = ref _sections[section];
        if (owner.Last >= 0)
            _entries[owner.Last].Next = added;
        else
            owner.First = added;

        owner.Last = added;
    }
}
