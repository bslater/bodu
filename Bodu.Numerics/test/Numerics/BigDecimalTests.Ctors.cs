// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalTests.Ctors.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;

namespace Bodu.Numerics;

public partial class BigDecimalTests
{
    /// <summary>
    /// Verifies that constructing a <see cref="BigDecimal" /> with a negative scale of excessive magnitude throws
    /// <see cref="ArgumentOutOfRangeException" /> rather than driving an unbounded widening.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Ctor_WhenNegativeScaleMagnitudeExcessive_ShouldThrowArgumentOutOfRangeException()
    {
        var ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = new BigDecimal(BigInteger.One, int.MinValue);
        });

        Assert.AreEqual("scale", ex.ParamName);
    }

    /// <summary>
    /// Verifies that constructing a <see cref="BigDecimal" /> whose canonical scale, the scale once trailing zeros
    /// are taken from the unscaled value, exceeds 1,000,000 throws <see cref="ArgumentOutOfRangeException" /> for
    /// <c>scale</c>, as a negative scale beyond -1,000,000 does, rather than creating a value whose formatting and
    /// arithmetic grow with its scale (bslater/bodu#1408).
    /// </summary>
    /// <param name="unscaled">The unscaled value.</param>
    /// <param name="scale">The scale given to the constructor.</param>
    [TestMethod]
    [DataRow(1L, 1_000_001, DisplayName = "one past the maximum")]
    [DataRow(1L, int.MaxValue, DisplayName = "int.MaxValue")]
    [DataRow(-123L, 1_000_001, DisplayName = "negative, one past the maximum")]
    [DataRow(100_000L, 1_000_006, DisplayName = "one past the maximum once five trailing zeros are taken")]
    public void Ctor_WhenCanonicalScaleExceedsMaximum_ShouldThrowArgumentOutOfRangeException(long unscaled, int scale)
    {
        var ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = new BigDecimal(new BigInteger(unscaled), scale);
        });

        Assert.AreEqual("scale", ex.ParamName);
    }

    /// <summary>
    /// Verifies that constructing a <see cref="BigDecimal" /> whose canonical scale is at most 1,000,000 keeps its
    /// canonical form, including a scale above 1,000,000 that the unscaled value's trailing zeros bring down to it, and
    /// any scale given with an unscaled value of zero.
    /// </summary>
    /// <param name="unscaled">The unscaled value.</param>
    /// <param name="scale">The scale given to the constructor.</param>
    /// <param name="expectedUnscaled">The expected canonical unscaled value.</param>
    /// <param name="expectedScale">The expected canonical scale.</param>
    [TestMethod]
    [DataRow(1L, 1_000_000, 1L, 1_000_000, DisplayName = "the maximum")]
    [DataRow(-7L, 1_000_000, -7L, 1_000_000, DisplayName = "negative, the maximum")]
    [DataRow(100_000L, 1_000_005, 1L, 1_000_000, DisplayName = "the maximum once five trailing zeros are taken")]
    [DataRow(0L, int.MaxValue, 0L, 0, DisplayName = "zero with int.MaxValue")]
    [DataRow(0L, int.MinValue, 0L, 0, DisplayName = "zero with int.MinValue")]
    public void Ctor_WhenCanonicalScaleIsWithinMaximum_ShouldKeepCanonicalForm(long unscaled, int scale, long expectedUnscaled, int expectedScale)
    {
        var value = new BigDecimal(new BigInteger(unscaled), scale);

        Assert.AreEqual(new BigInteger(expectedUnscaled), value.UnscaledValue);
        Assert.AreEqual(expectedScale, value.Scale);
    }

    /// <summary>
    /// Verifies that constructing a <see cref="BigDecimal" /> from an unscaled value ending in half a million zeros
    /// takes them off quickly, rather than with one division by ten for each (bslater/bodu#1409), whatever number its
    /// significant digits are: a digit, a short number, or one of hundreds, thousands or tens of thousands of digits.
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Ctor_WhenUnscaledValueEndsInManyZeros_ShouldNormalizeQuickly()
    {
        BigInteger[] significands = [3, 7, 123_456_789, BigInteger.Pow(7, 300), BigInteger.Pow(7, 3_000), BigInteger.Pow(3, 40_000)];
        BigInteger zeros = BigInteger.Pow(10, ManyZeros);

        foreach (BigInteger significand in significands)
        {
            var value = new BigDecimal(-significand * zeros, ManyZeros + 5);

            Assert.AreEqual(-significand, value.UnscaledValue, $"{significand.GetBitLength()} bits");
            Assert.AreEqual(5, value.Scale, $"{significand.GetBitLength()} bits");
        }
    }

    /// <summary>
    /// Verifies that constructing a <see cref="BigDecimal" /> takes as many trailing zeros off the unscaled value as the
    /// scale allows, exactly as taking them one division by ten at a time does: for unscaled values whose zeros number
    /// every count up to nine and sit either side of each power of two to 4,096, with significands that hold further
    /// factors of two or of five, of either sign, at scales below, at and above the number of zeros, and for seeded
    /// values built from random numbers of twos and fives.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Ctor_WhenUnscaledValueHasTrailingZeros_ShouldTakeAsManyAsTheScaleAllows()
    {
        int[] zeroCounts =
        [
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 15, 16, 17, 31, 32, 33, 63, 64, 65, 127, 128, 129, 255, 256, 257, 511, 512, 513,
            1_022, 1_023, 1_024, 1_025, 2_047, 2_048, 4_095, 4_096, 4_097,
        ];
        BigInteger[] significands =
        [
            1, 3, 7, 8, 25, 123_456_789, BigInteger.Pow(5, 17), 3 * BigInteger.Pow(2, 17), BigInteger.Pow(5, 300) + 1,
            BigInteger.Pow(7, 500),
        ];

        foreach (int zeros in zeroCounts)
        {
            foreach (BigInteger significand in significands)
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    BigInteger unscaled = sign * significand * BigInteger.Pow(10, zeros);
                    foreach (int scale in new[] { 0, zeros - 1, zeros, zeros + 1, (2 * zeros) + 7 })
                    {
                        if (scale >= 0)
                            AssertCanonicalFormMatchesReference(unscaled, scale);
                    }
                }
            }
        }

        var random = new Random(1409);
        for (int i = 0; i < 500; i++)
        {
            byte[] bytes = new byte[random.Next(1, 500)];
            random.NextBytes(bytes);
            BigInteger significand = new BigInteger(bytes, isUnsigned: true) | BigInteger.One;
            if (significand % 5 == 0)
                significand += 2;

            BigInteger unscaled = (significand << random.Next(3_000)) * BigInteger.Pow(5, random.Next(3_000));
            AssertCanonicalFormMatchesReference(random.Next(2) == 0 ? unscaled : -unscaled, random.Next(4_000));
        }
    }

    /// <summary>
    /// Asserts that constructing a <see cref="BigDecimal" /> from <paramref name="unscaled" /> and
    /// <paramref name="scale" /> gives the canonical form <see cref="BigDecimalCanonicalReference" /> gives.
    /// </summary>
    /// <param name="unscaled">The unscaled value.</param>
    /// <param name="scale">The scale.</param>
    private static void AssertCanonicalFormMatchesReference(BigInteger unscaled, int scale)
    {
        (BigInteger expectedUnscaled, int expectedScale) = BigDecimalCanonicalReference.Canonicalize(unscaled, scale);

        var value = new BigDecimal(unscaled, scale);

        Assert.AreEqual(expectedUnscaled, value.UnscaledValue, $"{unscaled.GetBitLength()} bits at scale {scale}");
        Assert.AreEqual(expectedScale, value.Scale, $"{unscaled.GetBitLength()} bits at scale {scale}");
    }
}
