// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonNumberWriterTests.WriteNumberValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;
using System.Runtime.InteropServices;
using Bodu.Test;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonNumberWriterTests
{
    /// <summary>
    /// Verifies that a <see cref="BigInteger" /> whose text is around the stack buffer's 128 bytes, or far longer, and
    /// is now formatted into a pooled array, is written exactly as before.
    /// </summary>
    [TestMethod]
    public void WriteNumberValue_WhenTextIsAroundOrBeyondTheStackBuffer_ForBigInteger_ShouldWriteAsBefore()
    {
        var values = new List<BigInteger>(JsonCompactWriterTests.LongIntegers());
        for (int digits = 120; digits <= 140; digits++)
        {
            BigInteger power = BigInteger.Pow(10, digits - 1);
            values.AddRange([power, (power * 10) - 1, -power, 1 - (power * 10), power + 12345]);
        }

        AssertWritesAsBefore(values);
    }

    /// <summary>
    /// Verifies that a <see cref="BigInteger" /> either side of the range of <see cref="long" />, which is now written
    /// as that <see cref="long" />, is written exactly as before.
    /// </summary>
    [TestMethod]
    public void WriteNumberValue_WhenValueIsEitherSideOfTheLongRange_ForBigInteger_ShouldWriteAsBefore()
    {
        BigInteger[] values =
        [
            0, 1, -1, int.MaxValue, (BigInteger)int.MaxValue + 1, int.MinValue, (BigInteger)int.MinValue - 1, long.MaxValue,
            (BigInteger)long.MaxValue + 1, long.MinValue, (BigInteger)long.MinValue - 1, ulong.MaxValue, -(BigInteger)ulong.MaxValue,
        ];

        AssertWritesAsBefore(values);
    }

    /// <summary>
    /// Verifies that edge values of every component type the converters write, the non-finite floating-point values
    /// and the numeric types of this library among them, are written exactly as before.
    /// </summary>
    [TestMethod]
    public void WriteNumberValue_WhenValueIsAnEdgeValue_ForEveryComponentType_ShouldWriteAsBefore()
    {
        BigInteger[] integers = JsonCompactWriterTests.IntegerEdges();

        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<byte>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<sbyte>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<short>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<ushort>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<int>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<uint>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<long>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<ulong>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<nint>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<nuint>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<Int128>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<UInt128>(integers));
        AssertWritesAsBefore(JsonCompactWriterTests.Saturate<char>(integers.Where(value => value >= 0 && value < 256)));
        AssertWritesAsBefore(integers);
        AssertWritesAsBefore(JsonCompactWriterTests.FloatingPointEdges<Half>());
        AssertWritesAsBefore(JsonCompactWriterTests.FloatingPointEdges<float>());
        AssertWritesAsBefore(JsonCompactWriterTests.FloatingPointEdges<double>());
        AssertWritesAsBefore(JsonCompactWriterTests.NFloatEdges());
        AssertWritesAsBefore(JsonCompactWriterTests.DecimalEdges());
        AssertWritesAsBefore(new[] { new BigDecimal(-125, 2), new BigDecimal(BigInteger.Pow(10, 140) + 1, 70) });
        AssertWritesAsBefore(new[] { new Fraction<int>(-3, 4) });
        AssertWritesAsBefore(new[] { new Fraction<BigInteger>(BigInteger.Pow(10, 90) + 1, BigInteger.Pow(3, 70)) });
    }

    /// <summary>
    /// Verifies that seeded random <see cref="BigInteger" /> values of up to 400 bytes are written exactly as before.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void WriteNumberValue_WhenValueIsRandom_ForBigInteger_ShouldWriteAsBefore() =>
        AssertWritesAsBefore(JsonCompactWriterTests.RandomIntegers(new Random(20261129), 20_000, 400));
}
