// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatNameLookup.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Serialization;

/// <summary>
/// Finds the members of a type whose names a key's UTF-8 bytes decode to, ordinally or ignoring case, without decoding
/// an ASCII key.
/// </summary>
/// <remarks>
/// <para>
/// A member matches a key exactly when <see cref="string.Equals(string?, string?, StringComparison)" /> finds the key,
/// decoded as <see cref="Encoding.UTF8" /> decodes it, equal to the member's name under
/// <see cref="StringComparison.Ordinal" /> or <see cref="StringComparison.OrdinalIgnoreCase" />. An ASCII key is
/// matched on its bytes, against a hash of the ASCII names, since ASCII text decodes to itself and two ASCII strings
/// are equal ignoring case exactly when they are equal ignoring the case of their ASCII letters; any other key, and the
/// names that are not ASCII, are compared decoded.
/// </para>
/// <para>
/// A lookup is immutable once built, so <see cref="FlatMemberCache" /> shares one between calls and threads.
/// </para>
/// </remarks>
internal sealed class FlatNameLookup
{
    /// <summary>The longest key decoded onto the stack; a longer key is decoded into a rented buffer.</summary>
    private const int StackDecodeLength = 128;

    /// <summary>The members, in their mapped order.</summary>
    private readonly FlatMemberDescriptor[] _members;

    /// <summary>Whether names are compared ignoring case.</summary>
    private readonly bool _ignoreCase;

    /// <summary>For each bucket, one more than the index of the first member with an ASCII name whose hash falls in it, or zero.</summary>
    private readonly int[] _buckets;

    /// <summary>For each member, one more than the index of the next member with an ASCII name in its bucket, or zero.</summary>
    private readonly int[] _next;

    /// <summary>For each member with an ASCII name, the hash of the name, with its letters folded when ignoring case.</summary>
    private readonly int[] _hashes;

    /// <summary>The indexes of the members whose names are not ASCII.</summary>
    private readonly int[] _otherNames;

    /// <summary>For each member, whether its name is ASCII and no other member's name matches a key it matches.</summary>
    private readonly bool[] _alone;

    /// <summary>
    /// Initializes a new instance of the <see cref="FlatNameLookup" /> class over the members of a type.
    /// </summary>
    /// <param name="members">The members, in their mapped order.</param>
    /// <param name="ignoreCase">Whether names are compared ignoring case.</param>
    internal FlatNameLookup(FlatMemberDescriptor[] members, bool ignoreCase)
    {
        _members = members;
        _ignoreCase = ignoreCase;

        int size = 4;
        while (size < members.Length * 2)
            size <<= 1;

        _buckets = new int[size];
        _next = new int[members.Length];
        _hashes = new int[members.Length];
        _alone = new bool[members.Length];

        var otherNames = new List<int>();
        for (int i = members.Length - 1; i >= 0; i--)
        {
            if (!members[i].IsAsciiName)
            {
                otherNames.Insert(0, i);
                continue;
            }

            int hash = FlatHash.Ascii(members[i].NameUtf8, ignoreCase);
            int bucket = hash & (size - 1);
            _hashes[i] = hash;
            _next[i] = _buckets[bucket];
            _buckets[bucket] = i + 1;
        }

        _otherNames = [.. otherNames];

        // Names are distinct ordinally, so only a comparison that ignores case can match one key to two ASCII names, and
        // only a name that is not ASCII is checked beside the hash of the ASCII names.
        for (int i = 0; i < members.Length; i++)
        {
            if (!members[i].IsAsciiName)
                continue;

            bool alone = !ignoreCase || _otherNames.Length == 0;
            for (int j = 0; ignoreCase && alone && j < members.Length; j++)
            {
                if (j != i && members[j].IsAsciiName && Ascii.EqualsIgnoreCase(members[i].NameUtf8, members[j].NameUtf8))
                    alone = false;
            }

            _alone[i] = alone;
        }
    }

    /// <summary>
    /// Gets the number of members, the most a key can match.
    /// </summary>
    /// <value>The number of members.</value>
    internal int Count => _members.Length;

