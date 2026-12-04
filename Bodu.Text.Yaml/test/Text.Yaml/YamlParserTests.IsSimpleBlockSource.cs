// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.IsSimpleBlockSource.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

public partial class YamlParserTests
{
    /// <summary>The source lengths the kernels are held to the byte rule at: every length up to the shortest vector and a little past it, and the lengths around each vector width and its multiples.</summary>
    private static readonly int[] s_prescanLengths =
    [
        1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 31, 32, 33, 47, 48, 49, 63, 64, 65, 66, 95, 96,
        97, 127, 128, 129, 130, 191, 192, 193, 255, 256, 257,
    ];

    /// <summary>
    /// Verifies that a kernel of the prescan, given a source of every length around the vector widths with one byte of
    /// every value at every position, declines exactly the sources whose byte the simple block form may not hold, or
    /// opens a pair that the byte after it does not close.
    /// </summary>
    /// <param name="kernelName">The name of the kernel.</param>
    [TestMethod]
    [DataRow("Scalar")]
    [DataRow("Vector128")]
    [DataRow("Ssse3")]
    [DataRow("Avx2")]
    [DataRow("Avx512")]
    public void IsSimpleBlockSource_WhenAnyByteIsAtAnyPosition_ShouldDeclineExactlyTheRejectedBytes(string kernelName)
    {
        YamlParser.SimpleSourceKernel kernel = ParseSupportedPrescanKernel(kernelName);
        foreach (int length in s_prescanLengths)
        {
            byte[] source = new byte[length];
            for (int position = 0; position < length; position++)
            {
                source.AsSpan().Fill((byte)'a');
                for (int value = 0; value < 256; value++)
                {
                    source[position] = (byte)value;
                    bool expected = !IsRejectedByPrescan((byte)value) && PrescanPartner((byte)value) == 0;
                    if (YamlParser.IsSimpleBlockSource(source, kernel) != expected)
                        Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"{kernelName}: byte 0x{value:X2} at {position} of {length}: expected {expected}"));
                }
            }
        }
    }

    /// <summary>
    /// Verifies that a kernel of the prescan decides seeded sources of mixed lengths, mostly bytes the simple block form
    /// holds with rejected bytes sown among them, as the byte-by-byte reference decides them, and reports a carriage
    /// return in exactly the accepted sources that hold one.
    /// </summary>
    /// <param name="kernelName">The name of the kernel.</param>
    [TestMethod]
    [DataRow("Scalar")]
    [DataRow("Vector128")]
    [DataRow("Ssse3")]
    [DataRow("Avx2")]
    [DataRow("Avx512")]
    public void IsSimpleBlockSource_WhenSourcesAreSeeded_ShouldDecideAsTheReference(string kernelName)
    {
        YamlParser.SimpleSourceKernel kernel = ParseSupportedPrescanKernel(kernelName);
        byte[] common = "ab :-.#\n\r\"'\\[]{}"u8.ToArray();
        var random = new Random(731);
        int declined = 0;
        for (int i = 0; i < 20000; i++)
        {
            byte[] source = new byte[random.Next(0, random.Next(2) == 0 ? 40 : 400)];
            for (int j = 0; j < source.Length; j++)
                source[j] = random.Next(400) == 0 ? (byte)random.Next(256) : common[random.Next(common.Length)];

            // Most bytes that open a pair, brackets, braces and carriage returns, are closed, so that many sources are
            // accepted and the pairs after them tested.
            for (int j = 0; j + 1 < source.Length; j++)
            {
                if (PrescanPartner(source[j]) != 0 && random.Next(8) != 0)
                    source[j + 1] = PrescanPartner(source[j]);
            }

            bool expected = IsSimpleBlockSourceReference(source);
            if (!expected)
                declined++;

            if (YamlParser.IsSimpleBlockSource(source, kernel, out bool carriageReturns) != expected)
                Assert.Fail($"{kernelName}: source {Convert.ToHexString(source)}: expected {expected}");

            if (expected && carriageReturns != source.AsSpan().Contains((byte)'\r'))
                Assert.Fail($"{kernelName}: source {Convert.ToHexString(source)}: reported carriage returns {carriageReturns}");
        }

        Assert.IsTrue(declined is > 500 and < 19500, $"The seeded sources were declined {declined} times in 20000.");
    }

    /// <summary>
    /// Verifies that a kernel of the prescan leaves a line that begins with a document marker, at any offset, to the
    /// line reading, which ends the document there.
    /// </summary>
    /// <param name="kernelName">The name of the kernel.</param>
    [TestMethod]
    [DataRow("Scalar")]
    [DataRow("Vector128")]
    [DataRow("Ssse3")]
    [DataRow("Avx2")]
    [DataRow("Avx512")]
    public void IsSimpleBlockSource_WhenALineBeginsWithADocumentMarker_ShouldLeaveItToTheLineReading(string kernelName)
    {
        YamlParser.SimpleSourceKernel kernel = ParseSupportedPrescanKernel(kernelName);
        foreach (string marker in (string[])["---", "...", "--- x", "...  "])
        {
            for (int before = 0; before < 140; before++)
            {
                string prefix = new('k', before);
                Assert.IsTrue(YamlParser.IsSimpleBlockSource(Encoding.ASCII.GetBytes(prefix + "\n" + marker + "\n"), kernel), $"{marker} after {before}");
                Assert.IsTrue(YamlParser.IsSimpleBlockSource(Encoding.ASCII.GetBytes(prefix + "\n" + marker), kernel), $"{marker} at the end after {before}");
                Assert.IsTrue(YamlParser.IsSimpleBlockSource(Encoding.ASCII.GetBytes(marker + "\n" + prefix), kernel), $"{marker} first, then {before}");
            }
        }
    }

    /// <summary>
    /// Verifies that a kernel of the prescan accepts each byte that opens a pair, an opening bracket or brace or a
    /// carriage return, at every position of sources around the vector widths, exactly when the byte after it closes
    /// it: never at the source's end, nor before any other byte, another opening one included; and that it reports a
    /// carriage return exactly when the byte is one.
    /// </summary>
    /// <param name="kernelName">The name of the kernel.</param>
    [TestMethod]
    [DataRow("Scalar")]
    [DataRow("Vector128")]
    [DataRow("Ssse3")]
    [DataRow("Avx2")]
    [DataRow("Avx512")]
    public void IsSimpleBlockSource_WhenAByteOpensAPair_ShouldAcceptItOnlyBeforeItsPartner(string kernelName)
    {
        YamlParser.SimpleSourceKernel kernel = ParseSupportedPrescanKernel(kernelName);
        foreach (int length in s_prescanLengths)
        {
            byte[] source = new byte[length];
            for (int position = 0; position < length; position++)
            {
                for (int opener = 0; opener < 256; opener++)
                {
                    byte partner = PrescanPartner((byte)opener);
                    if (partner == 0)
                        continue;

                    source.AsSpan().Fill((byte)'a');
                    source[position] = (byte)opener;
                    string label = string.Create(CultureInfo.InvariantCulture, $"{kernelName}: 0x{opener:X2} at {position} of {length}");
                    Assert.IsFalse(YamlParser.IsSimpleBlockSource(source, kernel), label + " before another byte");
                    if (position + 1 == length)
                        continue;

                    source[position + 1] = partner;
                    Assert.IsTrue(YamlParser.IsSimpleBlockSource(source, kernel, out bool carriageReturns), label + " before its partner");
                    Assert.AreEqual(opener == '\r', carriageReturns, label + ": the carriage returns reported");
                    source[position + 1] = (byte)opener;
                    Assert.IsFalse(YamlParser.IsSimpleBlockSource(source, kernel), label + " before another opening byte");
                }
            }
        }
    }

    /// <summary>
    /// Decides a source as the prescan decides it, a byte at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when the source may be in the simple block form.</returns>
    private static bool IsSimpleBlockSourceReference(byte[] source)
    {
        for (int i = 0; i < source.Length; i++)
        {
            byte partner = PrescanPartner(source[i]);
            if (IsRejectedByPrescan(source[i]) || (partner != 0 && (i + 1 == source.Length || source[i + 1] != partner)))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Parses the name of a prescan kernel, reporting the test inconclusive when the processor or runtime cannot run it.
    /// </summary>
    /// <param name="kernelName">The name.</param>
    /// <returns>The kernel.</returns>
    private static YamlParser.SimpleSourceKernel ParseSupportedPrescanKernel(string kernelName)
    {
        YamlParser.SimpleSourceKernel kernel = Enum.Parse<YamlParser.SimpleSourceKernel>(kernelName);
        if (!YamlParser.IsSupported(kernel))
            Assert.Inconclusive($"The {kernelName} kernel is not supported here.");

        return kernel;
    }
}
