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
}
