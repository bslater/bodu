// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DiscreteIntervalJsonConverterTests.Write.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

public partial class DiscreteIntervalJsonConverterTests
{
    /// <summary>
    /// Verifies that the Compact policy writes the text of the continuous projection's
    /// <see cref="Interval{T}.ToString(string?, IFormatProvider?)" /> for the invariant culture, for empty, unbounded and
    /// long intervals, as the serializer writes that string under each encoder.
    /// </summary>
    [TestMethod]
    public void Write_WhenPolicyIsCompact_ShouldWriteTheInvariantTextOfTheProjectionAsTheSerializerWritesIt()
    {
        DiscreteInterval<long>[] values =
        [
            DiscreteInterval<long>.Closed(long.MinValue, long.MaxValue), DiscreteInterval<long>.Empty, DiscreteInterval<long>.All,
            DiscreteInterval<long>.AtLeast(-5), DiscreteInterval<long>.Singleton(7),
        ];
        DiscreteInterval<BigInteger>[] longValues = [DiscreteInterval<BigInteger>.Closed(-BigInteger.Pow(10, 70), BigInteger.Pow(10, 70))];

        foreach (JsonSerializerOptions options in JsonCompactWriterTests.CompactSerializerOptions())
        {
            foreach (DiscreteInterval<long> value in values)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToInterval().ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));

            foreach (DiscreteInterval<BigInteger> value in longValues)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToInterval().ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));
        }
    }
}
