// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTable.Section.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Ini.Reader;

internal ref partial struct IniEntryTable
{
    /// <summary>
    /// Holds one normalized section: its name as a range of the source, from the header it first appeared under, and
    /// the first and last of its entries, linked to the next section in its hash bucket.
    /// </summary>
    private struct Section
    {
        /// <summary>The offset of the name; unused for the global section.</summary>
        internal int NameStart;

        /// <summary>The length of the name.</summary>
        internal int NameLength;

        /// <summary>The hash of the name's decoded text.</summary>
        internal int NameHash;

        /// <summary>Whether the name is ASCII.</summary>
        internal bool NameIsAscii;

        /// <summary>The index of the section's first entry, or <c>-1</c>.</summary>
        internal int First;

        /// <summary>The index of the section's last entry, or <c>-1</c>.</summary>
        internal int Last;

        /// <summary>The index of the next section in the section's hash bucket, or <c>-1</c>.</summary>
        internal int BucketNext;
    }
}
