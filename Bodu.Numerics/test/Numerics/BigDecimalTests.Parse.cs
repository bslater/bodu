// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalTests.Parse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Numerics;

public partial class BigDecimalTests
{
    /// <summary>
    /// Verifies that valid decimal, sign, dot-edge, and scientific forms parse to the expected canonical value.
    /// </summary>
    [TestMethod]
    [DataRow("5.", 5L, 0)]
    [DataRow(".5", 5L, 1)]
    [DataRow("+3", 3L, 0)]
    [DataRow("  12.5  ", 125L, 1)]
    [DataRow("1E3", 1000L, 0)]
    [DataRow("1.23E2", 123L, 0)]
    [DataRow("0.000", 0L, 0)]
    public void Parse_WhenValid_ShouldProduceExpectedValue(string text, long expectedUnscaled, int expectedScale)
    {
        BigDecimal value = BigDecimal.Parse(text, CultureInfo.InvariantCulture);

        Assert.AreEqual(BD(expectedUnscaled, expectedScale), value);
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.TryParse(string, IFormatProvider, out BigDecimal)" /> returns false for
    /// malformed input.
    /// </summary>
    [TestMethod]
    [DataRow("abc")]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("1.2.3")]
    [DataRow("1e")]
    [DataRow("1,000")]
    public void TryParse_WhenInvalid_ShouldReturnFalse(string text)
    {
        Assert.IsFalse(BigDecimal.TryParse(text, CultureInfo.InvariantCulture, out _));
    }

