// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.TryFormatComplex.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that a complex value's compact form is formatted, as its <c>ToString</c> text, into a destination of at
    /// least that text's length, and that a shorter destination of every length is reported as too small.
    /// </summary>
    [TestMethod]
    public void TryFormatComplex_WhenDestinationIsShorterOrLongerThanTheText_ShouldSucceedOnlyWhenItFits()
    {
        Complex<double>[] values =
        [
            default, new(3, 4), new(double.NaN, double.NegativeInfinity), new(-0.0, double.Epsilon),
            new(double.MinValue, -2.2250738585072014E-308),
        ];

        foreach (Complex<double> value in values)
            AssertTryFormatSucceedsOnlyWhenTheTextFits(value, destination => (JsonCompactWriter.TryFormatComplex(value, destination, out int written), written));
    }
}
