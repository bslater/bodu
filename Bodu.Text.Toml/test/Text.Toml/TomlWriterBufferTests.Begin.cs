// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriterBufferTests.Begin.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="TomlWriterBuffer.Begin" /> starts a document in the kept array when its size hint fits it and
/// in a rented array otherwise, empty either way.
/// </summary>
public sealed partial class TomlWriterBufferTests
{
    /// <summary>
    /// Verifies that a size hint up to the kept array's size starts the document in that array, and one past it in an
    /// array of at least the hint.
    /// </summary>
    /// <param name="sizeHint">The size hint.</param>
    /// <param name="retained">Whether the kept array is expected.</param>
    [TestMethod]
    [DataRow(0, true)]
    [DataRow(TomlWriterBuffer.RetainedCapacity - 1, true)]
    [DataRow(TomlWriterBuffer.RetainedCapacity, true)]
    [DataRow(TomlWriterBuffer.RetainedCapacity + 1, false)]
    [DataRow(TomlWriterBuffer.RetainedCapacity * 5, false)]
    public void Begin_WhenGivenASizeHint_ShouldStartInAnArrayThatHoldsIt(int sizeHint, bool retained)
    {
        var buffer = new TomlWriterBuffer();
        buffer.Begin(sizeHint);
        try
        {
            Assert.IsTrue(buffer.IsStarted);
            Assert.AreEqual(0, buffer.Length);

            int capacity = buffer.GetSpan(1).Length;
            if (retained)
                Assert.AreEqual(TomlWriterBuffer.RetainedCapacity, capacity);
            else
                Assert.IsGreaterThanOrEqualTo(sizeHint, capacity);
        }
        finally
        {
            buffer.Release();
        }
    }

    /// <summary>
    /// Verifies that a document begun after another starts empty, whichever array either was written in.
    /// </summary>
    /// <param name="firstHint">The size hint of the first document.</param>
    /// <param name="secondHint">The size hint of the second document.</param>
    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0, TomlWriterBuffer.RetainedCapacity * 2)]
    [DataRow(TomlWriterBuffer.RetainedCapacity * 2, 0)]
    public void Begin_WhenADocumentWasWrittenBefore_ShouldStartEmpty(int firstHint, int secondHint)
    {
        var buffer = new TomlWriterBuffer();
        buffer.Begin(firstHint);
        Append(buffer, "first = 1\n");
        buffer.Release();

        buffer.Begin(secondHint);
        try
        {
            Assert.AreEqual(0, buffer.Length);
            Append(buffer, "second = 2\n");
            Assert.AreEqual("second = 2\n", Content(buffer));
        }
        finally
        {
            buffer.Release();
        }
    }
}
