// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatHash.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace Bodu.Text.Serialization;

/// <summary>
/// Hashes the short ASCII keys and names of the line formats eight bytes at a time, for the hash tables that find a key
/// without decoding it.
/// </summary>
/// <remarks>
/// The hash is a filter: equal text always hashes alike, and the tables compare the text of every candidate it leaves.
/// It is not stable between processes or versions, and nothing keeps it.
/// </remarks>
internal static class FlatHash
{
    /// <summary>The bits folded into every byte when case is ignored, which make an ASCII capital letter its small letter.</summary>
    private const ulong CaseFold = 0x2020202020202020;

    /// <summary>The multiplier that seeds the hash with the text's length.</summary>
    private const ulong LengthPrime = 0x9E3779B97F4A7C15;

    /// <summary>The multiplier that mixes each eight bytes into the hash.</summary>
    private const ulong MixPrime = 0xBF58476D1CE4E5B9;

    /// <summary>
    /// Hashes ASCII text, optionally ignoring the case of its letters.
    /// </summary>
    /// <param name="ascii">The ASCII text.</param>
    /// <param name="ignoreCase">
    /// Whether two texts that differ only in the case of their ASCII letters hash alike.
    /// </param>
    /// <returns>The hash.</returns>
    /// <remarks>
    /// Ignoring case sets the bit that distinguishes an ASCII small letter from its capital in every byte, which maps
    /// each capital letter to its small letter and so hashes texts that are equal ignoring case alike; it also maps
    /// some other pairs of bytes together, which only makes the tables compare more candidates.
    /// </remarks>
    internal static int Ascii(ReadOnlySpan<byte> ascii, bool ignoreCase)
    {
        ulong fold = ignoreCase ? CaseFold : 0;
        ulong hash = (ulong)ascii.Length * LengthPrime;

        if (ascii.Length >= sizeof(ulong))
        {
            int offset = 0;
            for (; offset + sizeof(ulong) <= ascii.Length; offset += sizeof(ulong))
                hash = Mix(hash, BinaryPrimitives.ReadUInt64LittleEndian(ascii[offset..]) | fold);

            // The last bytes are read with the eight that end the text, overlapping bytes already mixed in.
            if (offset < ascii.Length)
                hash = Mix(hash, BinaryPrimitives.ReadUInt64LittleEndian(ascii[^sizeof(ulong)..]) | fold);
        }
        else
        {
            ulong tail = 0;
            for (int i = 0; i < ascii.Length; i++)
                tail |= (ulong)ascii[i] << (i * 8);

            hash = Mix(hash, tail | (fold >> ((sizeof(ulong) - ascii.Length) * 8)));
        }

        return (int)(hash ^ (hash >> 32));
    }

    /// <summary>
    /// Hashes text, with case, as <see cref="Ascii(ReadOnlySpan{byte}, bool)" /> hashes it, testing as it reads the
    /// text whether every byte is ASCII.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="hash">
    /// When this method returns <see langword="true" />, the hash <see cref="Ascii(ReadOnlySpan{byte}, bool)" /> gives
    /// the text when it does not ignore case; otherwise meaningless.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when every byte of the text is ASCII; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The bytes the hash mixes in are the text's bytes, every one of them at least once, so the high bit of any of
    /// them shows in the union of the words mixed in.
    /// </remarks>
    internal static bool TryAscii(ReadOnlySpan<byte> text, out int hash)
    {
        const ulong HighBits = 0x8080808080808080;
        ulong mixed = (ulong)text.Length * LengthPrime;
        ulong union = 0;

        if (text.Length >= sizeof(ulong))
        {
            int offset = 0;
            for (; offset + sizeof(ulong) <= text.Length; offset += sizeof(ulong))
            {
                ulong word = BinaryPrimitives.ReadUInt64LittleEndian(text[offset..]);
                union |= word;
                mixed = Mix(mixed, word);
            }

            if (offset < text.Length)
            {
                ulong word = BinaryPrimitives.ReadUInt64LittleEndian(text[^sizeof(ulong)..]);
                union |= word;
                mixed = Mix(mixed, word);
            }
        }
        else
        {
            for (int i = 0; i < text.Length; i++)
                union |= (ulong)text[i] << (i * 8);

            mixed = Mix(mixed, union);
        }

        hash = (int)(mixed ^ (mixed >> 32));
        return (union & HighBits) == 0;
    }

    /// <summary>
    /// Mixes eight bytes into a hash.
    /// </summary>
    /// <param name="hash">The hash so far.</param>
    /// <param name="value">The bytes.</param>
    /// <returns>The new hash.</returns>
    private static ulong Mix(ulong hash, ulong value)
    {
        hash = (hash ^ value) * MixPrime;
        return hash ^ (hash >> 31);
    }
}
