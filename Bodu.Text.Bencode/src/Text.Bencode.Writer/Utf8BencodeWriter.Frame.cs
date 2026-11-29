// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.Frame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    /// <summary>
    /// Records an open container. A dictionary's bytes occupy the tail of the writer's dictionary buffer from just
    /// after its <c>d</c>, each key written with its length prefix, so the bytes are already in their final form when
    /// the keys arrive in order.
    /// </summary>
    internal struct Frame
    {
        /// <summary>
        /// Gets or sets the kind of the container.
        /// </summary>
        /// <value>The container kind.</value>
        internal FrameKind Kind { get; set; }

        /// <summary>
        /// Gets or sets the offset in the dictionary buffer just after the dictionary's <c>d</c>, where its first entry
        /// begins.
        /// </summary>
        /// <value>The offset of the dictionary's content.</value>
        internal int ContentStart { get; set; }

        /// <summary>
        /// Gets or sets the index of the dictionary's first recorded entry, which a dictionary sorted on close records.
        /// </summary>
        /// <value>The index of the first entry.</value>
        internal int EntryBase { get; set; }

        /// <summary>
        /// Gets or sets the offset where the key awaiting its value begins, its length prefix included, or <c>-1</c>
        /// when no key is pending.
        /// </summary>
        /// <value>The offset of the pending key, or <c>-1</c>.</value>
        internal int PendingKeyStart { get; set; }

        /// <summary>
        /// Gets or sets the offset of the pending key's bytes, after its length prefix.
        /// </summary>
        /// <value>The offset of the pending key's content.</value>
        internal int PendingKeyContent { get; set; }

        /// <summary>
        /// Gets or sets the pending key's byte length.
        /// </summary>
        /// <value>The pending key's length.</value>
        internal int PendingKeyLength { get; set; }

        /// <summary>
        /// Gets or sets the offset of the content of the key written last, against which a presorted dictionary checks
        /// the next one, or <c>-1</c> before its first key.
        /// </summary>
        /// <value>The offset of the last key's content, or <c>-1</c>.</value>
        internal int LastKeyContent { get; set; }

        /// <summary>
        /// Gets or sets the byte length of the key written last.
        /// </summary>
        /// <value>The last key's length.</value>
        internal int LastKeyLength { get; set; }

        /// <summary>
        /// Gets or sets the offset of the content of the first key a presorted dictionary received twice, reported when
        /// it closes, or <c>-1</c> while its keys are distinct.
        /// </summary>
        /// <value>The offset of the first repeated key's content, or <c>-1</c>.</value>
        internal int DuplicateKeyContent { get; set; }

        /// <summary>
        /// Gets or sets the byte length of the first repeated key.
        /// </summary>
        /// <value>The first repeated key's length.</value>
        internal int DuplicateKeyLength { get; set; }

        /// <summary>
        /// Gets a value indicating whether the container is a dictionary of either kind.
        /// </summary>
        /// <value><see langword="true" /> for a dictionary; <see langword="false" /> for a list.</value>
        internal readonly bool IsDictionary => Kind != FrameKind.List;

        /// <summary>
        /// Gets a value indicating whether a key has been written and is awaiting its value.
        /// </summary>
        /// <value><see langword="true" /> when a key is pending.</value>
        internal readonly bool HasPendingKey => PendingKeyStart >= 0;
    }
}
