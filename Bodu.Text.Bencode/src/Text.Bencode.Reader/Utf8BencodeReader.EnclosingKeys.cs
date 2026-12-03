// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReader.EnclosingKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Text.Bencode.Reader;

public ref partial struct Utf8BencodeReader
{
    /// <summary>
    /// Holds the most recent key of each open container beneath the innermost one, by depth, inline in the reader, so
    /// that a copy of the reader holds its own and reads on independently.
    /// </summary>
    /// <remarks>
    /// A dictionary's entry is its key again when the container inside it ends, so that its next key compares with it;
    /// a list reads no key, so its entry holds the <c>-1</c> every container starts with. The innermost container's key
    /// is kept in the reader's own fields, since every key it reads compares with it.
    /// </remarks>
    [InlineArray(BencodeLimits.AbsoluteMaxDepth - 1)]
    private struct EnclosingKeys
    {
        /// <summary>The start offset and length of the outermost container's most recent key; the <see cref="InlineArrayAttribute" /> expands it to one entry for each depth but the deepest.</summary>
        private (int Start, int Length) _key0;
    }
}
