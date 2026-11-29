// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriterBufferTests.Insert.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="TomlWriterBuffer.Insert" /> places bytes, and the line feed that may follow them, at an
/// offset within the content, moving what follows along, in the kept array and when the content outgrows it.
/// </summary>
public sealed partial class TomlWriterBufferTests
{
    /// <summary>
    /// Verifies that bytes inserted at the start, in the middle and at the end of the content, with and without a line
    /// feed, land at that offset with the content around them unchanged.
    /// </summary>
    /// <param name="offset">The offset at which the bytes are inserted.</param>
    /// <param name="lineFeed">Whether a line feed follows them.</param>
    /// <param name="expected">The content expected afterward.</param>
    [TestMethod]
    [DataRow(0, false, "XYabcdef")]
    [DataRow(0, true, "XY\nabcdef")]
    [DataRow(3, false, "abcXYdef")]
    [DataRow(3, true, "abcXY\ndef")]
    [DataRow(6, false, "abcdefXY")]
    [DataRow(6, true, "abcdefXY\n")]
    public void Insert_WhenGivenAnOffset_ShouldPlaceTheBytesThere(int offset, bool lineFeed, string expected)
    {
        var buffer = new TomlWriterBuffer();
        buffer.Begin(0);
        try
        {
            Append(buffer, "abcdef");
            buffer.Insert(offset, "XY"u8, lineFeed);

            Assert.AreEqual(expected, Content(buffer));
        }
        finally
        {
            buffer.Release();
        }
    }

    /// <summary>
    /// Verifies that an insertion that takes the content past the kept array, by one byte or by many, keeps every byte
    /// in its place.
    /// </summary>
    /// <param name="length">The length of the content before the insertion.</param>
    /// <param name="inserted">The number of bytes inserted.</param>
    [TestMethod]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 3, 2)]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 3, 3)]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 3, 4)]
    [DataRow(TomlWriterBuffer.RetainedCapacity, 5000)]
    public void Insert_WhenTheContentOutgrowsTheArray_ShouldKeepEveryByteInPlace(int length, int inserted)
    {
        string content = new('c', length / 2);
        content += new string('d', length - content.Length);
        string insertion = new('i', inserted);
        int offset = length / 2;

        var buffer = new TomlWriterBuffer();
        buffer.Begin(0);
        try
        {
            Append(buffer, content);
            buffer.Insert(offset, System.Text.Encoding.UTF8.GetBytes(insertion), lineFeed: true);

            Assert.AreEqual(content[..offset] + insertion + "\n" + content[offset..], Content(buffer));
        }
        finally
        {
            buffer.Release();
        }
    }
}
