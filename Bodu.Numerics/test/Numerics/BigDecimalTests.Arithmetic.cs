// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalTests.Arithmetic.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Numerics;

public partial class BigDecimalTests
{
    /// <summary>
    /// Verifies that addition aligns scales and is exact - including the classic <c>0.1 + 0.2 == 0.3</c>.
    /// </summary>
    [TestMethod]
    public void Add_WhenScalesDiffer_ShouldAlignAndSumExactly()
    {
        Assert.AreEqual(BD(3, 1), BD(1, 1) + BD(2, 1));                 // 0.1 + 0.2 = 0.3
        Assert.AreEqual("0.3", (BD(1, 1) + BD(2, 1)).ToString());
        Assert.AreEqual(BD(105, 1), BD(11, 0) + BD(-5, 1));           // 11 + (-0.5) = 10.5
        Assert.AreEqual("10.5", (BD(11, 0) + BD(-5, 1)).ToString());
    }

    /// <summary>
    /// Verifies that the increment and decrement operators change the value by exactly one.
    /// </summary>
    [TestMethod]
    public void IncrementAndDecrementOperators_WhenApplied_ShouldChangeValueByOne()
    {
        BigDecimal value = BD(15, 1);   // 1.5

        value++;
        Assert.AreEqual(BD(25, 1), value);

        value--;
        Assert.AreEqual(BD(15, 1), value);
    }

    /// <summary>
    /// Verifies that the unary plus operator returns the operand unchanged.
    /// </summary>
    [TestMethod]
    public void UnaryPlusOperator_WhenApplied_ShouldReturnValueUnchanged()
    {
        BigDecimal value = BD(-314, 2);

        Assert.AreEqual(value, +value);
    }

    /// <summary>
    /// Verifies that subtraction is exact and canonicalizes the result.
    /// </summary>
    [TestMethod]
    public void Subtract_WhenComputed_ShouldBeExact()
    {
        Assert.AreEqual(BigDecimal.Zero, BD(3, 1) - BD(3, 1));
        Assert.AreEqual("0.05", (BD(15, 2) - BD(1, 1)).ToString());    // 0.15 - 0.10 = 0.05
    }

    /// <summary>
    /// Verifies that multiplication adds scales and is exact.
    /// </summary>
    [TestMethod]
    public void Multiply_WhenComputed_ShouldAddScalesExactly()
    {
        Assert.AreEqual("0.06", (BD(2, 1) * BD(3, 1)).ToString());     // 0.2 × 0.3 = 0.06
        Assert.AreEqual("6", (BD(2, 0) * BD(3, 0)).ToString());
    }

    /// <summary>
    /// Verifies that an exact division trims to its shortest canonical form.
    /// </summary>
    [TestMethod]
    public void Divide_WhenExact_ShouldTrimToCanonicalForm()
    {
        Assert.AreEqual("0.5", (BigDecimal.One / BD(2, 0)).ToString());
        Assert.AreEqual("0.25", (BigDecimal.One / BD(4, 0)).ToString());
        Assert.AreEqual("2.5", (BD(5, 0) / BD(2, 0)).ToString());
    }

