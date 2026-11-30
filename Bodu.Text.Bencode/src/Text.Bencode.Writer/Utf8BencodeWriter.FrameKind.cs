// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.FrameKind.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    /// <summary>
    /// Identifies the kind of an open container, and for a dictionary how its entries reach canonical key order.
    /// </summary>
    internal enum FrameKind : byte
    {
        /// <summary>
        /// A list, whose content needs no reordering.
        /// </summary>
        List,

        /// <summary>
        /// A dictionary whose entries are recorded as they are written and sorted when it closes.
        /// </summary>
        Dictionary,

        /// <summary>
        /// A dictionary whose writer supplies its keys in ascending bytewise order, so its entries are written straight
        /// through; each key is checked against the one before it.
        /// </summary>
        PresortedDictionary,

        /// <summary>
        /// A dictionary whose writer supplies the distinct keys of a type's members, or some of them, in the strictly
        /// ascending bytewise order the type's write plan sorted them in, so its entries are written straight through
        /// and no key needs checking against the one before it.
        /// </summary>
        KeyOrderedDictionary,
    }
}
