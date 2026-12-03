// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalJsonConverterTests.Read.cs" company="Bodu Pty. Ltd.">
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
    /// The number of trailing zeros the normalization speed tests give a value: enough that taking them off one division
    /// by ten at a time, as before bslater/bodu#1409, takes over a minute.
    /// </summary>
    private const int ManyZeros = 500_000;

    /// <summary>
    /// The time limit, in milliseconds, of each normalization speed test: many times what reading the value takes, and
    /// a fraction of what taking its zeros off one at a time took.
    /// </summary>
    private const int ManyZerosTimeout = 30_000;

    /// <summary>
    /// Verifies that reading the object form whose unscaled value ends in half a million zeros, at a scale that takes
    /// them all, returns the value quickly rather than taking the zeros off one division by ten at a time
    /// (bslater/bodu#1409).
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Read_WhenObjectUnscaledValueEndsInManyZeros_ShouldReadQuickly()
    {
        string json = "{\"unscaledValue\":1" + new string('0', ManyZeros) + ",\"scale\":"
            + ManyZeros.ToString(CultureInfo.InvariantCulture) + "}";

        Assert.AreEqual(BigDecimal.One, JsonSerializer.Deserialize<BigDecimal>(json, Options()));
    }

    /// <summary>
    /// Verifies that reading the compact form of text whose fraction ends in half a million zeros returns the value
    /// quickly rather than taking the zeros off one division by ten at a time (bslater/bodu#1409).
    /// </summary>
    [TestMethod]
    [Timeout(ManyZerosTimeout)]
    public void Read_WhenCompactTextEndsInManyZeros_ShouldReadQuickly()
    {
        string json = "\"1." + new string('0', ManyZeros) + "\"";

        Assert.AreEqual(BigDecimal.One, JsonSerializer.Deserialize<BigDecimal>(json, Options(NumericsJsonPolicy.Compact)));
    }

    /// <summary>
    /// Verifies that reading the object form with a scale <see cref="BigDecimal" /> does not accept, a canonical scale
    /// above 1,000,000 or a negative scale below -1,000,000, throws <see cref="JsonException" /> wrapping the
    /// constructor's <see cref="ArgumentOutOfRangeException" />, as the converter documents for a value it cannot read
    /// (bslater/bodu#1408).
    /// </summary>
    /// <param name="json">The object form to read.</param>
    [TestMethod]
    [DataRow("{\"unscaledValue\":1,\"scale\":1000001}", DisplayName = "one past the maximum")]
    [DataRow("{\"unscaledValue\":1,\"scale\":2147483647}", DisplayName = "int.MaxValue")]
    [DataRow("{\"unscaledValue\":1,\"scale\":-1000001}", DisplayName = "one past the negative maximum")]
    [DataRow("{\"unscaledValue\":1,\"scale\":-2147483648}", DisplayName = "int.MinValue")]
    public void Read_WhenObjectScaleIsOutOfRange_ShouldThrowJsonException(string json)
    {
        var ex = Assert.ThrowsExactly<JsonException>(() =>
        {
            _ = JsonSerializer.Deserialize<BigDecimal>(json, Options());
        });

        Assert.IsInstanceOfType<ArgumentOutOfRangeException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that reading the compact form of text whose canonical scale exceeds 1,000,000 throws
    /// <see cref="JsonException" />, as for any text <see cref="BigDecimal" /> does not parse (bslater/bodu#1408).
    /// </summary>
    /// <param name="policy">The policy under test.</param>
    [TestMethod]
    [DataRow(NumericsJsonPolicy.Compact)]
    [DataRow(NumericsJsonPolicy.Lenient)]
    public void Read_WhenCompactScaleExceedsMaximum_ShouldThrowJsonException(NumericsJsonPolicy policy)
    {
        Assert.ThrowsExactly<JsonException>(() =>
        {
            _ = JsonSerializer.Deserialize<BigDecimal>("\"1E-2147483647\"", Options(policy));
        });
    }

    /// <summary>
    /// Verifies that reading the object form with a canonical scale of exactly 1,000,000 returns the value, including a
    /// larger scale that the unscaled value's trailing zeros bring down to it.
    /// </summary>
    /// <param name="json">The object form to read.</param>
    [TestMethod]
    [DataRow("{\"unscaledValue\":1,\"scale\":1000000}", DisplayName = "the maximum")]
    [DataRow("{\"unscaledValue\":100000,\"scale\":1000005}", DisplayName = "the maximum once five trailing zeros are taken")]
    public void Read_WhenObjectScaleIsMaximum_ShouldReturnValue(string json)
    {
        BigDecimal value = JsonSerializer.Deserialize<BigDecimal>(json, Options());

        Assert.AreEqual(new BigDecimal(BigInteger.One, 1_000_000), value);
    }
}
