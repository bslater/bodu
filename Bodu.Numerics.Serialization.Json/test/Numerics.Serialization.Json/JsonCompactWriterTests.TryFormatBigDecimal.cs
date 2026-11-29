// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.TryFormatBigDecimal.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that a decimal's compact form, with the point before, inside and after its digits, is formatted, as its
    /// <c>ToString</c> text, into a destination of at least that text's length, and that a shorter destination of every
    /// length is reported as too small.
    /// </summary>
    [TestMethod]
    public void TryFormatBigDecimal_WhenDestinationIsShorterOrLongerThanTheText_ShouldSucceedOnlyWhenItFits()
    {
        BigDecimal[] values =
        [
            default, new(7), new(-7), new(1234, 2), new(-1234, 4), new(-1234, 7), new(5, 1), new(-5, 1),
            new(BigInteger.Pow(10, 130) - 1, 65), new(-BigInteger.Pow(3, 200), 300), new(1, 140),
        ];

        foreach (BigDecimal value in values)
            AssertTryFormatSucceedsOnlyWhenTheTextFits(value, destination => (JsonCompactWriter.TryFormatBigDecimal(value, destination, out int written), written));
    }
}
