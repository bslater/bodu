// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.TryFormatInterval.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that an interval's compact form, of every shape, is formatted, as its <c>ToString</c> text, into a
    /// destination of at least that text's length, and that a shorter destination of every length is reported as too
    /// small.
    /// </summary>
    [TestMethod]
    public void TryFormatInterval_WhenDestinationIsShorterOrLongerThanTheText_ShouldSucceedOnlyWhenItFits()
    {
        Interval<double>[] intervals =
        [
            Interval<double>.Empty, Interval<double>.All, Interval<double>.AtLeast(-0.0), Interval<double>.LessThan(1e-300),
            new(double.NegativeInfinity, double.MaxValue, true, false), new(0.1, 0.30000000000000004, false, true),
        ];

        foreach (Interval<double> interval in intervals)
            AssertTryFormatSucceedsOnlyWhenTheTextFits(interval, destination => (JsonCompactWriter.TryFormatInterval(interval, destination, out int written), written));

        Interval<BigInteger>[] longIntervals =
        [
            Interval<BigInteger>.GreaterThan(-BigInteger.Pow(10, 140)),
            Interval<BigInteger>.AtMost(BigInteger.Pow(2, 400)),
            Interval<BigInteger>.Closed(-BigInteger.Pow(3, 150), BigInteger.Pow(10, 90) - 1),
        ];

        foreach (Interval<BigInteger> interval in longIntervals)
            AssertTryFormatSucceedsOnlyWhenTheTextFits(interval, destination => (JsonCompactWriter.TryFormatInterval(interval, destination, out int written), written));
    }
}
