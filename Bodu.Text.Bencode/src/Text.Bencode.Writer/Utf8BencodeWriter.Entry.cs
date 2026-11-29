// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.Entry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    /// <summary>
    /// A completed entry of a dictionary sorted on close: the range its key and encoded value occupy in the writer's
    /// dictionary buffer, and where its key's bytes lie within that range.
    /// </summary>
    internal readonly struct Entry
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Entry" /> struct.
        /// </summary>
        /// <param name="start">The offset where the entry begins, at its key's length prefix.</param>
        /// <param name="keyContent">The offset of the key's bytes, after its length prefix.</param>
        /// <param name="keyLength">The key's byte length.</param>
        /// <param name="end">The offset just after the entry's value.</param>
        internal Entry(int start, int keyContent, int keyLength, int end)
        {
            Start = start;
            KeyContent = keyContent;
            KeyLength = keyLength;
            End = end;
        }

        /// <summary>
        /// Gets the offset where the entry begins, at its key's length prefix.
        /// </summary>
        /// <value>The entry's start offset.</value>
        internal int Start { get; }

        /// <summary>
        /// Gets the offset of the key's bytes, after its length prefix.
        /// </summary>
        /// <value>The key's content offset.</value>
        internal int KeyContent { get; }

        /// <summary>
        /// Gets the key's byte length.
        /// </summary>
        /// <value>The key's length.</value>
        internal int KeyLength { get; }

        /// <summary>
        /// Gets the offset just after the entry's value.
        /// </summary>
        /// <value>The entry's end offset.</value>
        internal int End { get; }
    }
}
