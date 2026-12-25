// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentOptions.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Document;

/// <summary>
/// Defines the customizations applied when parsing a <see cref="TomlDocument" />.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SpecVersion" /> selects the grammar the parser enforces. The default, <see cref="TomlSpecVersion.V1_0" />
/// , is the most widely deployed released specification; <see cref="TomlSpecVersion.V1_1" /> additionally accepts the
/// TOML v1.1.0 grammar features.
/// </para>
/// <para>
/// <see cref="MaxDepth" /> bounds the nesting of tables and arrays the parser will materialize, guarding against
/// stack-exhausting input. A value of <c>0</c> selects the default of 64, and a larger value is clamped to the hard
/// ceiling of 64; a document that nests deeper than the effective limit throws <see cref="TomlFormatException" />
/// rather than risking a <see cref="StackOverflowException" />.
/// </para>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// using TomlDocument document = TomlDocument.Parse("value = 1"u8, new TomlDocumentOptions
/// {
///     SpecVersion = TomlSpecVersion.V1_0,   // reject TOML 1.1-only syntax
///     MaxDepth = 32,
/// });
///]]>
/// </code>
/// </example>
/// </remarks>
public struct TomlDocumentOptions
{
    /// <summary>
    /// Gets or sets the version of the TOML specification the parser enforces.
    /// </summary>
    /// <value>The specification version applied during parsing.</value>
    public TomlSpecVersion SpecVersion { get; set; }

    /// <summary>
    /// Gets or sets the maximum nesting depth of tables and arrays the parser will accept.
    /// </summary>
    /// <value>
    /// The maximum nesting depth; <c>0</c> selects the default of 64, which is also the hard ceiling a larger value is
    /// clamped to.
    /// </value>
    /// <remarks>
    /// The levels are counted from the root of the document, whatever creates each one: a table named by a header or by
    /// a dotted key, an inline table, or an array. An element of an array of tables lies two levels below the table
    /// that holds the array.
    /// </remarks>
    public int MaxDepth { get; set; }
}
