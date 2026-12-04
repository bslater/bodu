// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.MaxUtf8ByteCount.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that the worst-case UTF-8 length the writer sizes each line's span from is the one the encoding gives, on
/// both sides of the length up to which it is computed without asking the encoding.
/// </summary>
public partial class Utf8YamlWriterTests
{
    /// <summary>
    /// Verifies that the worst-case UTF-8 length of a text is the encoding's, at every length near the bounds of the
    /// computed range and beyond it.
    /// </summary>
    /// <param name="length">The length of the text in UTF-16 code units.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(1024)]
    [DataRow((int.MaxValue / 3) - 2)]
    [DataRow((int.MaxValue / 3) - 1)]
    public void MaxUtf8ByteCount_WhenLengthIsWithinTheComputedRange_ShouldEqualTheEncodingsCount(int length) =>
        Assert.AreEqual(Encoding.UTF8.GetMaxByteCount(length), Utf8YamlWriter.MaxUtf8ByteCount(length));

    /// <summary>
    /// Verifies that a length beyond the computed range is passed to the encoding, which throws the exception it
    /// always throws for it.
    /// </summary>
    /// <param name="length">The length of the text in UTF-16 code units.</param>
    [TestMethod]
    [DataRow(int.MaxValue / 3)]
    [DataRow(int.MaxValue)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void MaxUtf8ByteCount_WhenLengthIsBeyondTheComputedRange_ShouldThrowTheEncodingsException(int length)
    {
        var expected = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = Encoding.UTF8.GetMaxByteCount(length);
        });

        var ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = Utf8YamlWriter.MaxUtf8ByteCount(length);
        });

        Assert.AreEqual(expected.Message, ex.Message);
        Assert.AreEqual(expected.ParamName, ex.ParamName);
    }
}