    /// <summary>
    /// Finds the members whose names a key decodes to.
    /// </summary>
    /// <param name="key">The key's UTF-8 bytes.</param>
    /// <param name="hint">
    /// The index of the member the key most likely names, such as the member after the one the previous key named,
    /// which is tried first; any other value is ignored.
    /// </param>
    /// <param name="matches">
    /// The buffer that receives the indexes of the members found, at least <see cref="Count" /> long.
    /// </param>
    /// <returns>The number of members found; zero when the key names none.</returns>
    internal int Match(ReadOnlySpan<byte> key, int hint, Span<int> matches) =>
        Match(key, Ascii.IsValid(key), hint, matches);

    /// <summary>
    /// Finds the members whose names a key decodes to, for a key the caller has already found to be ASCII or not.
    /// </summary>
    /// <param name="key">The key's UTF-8 bytes.</param>
    /// <param name="isAscii">Whether every byte of <paramref name="key" /> is ASCII.</param>
    /// <param name="hint">
    /// The index of the member the key most likely names, such as the member after the one the previous key named,
    /// which is tried first; any other value is ignored.
    /// </param>
    /// <param name="matches">
    /// The buffer that receives the indexes of the members found, at least <see cref="Count" /> long.
    /// </param>
    /// <returns>The number of members found; zero when the key names none.</returns>
    internal int Match(ReadOnlySpan<byte> key, bool isAscii, int hint, Span<int> matches)
    {
        // Only a name that is not ASCII decodes to text with a character beyond ASCII, so ignoring case alone could match
        // such a key to an ASCII name, through a character whose case folds to ASCII.
        if (!isAscii)
            return MatchDecoded(key, matches, 0, includeAsciiNames: _ignoreCase);

        if ((uint)hint < (uint)_members.Length && _alone[hint] && NameEquals(_members[hint].NameUtf8, key))
        {
            matches[0] = hint;
            return 1;
        }

        int count = 0;
        int hash = FlatHash.Ascii(key, _ignoreCase);
        for (int i = _buckets[hash & (_buckets.Length - 1)] - 1; i >= 0; i = _next[i] - 1)
        {
            if (_hashes[i] == hash && NameEquals(_members[i].NameUtf8, key))
                matches[count++] = i;
        }

        if (_ignoreCase && _otherNames.Length > 0)
            count = MatchDecoded(key, matches, count, includeAsciiNames: false);

        return count;
    }

    /// <summary>
    /// Determines whether an ASCII key equals an ASCII name under the lookup's comparison.
    /// </summary>
    /// <param name="name">The name's ASCII bytes.</param>
    /// <param name="key">The key's ASCII bytes.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    private bool NameEquals(byte[] name, ReadOnlySpan<byte> key) =>
        _ignoreCase ? Ascii.EqualsIgnoreCase(key, name) : key.SequenceEqual(name);

    /// <summary>
    /// Decodes a key and compares it with the names that are not ASCII and, when asked, the ASCII names too, adding
    /// each member it equals.
    /// </summary>
    /// <param name="key">The key's UTF-8 bytes.</param>
    /// <param name="matches">The buffer that receives the indexes of the members found.</param>
    /// <param name="count">The number of members already in <paramref name="matches" />.</param>
    /// <param name="includeAsciiNames">Whether the ASCII names are compared too.</param>
    /// <returns>The number of members in <paramref name="matches" />.</returns>
    private int MatchDecoded(ReadOnlySpan<byte> key, Span<int> matches, int count, bool includeAsciiNames)
    {
        // UTF-8 never decodes to more UTF-16 code units than it has bytes.
        char[]? rented = null;
        Span<char> chars = key.Length <= StackDecodeLength
            ? stackalloc char[StackDecodeLength]
            : (rented = ArrayPool<char>.Shared.Rent(key.Length));

        ReadOnlySpan<char> decoded = chars[..Encoding.UTF8.GetChars(key, chars)];
        StringComparison comparison = _ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        foreach (int i in _otherNames)
        {
            if (decoded.Equals(_members[i].Name, comparison))
                matches[count++] = i;
        }

        if (includeAsciiNames)
        {
            for (int i = 0; i < _members.Length; i++)
            {
                if (_members[i].IsAsciiName && decoded.Equals(_members[i].Name, comparison))
                    matches[count++] = i;
            }
        }

        if (rented is not null)
            ArrayPool<char>.Shared.Return(rented);

        return count;
    }
}
