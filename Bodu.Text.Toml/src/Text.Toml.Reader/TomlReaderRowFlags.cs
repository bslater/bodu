// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlReaderRowFlags.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Structural classifications a <see cref="TomlDocumentBuilder" /> records on a table or array row while parsing, used
/// to enforce TOML's table, dotted-key, inline-table, and array-of-tables rules. These flags are meaningful only during
/// the build, except <see cref="Indexed" />, which tells the document that inherits the build's key index which tables
/// it covers, and <see cref="Commented" />; consumers of the finished row store ignore the rest.
/// </summary>
[Flags]
internal enum TomlReaderRowFlags
    : byte
{
    /// <summary>
    /// No structural classification.
    /// </summary>
    None = 0,

    /// <summary>
    /// The table was explicitly defined by a <c>[table]</c> header.
    /// </summary>
    HeaderDefined = 1,

    /// <summary>
    /// The table was created as an intermediate of a dotted key.
    /// </summary>
    Dotted = 2,

    /// <summary>
    /// The table is an inline table, closed to further extension once defined.
    /// </summary>
    Inline = 4,

    /// <summary>
    /// The table is an implicit super-table created by a header path, which a later header may promote.
    /// </summary>
    ImplicitSuper = 8,

    /// <summary>
    /// The array was created by an array-of-tables header and may have further elements appended.
    /// </summary>
    TableArray = 16,

    /// <summary>
    /// The table has grown large enough that its keys are found through the hashed key index rather than by walking its
    /// children; unlike the other flags, it is read after the build, by the document that inherits the index.
    /// </summary>
    Indexed = 32,

    /// <summary>
    /// A comment belongs to the row's value; read after a build that records comments, by the document model, which
    /// keeps the node it builds from the row until the node has its comments.
    /// </summary>
    Commented = 64,
}
