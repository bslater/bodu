// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTable.Storage.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Ini.Reader;

internal ref partial struct IniEntryTable
{
    /// <summary>
    /// Holds the storage a table leaves for the next table its thread creates, so that the thread keeps one slot rather
    /// than one per array.
    /// </summary>
    /// <remarks>
    /// An array is <see langword="null" /> when the table that left the storage had grown it beyond what a thread
    /// keeps, and the next table then makes its own, as it does on a thread that has kept nothing.
    /// </remarks>
    private sealed class Storage
    {
        /// <summary>
        /// Gets or sets the entry storage, or <see langword="null" />.
        /// </summary>
        internal Entry[]? Entries { get; set; }

        /// <summary>
        /// Gets or sets the section storage, or <see langword="null" />.
        /// </summary>
        internal Section[]? Sections { get; set; }

        /// <summary>
        /// Gets or sets the entry buckets, or <see langword="null" />.
        /// </summary>
        internal int[]? EntryBuckets { get; set; }

        /// <summary>
        /// Gets or sets the section buckets, or <see langword="null" />.
        /// </summary>
        internal int[]? SectionBuckets { get; set; }
    }
}
