// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ComplexJsonConverterTests.Write.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

public partial class ComplexJsonConverterTests
{
    /// <summary>
    /// Verifies that the Compact policy writes the text <see cref="Complex{T}.ToString(string?, IFormatProvider?)" />
    /// returns for the invariant culture, with non-finite and signed-zero components, as the serializer writes that
    /// string under each encoder.
    /// </summary>
    [TestMethod]
    public void Write_WhenPolicyIsCompact_ShouldWriteTheInvariantTextAsTheSerializerWritesIt()
    {
        Complex<double>[] values = [default, new(3, 4), new(double.NaN, double.NegativeInfinity), new(-0.0, double.MaxValue)];
        Complex<float>[] singles = [new(1.1f, -2.5f), new(float.PositiveInfinity, -0.0f)];

        foreach (JsonSerializerOptions options in JsonCompactWriterTests.CompactSerializerOptions())
        {
            foreach (Complex<double> value in values)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));

            foreach (Complex<float> value in singles)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));
        }
    }
}