    /// <summary>
    /// Verifies that a non-terminating division rounds to the default scale using half-even.
    /// </summary>
    [TestMethod]
    public void Divide_WhenNonTerminating_ShouldRoundToDefaultScaleHalfEven()
    {
        BigDecimal third = BigDecimal.One / BD(3, 0);

        Assert.AreEqual(BigDecimal.DefaultDivisionScale, third.Scale);
        Assert.IsTrue(third.ToString().StartsWith("0.3333", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that division to an explicit scale honors the requested rounding mode.
    /// </summary>
    [TestMethod]
    public void Divide_WhenGivenScaleAndMode_ShouldRoundAccordingly()
    {
        Assert.AreEqual("0.33", BigDecimal.Divide(BigDecimal.One, BD(3, 0), 2, MidpointRounding.ToEven).ToString());
        Assert.AreEqual("0.67", BigDecimal.Divide(BD(2, 0), BD(3, 0), 2, MidpointRounding.ToEven).ToString());
        Assert.AreEqual("0.12", BigDecimal.Divide(BD(125, 3), BigDecimal.One, 2, MidpointRounding.ToEven).ToString()); // 0.125 -> 0.12 (half to even)
    }

    /// <summary>
    /// Verifies that dividing by zero throws <see cref="DivideByZeroException" />.
    /// </summary>
    [TestMethod]
    public void Divide_WhenDivisorIsZero_ShouldThrowDivideByZeroException()
    {
        Assert.ThrowsExactly<DivideByZeroException>(() =>
        {
            _ = BigDecimal.One / BigDecimal.Zero;
        });
    }

    /// <summary>
    /// Verifies that the remainder is exact and its sign matches the dividend.
    /// </summary>
    [TestMethod]
    public void Remainder_WhenComputed_ShouldBeExact()
    {
        Assert.AreEqual("1", (BD(10, 0) % BD(3, 0)).ToString());
        Assert.AreEqual("0.1", (BD(7, 1) % BD(2, 1)).ToString());       // 0.7 % 0.2 = 0.1
        Assert.AreEqual("-1", (BD(-10, 0) % BD(3, 0)).ToString());
    }

    /// <summary>
    /// Verifies that raising to an integer power is exact for non-negative exponents and divides for negative ones.
    /// </summary>
    [TestMethod]
    public void Pow_WhenComputed_ShouldMatchExpected()
    {
        Assert.AreEqual("0.008", BigDecimal.Pow(BD(2, 1), 3).ToString());   // 0.2^3 = 0.008
        Assert.AreEqual("1", BigDecimal.Pow(BD(1234, 2), 0).ToString());
        Assert.AreEqual("0.25", BigDecimal.Pow(BD(2, 0), -2).ToString());   // 2^-2 = 0.25
    }

    /// <summary>
    /// Verifies that negation and absolute value behave as expected.
    /// </summary>
    [TestMethod]
    public void NegateAndAbs_WhenComputed_ShouldMatchExpected()
    {
        Assert.AreEqual("-3.14", BigDecimal.Negate(BD(314, 2)).ToString());
        Assert.AreEqual("3.14", BigDecimal.Abs(BD(-314, 2)).ToString());
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Negate(BigDecimal.Zero));
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Pow(BigDecimal, int)" /> throws <see cref="OverflowException" /> when the
    /// resulting scale (scale × exponent) exceeds <see cref="int" /> range, rather than silently wrapping to a wrong
    /// result. The base is a power of ten (mantissa 1) so <see cref="System.Numerics.BigInteger" /> exponentiation is
    /// cheap and the scale is the only large quantity.
    /// </summary>
    [TestMethod]
    public void Pow_WhenScaleTimesExponentOverflowsInt_ShouldThrowOverflowException()
    {
        BigDecimal value = BD(1, 2); // 0.01 - mantissa 1, scale 2

        Assert.ThrowsExactly<OverflowException>(() => _ = BigDecimal.Pow(value, int.MaxValue));
    }

    /// <summary>
    /// Verifies that multiplying two values of the largest scale, whose scales sum to 2,000,000, throws
    /// <see cref="OverflowException" /> instead of creating a value beyond the largest scale. A scale can no longer
    /// reach <see cref="int.MaxValue" />, so the sum of two scales can no longer wrap in <see cref="int" /> addition
    /// and fold into the mantissa as an astronomically wrong value.
    /// </summary>
    [TestMethod]
    public void Multiply_WhenBothScalesAreMaximum_ShouldThrowOverflowException()
    {
        var value = new BigDecimal(System.Numerics.BigInteger.One, 1_000_000);

        Assert.ThrowsExactly<OverflowException>(() =>
        {
            _ = value * value;
        });
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Pow(BigDecimal, int)" /> throws <see cref="OverflowException" /> for an
    /// exponent of <see cref="int.MinValue" /> instead of recursing indefinitely: the negative-exponent path negates
    /// the exponent, and <c>-int.MinValue</c> wraps back to <see cref="int.MinValue" /> in unchecked arithmetic.
    /// </summary>
    [TestMethod]
    public void Pow_WhenExponentIsIntMinValue_ShouldThrowOverflowException()
    {
        BigDecimal value = BD(2, 0);

        Assert.ThrowsExactly<OverflowException>(() => _ = BigDecimal.Pow(value, int.MinValue));
    }

    /// <summary>
    /// Verifies that multiplying two values whose product's canonical scale exceeds 1,000,000 throws
    /// <see cref="OverflowException" />, as a scale sum outside the <see cref="int" /> range does, rather than creating
    /// a value whose formatting and arithmetic grow with its scale (bslater/bodu#1408).
    /// </summary>
    [TestMethod]
    public void Multiply_WhenProductScaleExceedsMaximum_ShouldThrowOverflowException()
    {
        BigDecimal left = BD(1, 1_000_000);
        BigDecimal right = BD(3, 1);

        Assert.ThrowsExactly<OverflowException>(() =>
        {
            _ = left * right;
        });
    }

    /// <summary>
    /// Verifies that multiplying two values whose scales sum past 1,000,000 returns the product when its canonical
    /// scale, once the product's trailing zeros are taken, is 1,000,000: <c>5E-1000000 × 0.2 = 1E-1000000</c>.
    /// </summary>
    [TestMethod]
    public void Multiply_WhenTrailingZerosBringProductScaleToMaximum_ShouldReturnCanonicalProduct()
    {
        BigDecimal product = BD(5, 1_000_000) * BD(2, 1);

        Assert.AreEqual(BD(1, 1_000_000), product);
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Pow(BigDecimal, int)" /> throws <see cref="OverflowException" /> when the
    /// power's scale exceeds 1,000,000, rather than creating a value whose formatting and arithmetic grow with its
    /// scale (bslater/bodu#1408). The base is a power of ten, so the power itself is cheap.
    /// </summary>
    /// <param name="exponent">The exponent.</param>
    [TestMethod]
    [DataRow(1_000_001, DisplayName = "one past the maximum")]
    [DataRow(2_000_000_000, DisplayName = "within the int range")]
    public void Pow_WhenResultScaleExceedsMaximum_ShouldThrowOverflowException(int exponent)
    {
        BigDecimal value = BD(1, 1);

        Assert.ThrowsExactly<OverflowException>(() =>
        {
            _ = BigDecimal.Pow(value, exponent);
        });
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Pow(BigDecimal, int)" /> returns a power whose scale is exactly 1,000,000.
    /// </summary>
    [TestMethod]
    public void Pow_WhenResultScaleIsMaximum_ShouldReturnPower()
    {
        Assert.AreEqual(BD(1, 1_000_000), BigDecimal.Pow(BD(1, 1), 1_000_000));
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Divide(BigDecimal, BigDecimal, int, MidpointRounding)" /> throws
    /// <see cref="ArgumentOutOfRangeException" /> for a requested scale above 1,000,000, rather than computing a power
    /// of ten of that size and returning a value whose formatting and arithmetic grow with its scale
    /// (bslater/bodu#1408).
    /// </summary>
    [TestMethod]
    public void Divide_WhenScaleExceedsMaximum_ShouldThrowArgumentOutOfRangeException()
    {
        var ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = BigDecimal.Divide(BD(1, 0), BD(3, 0), 1_000_001, MidpointRounding.ToEven);
        });

        Assert.AreEqual("scale", ex.ParamName);
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Divide(BigDecimal, BigDecimal, int, MidpointRounding)" /> rounds to a
    /// requested scale of exactly 1,000,000.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Divide_WhenScaleIsMaximum_ShouldRoundToThatScale()
    {
        BigDecimal quotient = BigDecimal.Divide(BD(1, 0), BD(3, 0), 1_000_000, MidpointRounding.ToEven);

        Assert.AreEqual(1_000_000, quotient.Scale);
        Assert.AreEqual(System.Numerics.BigInteger.Pow(10, 1_000_000) / 3, quotient.UnscaledValue);
    }

    /// <summary>
    /// Verifies that an exact quotient rounded to a scale of half a million, whose unscaled value then ends in all but
    /// one of those places as zeros, is normalized quickly rather than with one division by ten for each zero
    /// (bslater/bodu#1409): <c>1 / 2</c> is <c>0.5</c>.
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Divide_WhenExactQuotientEndsInManyZeros_ShouldNormalizeQuickly()
    {
        BigDecimal half = BigDecimal.Divide(BD(1, 0), BD(2, 0), ManyZeros, MidpointRounding.ToEven);

        Assert.AreEqual(BD(5, 1), half);
    }

    /// <summary>
    /// Verifies that a sum whose unscaled value ends in half a million zeros, <c>0.999…9 + 0.000…1</c>, is normalized
    /// quickly rather than with one division by ten for each zero (bslater/bodu#1409).
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Add_WhenSumEndsInManyZeros_ShouldNormalizeQuickly()
    {
        var almostOne = new BigDecimal(System.Numerics.BigInteger.Pow(10, ManyZeros) - 1, ManyZeros);
        var smallest = new BigDecimal(System.Numerics.BigInteger.One, ManyZeros);

        Assert.AreEqual(BigDecimal.One, almostOne + smallest);
    }

    /// <summary>
    /// Verifies that a product whose unscaled value ends in half a million zeros, <c>2^n × 5^n</c>, is normalized
    /// quickly rather than with one division by ten for each zero (bslater/bodu#1409).
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Multiply_WhenProductEndsInManyZeros_ShouldNormalizeQuickly()
    {
        var twos = new BigDecimal(System.Numerics.BigInteger.Pow(2, ManyZeros), 1);
        var fives = new BigDecimal(System.Numerics.BigInteger.Pow(5, ManyZeros), ManyZeros);

        Assert.AreEqual(BD(1, 1), twos * fives);
    }
}
