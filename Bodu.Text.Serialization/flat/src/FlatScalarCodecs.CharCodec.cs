// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.CharCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts a <see cref="char" />: it parses from text of exactly one character, as
    /// <see cref="Convert.ToChar(string, IFormatProvider?)" /> does, and is written as that character, as a string, so
    /// that each writer quotes or checks it as it does any other text.
    /// </summary>
    private sealed class CharCodec : FlatScalarCodec<char>
    {
        /// <summary>The string of each ASCII character, so that writing one allocates nothing.</summary>
        private static readonly string[] s_ascii = CreateAsciiStrings();

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out char value)
        {
            if (text.Length == 1)
            {
                value = text[0];
                return true;
            }

            value = default;
            return false;
        }

        /// <inheritdoc />
        internal override FlatFormatResult Format(char value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            bytesWritten = 0;
            text = value < s_ascii.Length ? s_ascii[value] : value.ToString();
            return FlatFormatResult.String;
        }

        /// <summary>
        /// Creates the string of each ASCII character.
        /// </summary>
        /// <returns>The strings, indexed by character.</returns>
        private static string[] CreateAsciiStrings()
        {
            string[] strings = new string[128];
            for (int i = 0; i < strings.Length; i++)
                strings[i] = ((char)i).ToString();

            return strings;
        }
    }
}
