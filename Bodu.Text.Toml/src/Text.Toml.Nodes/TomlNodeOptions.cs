// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeOptions.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Defines the customizations applied to a mutable TOML node tree.
/// </summary>
/// <remarks>
/// The options govern in-memory behavior only; they do not affect serialization, which always emits normalized TOML
/// with table members in insertion order regardless of the configured comparison.
/// </remarks>
public struct TomlNodeOptions
{
    /// <summary>
    /// Gets or sets the version of the TOML specification a parse enforces.
    /// </summary>
    /// <value>The specification version; the default is <see cref="TomlSpecVersion.V1_0" />.</value>
    /// <remarks>
    /// The option affects <see cref="TomlNode.Parse(ReadOnlySpan{byte}, TomlNodeOptions)" /> alone. What a node writes
    /// is valid under every version.
    /// </remarks>
    public TomlSpecVersion SpecVersion { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="TomlObject" /> property-name lookups ignore case.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when property-name lookups ignore case; otherwise <see langword="false" />.
    /// </value>
    /// <remarks>
    /// TOML keys are case-sensitive, so a valid document can hold two keys in one table that differ only in case, such
    /// as <c>a</c> and <c>A</c>. A table that ignores case cannot hold both, so
    /// <see cref="TomlNode.Parse(ReadOnlySpan{byte}, TomlNodeOptions)" /> throws <see cref="TomlFormatException" />,
    /// positioned where the second of the two keys starts, rather than keep only one of their values.
    /// </remarks>
    public bool PropertyNameCaseInsensitive { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a parse keeps the document's comments with the nodes they belong to.
    /// </summary>
    /// <value>
    /// <see langword="true" /> to keep comments; otherwise <see langword="false" />, the default, to drop them.
    /// </value>
    /// <remarks>
    /// <para>
    /// A comment at the end of a line becomes the <see cref="TomlNode.InlineComment" /> of the value or table on the
    /// line. Comments on lines of their own become the <see cref="TomlNode.LeadingComments" /> of what follows them, or
    /// the <see cref="TomlObject.TrailingComments" /> of the table or the <see cref="TomlArray.TrailingComments" /> of
    /// the array that ends after them.
    /// </para>
    /// <para>
    /// A blank line decides between two sections. Comments directly below a section's last line, with a blank line
    /// after them, are at the end of its table, as a setting that is commented out is. Comments with a blank line on
    /// both sides are at the end of the array of tables, or of the table that has sub-tables, whose last section they
    /// follow. Any others belong to the next header's table, and so do all of them when that table is inside the one
    /// before it. Comments at the top of the document with a blank line after them are the root table's own.
    /// </para>
    /// <para>
    /// The option affects <see cref="TomlNode.Parse(ReadOnlySpan{byte}, TomlNodeOptions)" /> alone. A node writes the
    /// comments it has whichever options it was created with.
    /// </para>
    /// </remarks>
    public bool PreserveComments { get; set; }
}