    /// <summary>
    /// Verifies that Parse rejects a null argument.
    /// </summary>
    [TestMethod]
    public void Parse_WhenArgumentIsNull_ShouldThrowArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = BigDecimal.Parse((string)null!, CultureInfo.InvariantCulture);
        });
    }

    /// <summary>
    /// Verifies that a very long digit string is parsed from a pooled buffer without overflowing the call stack,
    /// which the previous input-length-sized <c>stackalloc</c> would have done.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParse_WhenInputHasManyDigits_ShouldParseWithoutStackOverflow()
    {
        string manyDigits = new string('9', 2_000_000);

        Assert.IsTrue(BigDecimal.TryParse(manyDigits, CultureInfo.InvariantCulture, out BigDecimal value));
        Assert.AreNotEqual(BigDecimal.Zero, value);
    }

    /// <summary>
    /// Verifies that an extreme positive exponent, which would fold into a huge negative scale and drive an unbounded
    /// <see cref="System.Numerics.BigInteger.Pow(System.Numerics.BigInteger, int)" />, is rejected by
    /// <see cref="BigDecimal.TryParse(string, IFormatProvider, out BigDecimal)" /> rather than exhausting memory.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParse_WhenExponentDrivesUnboundedWidening_ShouldReturnFalse()
    {
        Assert.IsFalse(BigDecimal.TryParse("1e2000000000", CultureInfo.InvariantCulture, out _));
    }

    /// <summary>
    /// Verifies that the single-argument <see cref="BigDecimal.TryParse(string, out BigDecimal)" /> overload delegates
    /// to the provider-based parser, succeeding on valid text and failing (including <see langword="null" />) without
    /// throwing.
    /// </summary>
    [TestMethod]
    public void TryParse_WhenGivenStringOnly_ShouldDelegateToProviderOverload()
    {
        Assert.IsTrue(BigDecimal.TryParse("3.14", out BigDecimal value));
        Assert.AreEqual(new BigDecimal(new System.Numerics.BigInteger(314), 2), value);

        Assert.IsFalse(BigDecimal.TryParse("not a number", out _));
        Assert.IsFalse(BigDecimal.TryParse(null, out _));
    }

    /// <summary>
    /// Verifies that the exponent honors the supplied culture's negative-sign symbol, consistent with the mantissa
    /// sign: a culture whose negative sign is U+2212 must be able to round-trip its own scientific notation.
    /// </summary>
    [TestMethod]
    public void TryParse_WhenCultureUsesNonAsciiNegativeSign_ShouldParseExponentSign()
    {
        var format = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        format.NegativeSign = "−";

        Assert.IsTrue(BigDecimal.TryParse("1e−5", format, out BigDecimal value));
        Assert.AreEqual(new BigDecimal(System.Numerics.BigInteger.One, 5), value);
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.TryParse(string, IFormatProvider, out BigDecimal)" /> returns false for
    /// text whose canonical scale, the fraction digits less the exponent once trailing zeros are taken, exceeds
    /// 1,000,000, as it does for an exponent beyond the negative bound, rather than returning a value whose formatting
    /// and arithmetic grow with its scale (bslater/bodu#1408).
    /// </summary>
    /// <param name="text">The text to parse.</param>
    [TestMethod]
    [DataRow("1e-2147483647", DisplayName = "int.MaxValue")]
    [DataRow("1e-1000001", DisplayName = "one past the maximum")]
    [DataRow("0.1e-1000000", DisplayName = "one past the maximum, with a fraction digit")]
    [DataRow("-25e-1000002", DisplayName = "negative, two past the maximum")]
    [DataRow("1000000e-1000007", DisplayName = "one past the maximum once six trailing zeros are taken")]
    public void TryParse_WhenCanonicalScaleExceedsMaximum_ShouldReturnFalse(string text)
    {
        Assert.IsFalse(BigDecimal.TryParse(text, CultureInfo.InvariantCulture, out BigDecimal value));
        Assert.AreEqual(BigDecimal.Zero, value);
    }

    /// <summary>
    /// Verifies that <see cref="BigDecimal.Parse(string, IFormatProvider)" /> throws <see cref="FormatException" />
    /// for text whose canonical scale exceeds 1,000,000 (bslater/bodu#1408).
    /// </summary>
    [TestMethod]
    public void Parse_WhenCanonicalScaleExceedsMaximum_ShouldThrowFormatException()
    {
        Assert.ThrowsExactly<FormatException>(() =>
        {
            _ = BigDecimal.Parse("1E-2147483647", CultureInfo.InvariantCulture);
        });
    }

    /// <summary>
    /// Verifies that text whose canonical scale is exactly 1,000,000 parses, including text with a larger scale that
    /// trailing zeros bring down to it.
    /// </summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="expectedUnscaled">The expected canonical unscaled value.</param>
    [TestMethod]
    [DataRow("1e-1000000", 1L, DisplayName = "the maximum")]
    [DataRow("-0.5e-999999", -5L, DisplayName = "negative, the maximum, with a fraction digit")]
    [DataRow("100000e-1000005", 1L, DisplayName = "the maximum once five trailing zeros are taken")]
    public void TryParse_WhenCanonicalScaleIsMaximum_ShouldParse(string text, long expectedUnscaled)
    {
        Assert.IsTrue(BigDecimal.TryParse(text, CultureInfo.InvariantCulture, out BigDecimal value));
        Assert.AreEqual(new System.Numerics.BigInteger(expectedUnscaled), value.UnscaledValue);
        Assert.AreEqual(1_000_000, value.Scale);
    }

    /// <summary>
    /// Verifies that text whose digits end in zeros parses to the canonical form, with as many zeros taken off as the
    /// scale, the fraction digits less the exponent, has places for: in the integer part, the fraction or both, with a
    /// negative, zero or positive exponent, and for zero.
    /// </summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="expectedUnscaled">The expected canonical unscaled value.</param>
    /// <param name="expectedScale">The expected canonical scale.</param>
    [TestMethod]
    [DataRow("1.000", 1L, 0)]
    [DataRow("-100.0", -100L, 0)]
    [DataRow("1000E-2", 10L, 0)]
    [DataRow("12000e-2", 120L, 0)]
    [DataRow("1.2300E1", 123L, 1)]
    [DataRow("10.50e-1", 105L, 2)]
    [DataRow("-0.0500", -5L, 2)]
    [DataRow("5000.00e-3", 5L, 0)]
    [DataRow("5000.00e-7", 5L, 4)]
    [DataRow("1000e3", 1_000_000L, 0)]
    [DataRow("0.000", 0L, 0)]
    [DataRow(".000", 0L, 0)]
    [DataRow("0e-5", 0L, 0)]
    public void TryParse_WhenDigitsEndInZeros_ShouldTakeAsManyAsTheScaleAllows(string text, long expectedUnscaled, int expectedScale)
    {
        Assert.IsTrue(BigDecimal.TryParse(text, CultureInfo.InvariantCulture, out BigDecimal value));
        Assert.AreEqual(new System.Numerics.BigInteger(expectedUnscaled), value.UnscaledValue);
        Assert.AreEqual(expectedScale, value.Scale);
    }

    /// <summary>
    /// Verifies that text whose digits end in more zeros than the scale has places for keeps the rest in the unscaled
    /// value: an integer of a million and one zeros written with one fraction digit parses, as the integer, rather than
    /// failing as a value whose scale, had every zero been taken, would be below -1,000,000.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParse_WhenZerosOutnumberTheScale_ShouldKeepTheRestInTheUnscaledValue()
    {
        string text = "1" + new string('0', 1_000_001) + ".0";

        Assert.IsTrue(BigDecimal.TryParse(text, CultureInfo.InvariantCulture, out BigDecimal value));
        Assert.AreEqual(System.Numerics.BigInteger.Pow(10, 1_000_001), value.UnscaledValue);
        Assert.AreEqual(0, value.Scale);
    }

    /// <summary>
    /// Verifies that text whose digits end in half a million zeros, in the fraction or before a negative exponent,
    /// parses quickly, rather than parsing every zero and then taking each off with a division by ten
    /// (bslater/bodu#1409).
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Parse_WhenDigitsEndInManyZeros_ShouldParseQuickly()
    {
        string zeros = new('0', ManyZeros);
        string exponent = (ManyZeros + 2).ToString(CultureInfo.InvariantCulture);

        Assert.AreEqual(BigDecimal.One, BigDecimal.Parse("1." + zeros, CultureInfo.InvariantCulture));
        Assert.AreEqual(BD(-25, 2), BigDecimal.Parse("-25" + zeros + "E-" + exponent, CultureInfo.InvariantCulture));
    }
}
