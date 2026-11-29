// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriterBufferTests.Truncate.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="TomlWriterBuffer.Truncate" /> keeps the content up to a length and clears the rest.
/// </summary>
public sealed partial class TomlWriterBufferTests
{
    /// <summary>
    /// Verifies that the content after the length kept is discarded and its bytes cleared, so later content never
    /// follows stale bytes.
    /// </summary>
    /// <param name="length">The length kept.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(6)]
    public void Truncate_WhenGivenALength_ShouldKeepThatMuchAndClearTheRest(int length)
    {
        var buffer = new TomlWriterBuffer();
        buffer.Begin(0);
        try
        {
            Append(buffer, "abcdef");
            buffer.Truncate(length);

            Assert.AreEqual("abcdef"[..length], Content(buffer));
            AssertFreeSpaceCleared(buffer, 6 - length);
        }
        finally
        {
            buffer.Release();
        }
    }
}
