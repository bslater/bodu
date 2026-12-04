// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.DocumentBuild.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Builds a TOML document by invoking the delegate against a writer, passed by reference so the caller can drive the
    /// <see langword="ref struct" /> writer.
    /// </summary>
    /// <param name="writer">The writer to drive.</param>
    public delegate void DocumentBuild(ref Utf8TomlWriter writer);
}
