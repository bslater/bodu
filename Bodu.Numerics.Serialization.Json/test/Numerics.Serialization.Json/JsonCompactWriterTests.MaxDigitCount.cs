// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.MaxDigitCount.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that the digit-count bound of an integer is never less than the number of digits of its magnitude, and
    /// at most two more.
    /// </summary>
    [TestMethod]
    public void MaxDigitCount_WhenValueIsAnInteger_ShouldBoundItsDigitsWithinTwo()
    {
        foreach (BigInteger value in IntegerEdges().Concat(LongIntegers()))
        {
            int digits = BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture).Length;
            long bound = JsonCompactWriter.MaxDigitCount(value);

            Assert.IsTrue(bound >= digits && bound <= digits + 2, $"{value}: bound {bound}, digits {digits}");
        }
    }
}
