// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Holds <see cref="TomlLayout" /> to the exact text each of its options gives, and to documents that read back
/// unchanged whatever the layout.
/// </summary>
[TestClass]
public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Writes a document again in a layout, with its comments.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="layout">The layout, or <see langword="null" /> for the normalized one.</param>
    /// <returns>The text written.</returns>
    private static string Write(string toml, TomlLayout? layout) =>
        Encoding.UTF8.GetString(Write(Encoding.UTF8.GetBytes(toml), layout));

    /// <summary>
    /// Writes a document again in a layout, with its comments.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="layout">The layout, or <see langword="null" /> for the normalized one.</param>
    /// <param name="version">The TOML version of the document.</param>
    /// <returns>The text written.</returns>
    private static byte[] Write(byte[] toml, TomlLayout? layout, TomlSpecVersion version = TomlSpecVersion.V1_0) =>
        TomlNode.Parse(toml, new TomlNodeOptions { PreserveComments = true, SpecVersion = version })!.ToUtf8Bytes(new TomlWriterOptions { Layout = layout });

    /// <summary>
    /// Asserts that a layout gives a document the expected text, and that writing that text again changes nothing, so
    /// that its comments and its values are where a reader looks for them.
    /// </summary>
    /// <param name="row">The document, the layout and the text.</param>
    private static void AssertWrites(LayoutRow row)
    {
        string written = Write(row.Toml, row.Layout);

        Assert.AreEqual(row.Expected, written, row.Name);
        Assert.AreEqual(row.Expected, Write(written, row.Layout), $"{row.Name}: the text is not written back unchanged.");
        Assert.IsTrue(TomlNode.DeepEquals(TomlNode.Parse(Encoding.UTF8.GetBytes(row.Toml)), TomlNode.Parse(Encoding.UTF8.GetBytes(written))), $"{row.Name}: the values differ.");
    }
}
