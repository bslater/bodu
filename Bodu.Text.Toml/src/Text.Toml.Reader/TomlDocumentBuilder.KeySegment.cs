// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilder.KeySegment.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

internal sealed partial class TomlDocumentBuilder
{
    /// <summary>
    /// Represents one segment of a key path as the span of its UTF-8 bytes, in the form a row holds its key.
    /// </summary>
    /// <param name="Start">
    /// The offset at which the segment's bytes begin: in the source, or in the store of escaped keys.
    /// </param>
    /// <param name="Length">
    /// The number of the segment's bytes, packed by <see cref="TomlReaderRow.PackKeyLength(int, bool)" /> to record
    /// whether they lie in the store of escaped keys.
    /// </param>
    private readonly record struct KeySegment(int Start, int Length);
}
