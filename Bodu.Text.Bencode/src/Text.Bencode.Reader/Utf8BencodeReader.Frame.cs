// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReader.Frame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Reader;

public ref partial struct Utf8BencodeReader
{
    /// <summary>
    /// Tracks the state of an open container during a read: one small value per nesting level, held in the reader's
    /// <see cref="FrameStack" /> and updated in place there.
    /// </summary>
    /// <remarks>
    /// The frame holds no reference, so pushing and popping one copies a few bytes and leaves the collector nothing to
    /// trace or clear. The keys a dictionary has read, which a read that permits unsorted keys but not duplicates must
    /// remember, are kept in the stack's <see cref="SeenKeySet" /> for the frame's depth instead.
    /// </remarks>
    private struct Frame
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Frame" /> struct.
        /// </summary>
        /// <param name="isDict">Whether the container is a dictionary.</param>
        internal Frame(bool isDict)
        {
            IsDict = isDict;
            ExpectKey = isDict;
            PreviousKeyStart = -1;
        }

        /// <summary>
        /// Gets or sets a value indicating whether the next token in a dictionary is a key.
        /// </summary>
        /// <value><see langword="true" /> when a key is expected.</value>
        internal bool ExpectKey { get; set; }

        /// <summary>
        /// Gets a value indicating whether the container is a dictionary.
        /// </summary>
        /// <value><see langword="true" /> for a dictionary; otherwise <see langword="false" />.</value>
        internal bool IsDict { get; }

        /// <summary>
        /// Gets or sets the length of the most recently read dictionary key.
        /// </summary>
        /// <value>The previous key's length.</value>
        internal int PreviousKeyLength { get; set; }

        /// <summary>
        /// Gets or sets the start offset of the most recently read dictionary key, or <c>-1</c> when none has been
        /// read.
        /// </summary>
        /// <value>The previous key's start offset.</value>
        internal int PreviousKeyStart { get; set; }
    }
}
