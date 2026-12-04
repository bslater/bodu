// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.TryFormatFraction.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that a fraction's compact form is formatted, as its <c>ToString</c> text, into a destination of at
    /// least that text's length, and that a shorter destination of every length is reported as too small.
    /// </summary>
    [TestMethod]
    public void TryFormatFraction_WhenDestinationIsShorterOrLongerThanTheText_ShouldSucceedOnlyWhenItFits()
    {
        Fraction<BigInteger>[] fractions =
        [
            default, new(5), new(-5), new(3, 4), new(-7, 2), new(BigInteger.Pow(10, 70) + 1, BigInteger.Pow(3, 100)),
            new(-BigInteger.Pow(2, 500), 1), new(1, BigInteger.Pow(7, 150)), new(long.MinValue, 3),
        ];

        foreach (Fraction<BigInteger> fraction in fractions)
            AssertTryFormatFractionSucceedsOnlyWhenTheTextFits(fraction);

        AssertTryFormatFractionSucceedsOnlyWhenTheTextFits(new Fraction<int>(int.MinValue, 1));
        AssertTryFormatFractionSucceedsOnlyWhenTheTextFits(new Fraction<int>(-17, 4));
        AssertTryFormatFractionSucceedsOnlyWhenTheTextFits(new Fraction<Int128>(Int128.MinValue + 1, Int128.MaxValue));
        AssertTryFormatFractionSucceedsOnlyWhenTheTextFits(new Fraction<char>('z', '\u0003'));
        AssertTryFormatFractionSucceedsOnlyWhenTheTextFits(new Fraction<byte>(255, 254));
    }

    /// <summary>
    /// Asserts that <see cref="JsonCompactWriter.TryFormatFraction{T}(T, T, Span{char}, out int)" /> formats the
    /// <c>ToString</c> text of <paramref name="fraction" /> into a destination of every length from zero to two more
    /// than the text's, succeeding exactly when the text fits.
    /// </summary>
    /// <typeparam name="T">The backing integer type.</typeparam>
    /// <param name="fraction">The fraction to format.</param>
    private static void AssertTryFormatFractionSucceedsOnlyWhenTheTextFits<T>(Fraction<T> fraction)
        where T : IBinaryInteger<T> =>
        AssertTryFormatSucceedsOnlyWhenTheTextFits(
            fraction,
            destination => (JsonCompactWriter.TryFormatFraction(fraction.Numerator, fraction.Denominator, destination, out int written), written));
}
