// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.WriteBigDecimal.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using Bodu.Test;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>The scales of the edge sweeps: zero, small, either side of the digit counts of the mantissas, and long.</summary>
    private static readonly int[] s_scales = [0, 1, 2, 3, 9, 10, 11, 19, 20, 28, 39, 40, 41, 100, 126, 127, 128, 129, 300];

    /// <summary>
    /// Verifies that decimals built from edge unscaled values and scales, which put the decimal point before, inside
    /// and after the digits, are written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    public void WriteBigDecimal_WhenComponentsAreEdgeValues_ShouldWriteTheTextOfToString()
    {
        AssertWritesTextOfToString(default(BigDecimal), JsonCompactWriter.WriteBigDecimal);
        foreach (BigInteger unscaled in IntegerEdges().Where(value => BigInteger.Abs(value) < 100_000 || value.GetBitLength() % 9 == 0))
        {
            foreach (int scale in s_scales)
                AssertWritesTextOfToString(new BigDecimal(unscaled, scale), JsonCompactWriter.WriteBigDecimal);
        }
    }

    /// <summary>
    /// Verifies that decimals whose text is around the stack buffer's length, or far longer, are written exactly as
    /// the strings their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    public void WriteBigDecimal_WhenTextIsAroundOrBeyondTheStackBuffer_ShouldWriteTheTextOfToString()
    {
        foreach (BigInteger unscaled in LongIntegers())
        {
            foreach (int scale in s_scales)
                AssertWritesTextOfToString(new BigDecimal(unscaled, scale), JsonCompactWriter.WriteBigDecimal);
        }

        // Every total length from 120 to 136 characters, with the point at many places, and before every digit.
        for (int digits = 1; digits <= 136; digits += 5)
        {
            BigInteger unscaled = -((BigInteger.Pow(10, digits) - 1) / 9 * 7);
            for (int scale = 1; scale <= 140; scale++)
            {
                var value = new BigDecimal(unscaled, scale);
                int length = value.ToString(null, CultureInfo.InvariantCulture).Length;
                if (length is >= 120 and <= 136 || scale % 20 == 0)
                    AssertWritesTextOfToString(value, JsonCompactWriter.WriteBigDecimal);
            }
        }

        AssertWritesTextOfToString(new BigDecimal(BigInteger.Pow(7, 6000), 2500), JsonCompactWriter.WriteBigDecimal);
        AssertWritesTextOfToString(new BigDecimal(-BigInteger.Pow(13, 999), 6000), JsonCompactWriter.WriteBigDecimal);
        AssertWritesTextOfToString(new BigDecimal(-1, 500_000), JsonCompactWriter.WriteBigDecimal);
    }

    /// <summary>
    /// Verifies that decimals whose text is either side of the longest a pooled buffer holds, past which it is still
    /// formatted as a string, are written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    public void WriteBigDecimal_WhenTextIsAroundThePooledBufferLimit_ShouldWriteTheTextOfToString()
    {
        var atLimit = new BigDecimal(1, JsonCompactWriter.MaxPooledLength - 2);
        var pastLimit = new BigDecimal(1, JsonCompactWriter.MaxPooledLength - 1);
        Assert.AreEqual(JsonCompactWriter.MaxPooledLength, JsonCompactWriter.MaxLength(atLimit));
        Assert.AreEqual(JsonCompactWriter.MaxPooledLength + 1, JsonCompactWriter.MaxLength(pastLimit));

        AssertWritesTextOfToString(atLimit, JsonCompactWriter.WriteBigDecimal);
        AssertWritesTextOfToString(pastLimit, JsonCompactWriter.WriteBigDecimal);
        AssertWritesTextOfToString(new BigDecimal(-12345, JsonCompactWriter.MaxPooledLength), JsonCompactWriter.WriteBigDecimal);
    }

    /// <summary>
    /// Verifies that a decimal whose scale is so large that its <c>ToString</c> throws is still reported with the
    /// exception, and message, that <c>ToString</c> throws.
    /// </summary>
    [TestMethod]
    public void WriteBigDecimal_WhenScaleIsTooLargeToFormat_ShouldThrowAsToStringThrows()
    {
        var value = new BigDecimal(1, int.MaxValue);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = value.ToString(null, CultureInfo.InvariantCulture);
        });

        AssertWritesTextOfToString(value, JsonCompactWriter.WriteBigDecimal);
        AssertWritesTextOfToString(new BigDecimal(-7, int.MaxValue), JsonCompactWriter.WriteBigDecimal);
        AssertWritesTextOfToString(new BigDecimal(1, 1 << 30), JsonCompactWriter.WriteBigDecimal);
    }

    /// <summary>
    /// Verifies that seeded random decimals, with unscaled values of up to 60 bytes and scales of up to 200, are written
    /// exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void WriteBigDecimal_WhenComponentsAreRandom_ShouldWriteTheTextOfToString()
    {
        var random = new Random(Seed);
        foreach (BigInteger unscaled in RandomIntegers(random, 20_000, 60))
            AssertWritesTextOfToString(new BigDecimal(unscaled, random.Next(201)), JsonCompactWriter.WriteBigDecimal);
    }
}
