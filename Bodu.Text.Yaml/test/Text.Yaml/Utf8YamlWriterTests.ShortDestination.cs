// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.ShortDestination.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies how the writer fails when its destination breaks the <see cref="IBufferWriter{T}" /> contract by returning a
/// span shorter than the writer asked for: a plain scalar fails as the UTF-8 encoder fails a buffer too small, before
/// anything is committed.
/// </summary>
public partial class Utf8YamlWriterTests
{
    /// <summary>
    /// Verifies that writing a plain string scalar to a destination whose span is shorter than requested throws the
    /// <see cref="ArgumentException" /> the UTF-8 encoder throws for a buffer too small, and commits nothing, whether
    /// the string is printable ASCII, holds a colon, or holds characters beyond ASCII.
    /// </summary>
    /// <param name="value">The string scalar to write at the document root.</param>
    [TestMethod]
    [DataRow("hello world")]
    [DataRow("a:b")]
    [DataRow("héllo wörld")]
    public void WriteString_WhenDestinationSpanIsShorterThanRequested_ShouldThrowTheEncodersArgumentException(string value)
    {
        var destination = new ShortSpanBufferWriter();

        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8YamlWriter(destination);
            writer.WriteString(value);
        });

        AssertFailsAsTheEncoderDoes(ex, destination);
    }

    /// <summary>
    /// Verifies that writing a Boolean scalar to a destination whose span is shorter than requested throws the
    /// <see cref="ArgumentException" /> the UTF-8 encoder throws for a buffer too small, and commits nothing.
    /// </summary>
    /// <param name="value">The Boolean value to write at the document root.</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WriteBoolean_WhenDestinationSpanIsShorterThanRequested_ShouldThrowTheEncodersArgumentException(bool value)
    {
        var destination = new ShortSpanBufferWriter();

        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8YamlWriter(destination);
            writer.WriteBoolean(value);
        });

        AssertFailsAsTheEncoderDoes(ex, destination);
    }

    /// <summary>
    /// Verifies that writing a null scalar to a destination whose span is shorter than requested throws the
    /// <see cref="ArgumentException" /> the UTF-8 encoder throws for a buffer too small, and commits nothing.
    /// </summary>
    [TestMethod]
    public void WriteNull_WhenDestinationSpanIsShorterThanRequested_ShouldThrowTheEncodersArgumentException()
    {
        var destination = new ShortSpanBufferWriter();

        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8YamlWriter(destination);
            writer.WriteNull();
        });

        AssertFailsAsTheEncoderDoes(ex, destination);
    }

    /// <summary>
    /// Asserts that an exception carries the message and parameter name of the one the UTF-8 encoder throws when its
    /// destination is too small, and that the destination had nothing committed to it.
    /// </summary>
    /// <param name="ex">The exception the write threw.</param>
    /// <param name="destination">The destination written to.</param>
    private static void AssertFailsAsTheEncoderDoes(ArgumentException ex, ShortSpanBufferWriter destination)
    {
        var expected = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = Encoding.UTF8.GetBytes("x", Span<byte>.Empty);
        });

        Assert.AreEqual(expected.Message, ex.Message);
        Assert.AreEqual(expected.ParamName, ex.ParamName);
        Assert.AreEqual(0, destination.Committed);
    }

    /// <summary>
    /// A destination that breaks the <see cref="IBufferWriter{T}" /> contract by returning an empty span whatever size
    /// is asked for, and counts the bytes committed to it.
    /// </summary>
    private sealed class ShortSpanBufferWriter
        : IBufferWriter<byte>
    {
        /// <summary>Gets the number of bytes committed.</summary>
        /// <value>The sum of the counts passed to <see cref="Advance" />.</value>
        public int Committed { get; private set; }

        /// <inheritdoc />
        public void Advance(int count) =>
            Committed += count;

        /// <inheritdoc />
        public Memory<byte> GetMemory(int sizeHint = 0) =>
            Memory<byte>.Empty;

        /// <inheritdoc />
        public Span<byte> GetSpan(int sizeHint = 0) =>
            Span<byte>.Empty;
    }
}
