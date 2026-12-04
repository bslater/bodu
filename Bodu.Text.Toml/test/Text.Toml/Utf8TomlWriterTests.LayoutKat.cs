// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.LayoutKat.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class Utf8TomlWriterTests
{
    // A layout row carries a callback that drives the ref struct writer, which no ValidKat<TInput, TExpected> can
    // express, so it stays a local record.

    /// <summary>
    /// A layout row: a document, built by a callback, with the text it is written as.
    /// </summary>
    /// <param name="Name">The row's description.</param>
    /// <param name="Build">The callback that writes the document.</param>
    /// <param name="Expected">The document's text.</param>
    public sealed record LayoutKat(string Name, DocumentBuild Build, string Expected) : IKat;
}
