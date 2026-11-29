// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.BlockLine.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// A line of a block scalar: whether it is blank, where it lies in the source, and how many spaces indent it.
    /// </summary>
    private readonly struct BlockLine
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BlockLine" /> struct.
        /// </summary>
        /// <param name="blank">Whether the line holds nothing but spaces.</param>
        /// <param name="start">The byte offset at which the line begins.</param>
        /// <param name="end">The byte offset of the line break that ends the line, or the source length.</param>
        /// <param name="spaces">The number of spaces that begin the line.</param>
        public BlockLine(bool blank, int start, int end, int spaces)
        {
            Blank = blank;
            Start = start;
            End = end;
            Spaces = spaces;
        }

        /// <summary>
        /// Gets a value indicating whether the line holds nothing but spaces.
        /// </summary>
        /// <value><see langword="true" /> for a blank line.</value>
        public bool Blank { get; }

        /// <summary>
        /// Gets the byte offset at which the line begins.
        /// </summary>
        /// <value>The line's start.</value>
        public int Start { get; }

        /// <summary>
        /// Gets the byte offset of the line break that ends the line, or the source length.
        /// </summary>
        /// <value>The line's end.</value>
        public int End { get; }

        /// <summary>
        /// Gets the number of spaces that begin the line.
        /// </summary>
        /// <value>The line's leading-space count.</value>
        public int Spaces { get; }
    }
}
