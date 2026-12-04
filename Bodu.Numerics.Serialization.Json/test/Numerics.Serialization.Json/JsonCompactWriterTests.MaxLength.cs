// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.MaxLength.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that the length bound of an integer is never less than its text's length, negative powers of two (whose
    /// magnitude has one bit more than their bit length) among them, and at most two characters more.
    /// </summary>
    [TestMethod]
    public void MaxLength_WhenValueIsAnInteger_ShouldBoundItsTextWithinTwoCharacters()
    {
        foreach (BigInteger value in IntegerEdges().Concat(LongIntegers()).Concat(RandomIntegers(new Random(Seed), 2000, 200)))
        {
            int length = value.ToString(CultureInfo.InvariantCulture).Length;
            long bound = JsonCompactWriter.MaxLength(value);

            Assert.IsTrue(bound >= length && bound <= length + 2, $"{value}: bound {bound}, length {length}");
        }
    }

    /// <summary>
    /// Verifies that the length bound of a decimal is never less than its compact form's length, for points before,
    /// inside and after the digits.
    /// </summary>
    [TestMethod]
    public void MaxLength_WhenValueIsADecimal_ShouldBoundItsText()
    {
        foreach (BigInteger unscaled in IntegerEdges().Concat(LongIntegers().Take(100)))
        {
            foreach (int scale in s_scales)
            {
                var value = new BigDecimal(unscaled, scale);
                int length = value.ToString(null, CultureInfo.InvariantCulture).Length;

                Assert.IsTrue(JsonCompactWriter.MaxLength(value) >= length, $"{value}: bound {JsonCompactWriter.MaxLength(value)}, length {length}");
            }
        }
    }
}
