// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTable.Entry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Ini.Reader;

internal ref partial struct IniEntryTable
{
    /// <summary>
    /// Holds one normalized <c>key=value</c> entry as ranges of the source, linked to the next entry of its section and
    /// to the next entry in its hash bucket.
    /// </summary>
    private struct Entry
    {
        /// <summary>The index of the section the entry belongs to.</summary>
        internal int Section;

        /// <summary>The offset of the key, from the key's first appearance in the section.</summary>
        internal int KeyStart;

        /// <summary>The length of the key.</summary>
        internal int KeyLength;

        /// <summary>The hash of the key's decoded text.</summary>
        internal int KeyHash;

        /// <summary>Whether the key is ASCII.</summary>
        internal bool KeyIsAscii;

        /// <summary>The offset of the value the duplicate-key policy kept.</summary>
        internal int ValueStart;

        /// <summary>The length of the value.</summary>
        internal int ValueLength;

        /// <summary>The index of the next entry of the section, or <c>-1</c>.</summary>
        internal int Next;

        /// <summary>The index of the next entry in the entry's hash bucket, or <c>-1</c>.</summary>
        internal int BucketNext;
    }
}
