// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlArrayWriterNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Represents an array buffered in the <see cref="Utf8TomlWriter" /> value tree, holding its elements in the order they
/// were written.
/// </summary>
/// <remarks>
/// An array whose every element is a table is rendered as a sequence of <c>[[header]]</c> blocks when it is a table
/// member, unless it or one of the tables was written as an inline one; any other array - including a mixed or scalar
/// array, or a table-valued array nested inside an array - is rendered inline as <c>[ … ]</c>.
/// </remarks>
internal sealed class TomlArrayWriterNode
    : TomlWriterNode
{
    /// <summary>The elements of the array, in insertion order.</summary>
    private readonly List<TomlWriterNode> _items = [];

    /// <summary>
    /// Gets the elements of the array, in insertion order.
    /// </summary>
    /// <value>
    /// The ordered elements, as the list itself, so that the canonical writer's enumeration of them uses the list's
    /// struct enumerator rather than boxing one per array.
    /// </value>
    internal List<TomlWriterNode> Items => _items;

    /// <summary>
    /// Gets or sets a value indicating whether a comment was written inside the array, other than inside an array it
    /// holds, so that the array takes a line per element when it is rendered inline.
    /// </summary>
    /// <value><see langword="true" /> when the array holds a comment; otherwise, <see langword="false" />.</value>
    internal bool IsCommented { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the array is rendered inline even when its every element is a table.
    /// </summary>
    /// <value><see langword="true" /> when it is; otherwise, <see langword="false" />.</value>
    internal bool IsInline { get; set; }

    /// <summary>
    /// Adds an element to the array.
    /// </summary>
    /// <param name="value">The buffered value node.</param>
    internal void Add(TomlWriterNode value) => _items.Add(value);
}
