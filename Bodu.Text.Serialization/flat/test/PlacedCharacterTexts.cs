// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PlacedCharacterTexts.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides texts that place each character of interest at the start, near the start, in the middle, near the end and
/// at the end of plain text, at each length either side of the widths the vectorized searches work in.
/// </summary>
internal static class PlacedCharacterTexts
{
    /// <summary>The plain text the characters are placed in, repeated to each length: printable ASCII with a space and an apostrophe inside, neither of which is the first or the last character of any of the texts.</summary>
    private const string Plain = "Abc- 12x.'_z/Q:y9";

    /// <summary>The lengths of the texts: one to three, and each side of 8, 16, 32 and 64 characters.</summary>
    private static readonly int[] s_lengths = [1, 2, 3, 7, 8, 9, 15, 16, 17, 31, 32, 33, 63, 64, 65];

    /// <summary>The characters beyond ASCII that are placed: white space, letters, a lone surrogate of each kind, the byte order mark and the last character.</summary>
    private static readonly char[] s_beyondAscii =
        [(char)0x85, (char)0xA0, (char)0xE9, (char)0xFF, (char)0x100, (char)0x2028, (char)0xD800, (char)0xDC00, (char)0xFEFF, (char)0xFFFF];

    /// <summary>
    /// Creates the texts: the empty text and, for each length and position, the plain text of that length with each
    /// character from U+0000 to U+0080, and each of <see cref="s_beyondAscii" />, at that position.
    /// </summary>
    /// <returns>The texts.</returns>
    internal static List<string> Create()
    {
        var texts = new List<string> { string.Empty };
        foreach (int length in s_lengths)
        {
            char[] chars = new char[length];
            foreach (int position in new SortedSet<int> { 0, 1, length / 2, length - 2, length - 1 })
            {
                if (position < 0 || position >= length)
                    continue;

                for (int c = 0; c <= 0x80; c++)
                    texts.Add(Place(chars, position, (char)c));

                foreach (char c in s_beyondAscii)
                    texts.Add(Place(chars, position, c));
            }
        }

        return texts;
    }

    /// <summary>
    /// Fills a buffer with the plain text and places one character in it.
    /// </summary>
    /// <param name="chars">The buffer, whose length is the text's.</param>
    /// <param name="position">The position of the character.</param>
    /// <param name="c">The character.</param>
    /// <returns>The text.</returns>
    private static string Place(char[] chars, int position, char c)
    {
        for (int i = 0; i < chars.Length; i++)
            chars[i] = Plain[i % Plain.Length];

        chars[position] = c;
        return new string(chars);
    }
}
