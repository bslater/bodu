// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.WriteInterval.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;
using System.Runtime.InteropServices;
using Bodu.Test;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>The integer endpoints of the edge sweeps, saturated to each integer type.</summary>
    private static readonly BigInteger[] s_integerEndpoints =
    [
        0, 1, -1, 7, -10, 99, 128, -129, 65536, int.MinValue, long.MaxValue, ulong.MaxValue, (BigInteger)Int128.MinValue,
        (BigInteger)UInt128.MaxValue, BigInteger.Pow(10, 45) - 1,
    ];

    /// <summary>
    /// The character endpoints of the edge sweeps: letters, characters the writer escapes, the empty-set and infinity
    /// symbols, and unpaired surrogates, which the writer rejects.
    /// </summary>
    private static readonly char[] s_characterEndpoints = ['\0', '\u001F', ' ', '"', '/', '\\', '0', 'a', 'z', '\u007F', 'é', '∅', '∞', '\uD800', '\uDC00', '￿'];

    /// <summary>
    /// Verifies that intervals of every shape over each built-in number type, built from the edge values of the
    /// endpoints, are written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    public void WriteInterval_WhenEndpointsAreEdgeValues_ForEveryBuiltInNumberType_ShouldWriteTheTextOfToString()
    {
        AssertIntervalsWriteTheTextOfToString(Saturate<byte>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<sbyte>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<short>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<ushort>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<int>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<uint>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<long>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<ulong>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<nint>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<nuint>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<Int128>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<UInt128>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(Saturate<BigInteger>(s_integerEndpoints));
        AssertIntervalsWriteTheTextOfToString(s_characterEndpoints);
        AssertIntervalsWriteTheTextOfToString(FloatingPointEdges<Half>());
        AssertIntervalsWriteTheTextOfToString(FloatingPointEdges<float>());
        AssertIntervalsWriteTheTextOfToString(FloatingPointEdges<double>());
        AssertIntervalsWriteTheTextOfToString(NFloatEdges());
        AssertIntervalsWriteTheTextOfToString(DecimalEdges());
    }

    /// <summary>
    /// Verifies that an interval over <see cref="BigInteger" /> whose text is around the stack buffer's length, or far
    /// longer, is written exactly as the string its <c>ToString</c> returns was written.
    /// </summary>
    [TestMethod]
    public void WriteInterval_WhenTextIsAroundOrBeyondTheStackBuffer_ForBigInteger_ShouldWriteTheTextOfToString()
    {
        BigInteger[] longValues = LongIntegers();
        foreach (BigInteger value in longValues)
        {
            AssertWritesTextOfToString(Interval<BigInteger>.AtLeast(value), JsonCompactWriter.WriteInterval);
            AssertWritesTextOfToString(Interval<BigInteger>.LessThan(value), JsonCompactWriter.WriteInterval);
            AssertWritesTextOfToString(new Interval<BigInteger>(-BigInteger.Abs(value), BigInteger.Abs(value), true, false), JsonCompactWriter.WriteInterval);
            AssertWritesTextOfToString(new Interval<BigInteger>(7, BigInteger.Abs(value), false, true), JsonCompactWriter.WriteInterval);
        }

        // Every total length from 120 to 136 characters, split between the two endpoints at many points.
        for (int lowerDigits = 1; lowerDigits <= 130; lowerDigits += 3)
        {
            for (int total = 120; total <= 136; total++)
            {
                int upperDigits = total - lowerDigits - 5;
                if (upperDigits < 1)
                    continue;

                var interval = Interval<BigInteger>.Closed(-BigInteger.Pow(10, lowerDigits - 1), BigInteger.Pow(10, upperDigits) - 1);
                Assert.AreEqual(total, interval.ToString(null, System.Globalization.CultureInfo.InvariantCulture).Length, $"{lowerDigits} + {upperDigits}");
                AssertWritesTextOfToString(interval, JsonCompactWriter.WriteInterval);
            }
        }
    }

    /// <summary>
    /// Verifies that intervals over endpoint types outside the built-in number types, whose text is not composed in
    /// place, are written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    public void WriteInterval_WhenEndpointTypeIsNotBuiltIn_ShouldWriteTheTextOfToString()
    {
        AssertIntervalsWriteTheTextOfToString(new[] { Fraction<int>.Zero, new Fraction<int>(-3, 4), new Fraction<int>(int.MaxValue, 7) });
        AssertIntervalsWriteTheTextOfToString(new[] { new BigDecimal(0), new BigDecimal(-125, 2), new BigDecimal(BigInteger.Pow(10, 140) + 1, 70) });
        AssertIntervalsWriteTheTextOfToString(new[] { new Fraction<BigInteger>(BigInteger.Pow(10, 90) + 1, BigInteger.Pow(3, 70)) });
    }

    /// <summary>
    /// Verifies that seeded random intervals over every built-in number type are written exactly as the strings their
    /// <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void WriteInterval_WhenEndpointsAreRandom_ForEveryBuiltInNumberType_ShouldWriteTheTextOfToString()
    {
        var random = new Random(Seed);
        BigInteger[] integers = [.. IntegerEdges(), .. RandomIntegers(random, 2000, 20)];
        double[] doubles = [.. FloatingPointEdges<double>(), .. RandomDoubles(random, 3000)];

        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<byte>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<sbyte>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<short>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<ushort>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<int>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<uint>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<long>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<ulong>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<nint>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<nuint>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<Int128>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<UInt128>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<BigInteger>([.. integers, .. RandomIntegers(random, 300, 120)]));
        AssertRandomIntervalsWriteTheTextOfToString(random, Saturate<char>(integers));
        AssertRandomIntervalsWriteTheTextOfToString(random, doubles.Select(value => (Half)value).ToArray());
        AssertRandomIntervalsWriteTheTextOfToString(random, doubles.Select(value => (float)value).ToArray());
        AssertRandomIntervalsWriteTheTextOfToString(random, doubles);
        AssertRandomIntervalsWriteTheTextOfToString(random, doubles.Select(value => new NFloat(value)).ToArray());
        AssertRandomIntervalsWriteTheTextOfToString(random, [.. DecimalEdges(), .. RandomDecimals(random, 3000)]);
    }

    /// <summary>
    /// Verifies that the single-point interval of every <see cref="char" />, unpaired surrogates included, is written
    /// exactly as the string its <c>ToString</c> returns was written, or fails as writing that string failed.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void WriteInterval_WhenEndpointIsAnyCharacter_ForChar_ShouldWriteTheTextOfToString()
    {
        for (int value = char.MinValue; value <= char.MaxValue; value++)
            AssertWritesTextOfToString(Interval<char>.Closed((char)value, (char)value), JsonCompactWriter.WriteInterval);
    }

    /// <summary>
    /// Asserts that the empty, unbounded and default intervals, every half-bounded interval at an endpoint in
    /// <paramref name="endpoints" />, and every interval of every inclusion between two of the first fourteen of them,
    /// are written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    /// <typeparam name="T">The endpoint type.</typeparam>
    /// <param name="endpoints">The endpoint values; NaN is skipped, since no interval holds it.</param>
    /// <remarks>
    /// The half-bounded intervals write every endpoint's text; the pairs, fewer so that the sweep stays fast, write
    /// every combination of brackets around two endpoints.
    /// </remarks>
    private static void AssertIntervalsWriteTheTextOfToString<T>(T[] endpoints)
        where T : INumber<T>
    {
        AssertWritesTextOfToString(Interval<T>.Empty, JsonCompactWriter.WriteInterval);
        AssertWritesTextOfToString(Interval<T>.All, JsonCompactWriter.WriteInterval);
        AssertWritesTextOfToString(default(Interval<T>), JsonCompactWriter.WriteInterval);

        T[] values = endpoints.Where(value => !T.IsNaN(value)).ToArray();
        foreach (T value in values)
        {
            AssertWritesTextOfToString(Interval<T>.AtLeast(value), JsonCompactWriter.WriteInterval);
            AssertWritesTextOfToString(Interval<T>.GreaterThan(value), JsonCompactWriter.WriteInterval);
            AssertWritesTextOfToString(Interval<T>.AtMost(value), JsonCompactWriter.WriteInterval);
            AssertWritesTextOfToString(Interval<T>.LessThan(value), JsonCompactWriter.WriteInterval);
        }

        foreach (T lower in values.Take(14))
        {
            foreach (T upper in values.Take(14))
            {
                for (int inclusion = 0; inclusion < 4; inclusion++)
                    AssertWritesTextOfToString(new Interval<T>(lower, upper, (inclusion & 1) != 0, (inclusion & 2) != 0), JsonCompactWriter.WriteInterval);
            }
        }
    }

    /// <summary>
    /// Asserts that 3,000 intervals of seeded random shapes over endpoints drawn from <paramref name="endpoints" /> are
    /// written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    /// <typeparam name="T">The endpoint type.</typeparam>
    /// <param name="random">The source of randomness.</param>
    /// <param name="endpoints">The endpoint values; NaN is skipped, since no interval holds it.</param>
    private static void AssertRandomIntervalsWriteTheTextOfToString<T>(Random random, T[] endpoints)
        where T : INumber<T>
    {
        T[] values = endpoints.Where(value => !T.IsNaN(value)).ToArray();
        for (int i = 0; i < 3000; i++)
        {
            T lower = values[random.Next(values.Length)];
            T upper = values[random.Next(values.Length)];
            Interval<T> interval = random.Next(6) switch
            {
                0 => Interval<T>.AtLeast(lower),
                1 => Interval<T>.LessThan(upper),
                _ => new Interval<T>(T.Min(lower, upper), T.Max(lower, upper), random.Next(2) == 0, random.Next(2) == 0),
            };

            AssertWritesTextOfToString(interval, JsonCompactWriter.WriteInterval);
        }
    }
}
