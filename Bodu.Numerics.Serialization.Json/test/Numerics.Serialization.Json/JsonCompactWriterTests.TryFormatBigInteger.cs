// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.TryFormatBigInteger.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that integers either side of the range of <see cref="long" />, which is formatted as a
    /// <see cref="long" />, are formatted as the text <see cref="BigInteger.ToString(IFormatProvider)" /> returns, and
    /// reported as too long for a destination one character short.
    /// </summary>
    [TestMethod]
    public void TryFormatBigInteger_WhenValueIsEitherSideOfTheLongRange_ShouldWriteTheTextOfToString()
    {
        BigInteger[] values =
        [
            0, 1, -1, long.MaxValue, (BigInteger)long.MaxValue + 1, long.MinValue, (BigInteger)long.MinValue - 1,
            ulong.MaxValue, -(BigInteger)ulong.MaxValue, int.MinValue, (BigInteger)int.MinValue - 1, BigInteger.Pow(10, 40),
        ];

        foreach (BigInteger value in values)
        {
            string expected = value.ToString(CultureInfo.InvariantCulture);
            char[] destination = new char[expected.Length];

            Assert.IsTrue(JsonCompactWriter.TryFormatBigInteger(value, destination, out int written), expected);
            Assert.AreEqual(expected, new string(destination, 0, written));
            Assert.IsFalse(JsonCompactWriter.TryFormatBigInteger(value, destination.AsSpan(1), out written), expected);
        }
    }
}
