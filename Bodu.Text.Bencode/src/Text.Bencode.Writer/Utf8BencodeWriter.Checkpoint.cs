// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.Checkpoint.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    /// <summary>
    /// Captures the writer's position before a value, so that a value written in an order that turned out to be unsafe
    /// can be withdrawn and written again.
    /// </summary>
    /// <remarks>
    /// Everything a value adds lies above the captured position: the frames it opens, the bytes and entries it appends
    /// to the dictionary buffer, and the completion it records in the container that holds it. Restoring the depths,
    /// the buffer's length, the entry count, the root flag, and the holding container's frame therefore withdraws the
    /// value entirely. A value is withdrawn only before any of its bytes reach the destination: the outermost
    /// dictionary passes its bytes on only when it closes, which completes the value.
    /// </remarks>
    internal readonly struct Checkpoint
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Checkpoint" /> struct.
        /// </summary>
        /// <param name="depth">The number of open containers.</param>
        /// <param name="dictionaryDepth">The number of open dictionaries.</param>
        /// <param name="position">The length of the dictionary buffer.</param>
        /// <param name="entryCount">The number of recorded entries.</param>
        /// <param name="hasRootValue">Whether a root value had begun.</param>
        /// <param name="top">The frame of the innermost open container, or the default frame at the root.</param>
        internal Checkpoint(int depth, int dictionaryDepth, int position, int entryCount, bool hasRootValue, Frame top)
        {
            Depth = depth;
            DictionaryDepth = dictionaryDepth;
            Position = position;
            EntryCount = entryCount;
            HasRootValue = hasRootValue;
            Top = top;
        }

        /// <summary>
        /// Gets the number of open containers.
        /// </summary>
        /// <value>The container depth.</value>
        internal int Depth { get; }

        /// <summary>
        /// Gets the number of open dictionaries.
        /// </summary>
        /// <value>The dictionary depth.</value>
        internal int DictionaryDepth { get; }

        /// <summary>
        /// Gets the length of the dictionary buffer.
        /// </summary>
        /// <value>The buffer length.</value>
        internal int Position { get; }

        /// <summary>
        /// Gets the number of recorded entries.
        /// </summary>
        /// <value>The entry count.</value>
        internal int EntryCount { get; }

        /// <summary>
        /// Gets a value indicating whether a root value had begun.
        /// </summary>
        /// <value><see langword="true" /> when a root value had begun.</value>
        internal bool HasRootValue { get; }

        /// <summary>
        /// Gets the frame of the innermost open container, or the default frame at the root.
        /// </summary>
        /// <value>The innermost frame.</value>
        internal Frame Top { get; }
    }
}
