// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalJsonConverterTests.Write.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

public partial class BigDecimalJsonConverterTests
{
    /// <summary>
    /// Verifies that the Compact policy writes the text <see cref="BigDecimal.ToString(string?, IFormatProvider?)" />
    /// returns for the invariant culture, short or longer than the stack buffer, as the serializer writes that string
    /// under each encoder.
    /// </summary>
    [TestMethod]
    public void Write_WhenPolicyIsCompact_ShouldWriteTheInvariantTextAsTheSerializerWritesIt()
    {
        BigDecimal[] values =
        [
            default, new(-1234, 2), new(5, 3), new(BigInteger.Pow(10, 80) + 1, 40), new(-BigInteger.Pow(7, 200), 150),
            new(1, 300),
        ];

        foreach (JsonSerializerOptions options in JsonCompactWriterTests.CompactSerializerOptions())
        {
            foreach (BigDecimal value in values)
                Assert.AreEqual(JsonSerializer.Serialize(value.ToString(null, CultureInfo.InvariantCulture), options), JsonSerializer.Serialize(value, options));
        }
    }
}
