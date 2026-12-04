// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IntervalSetJsonConverterTests.Write.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

public partial class IntervalSetJsonConverterTests
{
    /// <summary>
    /// Verifies that the Compact policy writes each piece as the text its
    /// <see cref="Interval{T}.ToString(string?, IFormatProvider?)" /> returns for the invariant culture, so that the set
    /// is written as the serializer writes the array of those strings under each encoder and indentation.
    /// </summary>
    [TestMethod]
    public void Write_WhenPolicyIsCompact_ShouldWriteThePiecesAsTheSerializerWritesTheirInvariantText()
    {
        IntervalSet<double>[] values =
        [
            IntervalSet<double>.Empty,
            IntervalSet<double>.From([Interval<double>.All]),
            IntervalSet<double>.From([Interval<double>.LessThan(-1.5), new Interval<double>(0, 0.1, true, false), Interval<double>.AtLeast(1e300)]),
        ];

        foreach (JsonSerializerOptions options in JsonCompactWriterTests.CompactSerializerOptions())
        {
            foreach (IntervalSet<double> value in values)
            {
                var pieces = new List<string>();
                foreach (Interval<double> piece in value)
                    pieces.Add(piece.ToString(null, CultureInfo.InvariantCulture));

                Assert.AreEqual(JsonSerializer.Serialize(pieces, options), JsonSerializer.Serialize(value, options));
            }
        }
    }
}
