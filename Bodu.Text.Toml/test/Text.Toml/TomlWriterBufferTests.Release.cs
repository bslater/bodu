// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriterBufferTests.Release.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="TomlWriterBuffer.Release" /> ends a document's use of the buffer and leaves none of its
/// text in the array the buffer keeps.
/// </summary>
public sealed partial class TomlWriterBufferTests
{
    /// <summary>
    /// Verifies that the bytes a document wrote to the kept array are cleared, so the next document finds the array
    /// empty, whether the content stayed in that array or outgrew it.
    /// </summary>
    /// <param name="length">The length of the content written.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(TomlWriterBuffer.RetainedCapacity)]
    [DataRow(TomlWriterBuffer.RetainedCapacity + 1)]
    [DataRow(TomlWriterBuffer.RetainedCapacity * 3)]
    public void Release_WhenADocumentWasWritten_ShouldLeaveTheKeptArrayCleared(int length)
    {
        var buffer = new TomlWriterBuffer();
        buffer.Begin(0);
        Append(buffer, new string('s', length));
        buffer.Release();

        Assert.IsFalse(buffer.IsStarted);
        Assert.AreEqual(0, buffer.Length);

        buffer.Begin(0);
        try
        {
            AssertFreeSpaceCleared(buffer, TomlWriterBuffer.RetainedCapacity);
        }
        finally
        {
            buffer.Release();
        }
    }
}
