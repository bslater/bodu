// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FractionJsonConverterTests.Write.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

public partial class FractionJsonConverterTests
{
    /// <summary>
    /// Verifies that the Compact policy writes the text <see cref="Fraction{T}.ToString(string?, IFormatProvider?)" />
    /// returns for the invariant culture, short or longer than the stack buffer, as the serializer writes that string
    /// under each encoder.
    /// </summary>
    [TestMethod]
    public void Write_WhenPolicyIsCompact_ShouldWriteTheInvariantTextAsTheSerializerWritesIt()
    {
        Fraction<int>[] values = [default, new(-3, 4), new(int.MinValue, 1), new(int.MaxValue, int.MaxValue - 1)];
        Fraction<BigInteger>[] longValues = [new(-BigInteger.Pow(10, 100) - 1, BigInteger.Pow(3, 90)), new(BigInteger.Pow(2, 2000), 1)];

        foreach (JsonSerializerOptions options in JsonCompactWriterTests.CompactSerializerOptions())
        {
            foreach (Fraction<int> value in values)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));

            foreach (Fraction<BigInteger> value in longValues)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));
        }
    }
}
