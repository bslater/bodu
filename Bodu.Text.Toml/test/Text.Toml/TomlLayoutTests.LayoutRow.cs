// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.LayoutRow.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Represents a document and the text a layout gives it.
    /// </summary>
    /// <param name="Name">The name of the row.</param>
    /// <param name="Layout">The layout.</param>
    /// <param name="Toml">The document.</param>
    /// <param name="Expected">The text the layout gives it.</param>
    public sealed record LayoutRow(string Name, TomlLayout Layout, string Toml, string Expected)
        : IKat
    {
        /// <inheritdoc />
        public override string ToString() =>
            Name;
    }
}
