// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReader.EnclosingChildren.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Text.Yaml.Reader;

public ref partial struct Utf8YamlReader
{
    /// <summary>
    /// Holds the current child of each open container beneath the innermost one, by depth, inline in the reader, so
    /// that a copy of the reader holds its own and reads on independently.
    /// </summary>
    /// <remarks>
    /// The buffer covers every depth the parser lets a document nest to; only aliases nest the walk deeper, and the
    /// children of those depths are kept in a list of <see cref="EnclosingChildNode" /> instead.
    /// </remarks>
    [InlineArray(InlineEnclosingDepth)]
    private struct EnclosingChildren
    {
        /// <summary>The row of the outermost container's current child; the <see cref="InlineArrayAttribute" /> expands it to one entry for each depth.</summary>
        private int _child0;
    }
}
