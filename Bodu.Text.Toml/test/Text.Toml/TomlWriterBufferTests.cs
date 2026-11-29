// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriterBufferTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the buffer the serializer's writer renders a document into: the array it keeps between documents up to
/// <see cref="TomlWriterBuffer.RetainedCapacity" /> bytes and the arrays it rents past that, the insertion that moves a
/// table's late lines in front of its sections, and the clearing that leaves no document's text behind.
/// </summary>
[TestClass]
public sealed partial class TomlWriterBufferTests
{
    /// <summary>
    /// Appends the UTF-8 encoding of text to a buffer.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="text">The text.</param>
    private static void Append(TomlWriterBuffer buffer, string text) =>
        buffer.Append(Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// Decodes the content of a buffer.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <returns>The content, as text.</returns>
    private static string Content(TomlWriterBuffer buffer) =>
        Encoding.UTF8.GetString(buffer.WrittenSpan);

    /// <summary>
    /// Asserts that the free space of a buffer, from the end of its content, starts with zeros.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="count">The number of bytes expected to be zero.</param>
    private static void AssertFreeSpaceCleared(TomlWriterBuffer buffer, int count)
    {
        Span<byte> free = buffer.GetSpan(1);
        Assert.IsGreaterThanOrEqualTo(count, free.Length);
        int index = free[..count].IndexOfAnyExcept((byte)0);
        Assert.AreEqual(-1, index, $"The byte at {index} past the content was not cleared.");
    }
}
