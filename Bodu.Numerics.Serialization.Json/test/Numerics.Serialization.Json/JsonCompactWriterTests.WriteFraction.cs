// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.WriteFraction.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using Bodu.Test;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that the compact form of a fraction over each built-in integer type, built from every pair of the edge
    /// values of its components, is written exactly as the string its <c>ToString</c> returns was written.
    /// </summary>
    [TestMethod]
    public void WriteFraction_WhenComponentsAreEdgeValues_ForEveryBuiltInIntegerType_ShouldWriteTheTextOfToString()
    {
        BigInteger[] edges =
        [
            0, 1, -1, 2, -2, 3, 7, -7, 10, -10, 99, 100, -128, 255, 65535, int.MaxValue, int.MinValue, uint.MaxValue,
            long.MaxValue, long.MinValue, ulong.MaxValue, (BigInteger)Int128.MaxValue, (BigInteger)Int128.MinValue,
            (BigInteger)UInt128.MaxValue, BigInteger.Pow(10, 38) + 1, -BigInteger.Pow(2, 200),
        ];

        AssertFractionsWriteTheTextOfToString(Saturate<byte>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<sbyte>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<short>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<ushort>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<int>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<uint>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<long>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<ulong>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<nint>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<nuint>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<Int128>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<UInt128>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<char>(edges));
        AssertFractionsWriteTheTextOfToString(Saturate<BigInteger>(edges));
    }

    /// <summary>
    /// Verifies that a fraction over <see cref="BigInteger" /> whose text is around the stack buffer's length, or far
    /// longer, is written exactly as the string its <c>ToString</c> returns was written.
    /// </summary>
    [TestMethod]
    public void WriteFraction_WhenTextIsAroundOrBeyondTheStackBuffer_ShouldWriteTheTextOfToString()
    {
        BigInteger[] denominators = [1, 3, BigInteger.Pow(10, 20) + 1, BigInteger.Pow(3, 61)];
        foreach (BigInteger numerator in LongIntegers())
        {
            foreach (BigInteger denominator in denominators)
                AssertWritesTextOfToString(new Fraction<BigInteger>(numerator, denominator), JsonCompactWriter.WriteFraction);

            AssertWritesTextOfToString(new Fraction<BigInteger>(7, BigInteger.Abs(numerator) + 2), JsonCompactWriter.WriteFraction);
        }

        // Every total length from 120 to 136 characters, split between the two components at many points: a negative
        // power of ten over a run of nines, which share no factor, so the fraction keeps both lengths.
        for (int numeratorDigits = 1; numeratorDigits <= 130; numeratorDigits += 3)
        {
            for (int total = 120; total <= 136; total++)
            {
                int denominatorDigits = total - numeratorDigits - 2;
                if (denominatorDigits < 1)
                    continue;

                BigInteger numerator = -BigInteger.Pow(10, numeratorDigits - 1);
                BigInteger denominator = BigInteger.Pow(10, denominatorDigits) - 1;
                var fraction = new Fraction<BigInteger>(numerator, denominator);
                Assert.AreEqual(total, fraction.ToString(null, CultureInfo.InvariantCulture).Length, $"{numeratorDigits} + {denominatorDigits}");
                AssertWritesTextOfToString(fraction, JsonCompactWriter.WriteFraction);
            }
        }
    }

    /// <summary>
    /// Verifies that seeded random fractions over every built-in integer type are written exactly as the strings
    /// their <c>ToString</c> returns were written.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void WriteFraction_WhenComponentsAreRandom_ForEveryBuiltInIntegerType_ShouldWriteTheTextOfToString()
    {
        var random = new Random(Seed);
        BigInteger[] integers = [.. IntegerEdges(), .. RandomIntegers(random, 2000, 20)];

        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<byte>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<sbyte>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<short>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<ushort>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<int>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<uint>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<long>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<ulong>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<nint>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<nuint>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<Int128>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<UInt128>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<char>(integers));
        AssertRandomFractionsWriteTheTextOfToString(random, Saturate<BigInteger>([.. integers, .. RandomIntegers(random, 300, 120)]));
    }

    /// <summary>
    /// Asserts that <see langword="default" />, every whole number in <paramref name="values" />, and every fraction
    /// of two of them that <typeparamref name="T" /> can hold, are written exactly as the strings their
    /// <c>ToString</c> returns were written.
    /// </summary>
    /// <typeparam name="T">The backing integer type.</typeparam>
    /// <param name="values">The component values.</param>
    private static void AssertFractionsWriteTheTextOfToString<T>(T[] values)
        where T : IBinaryInteger<T>
    {
        AssertWritesTextOfToString(default(Fraction<T>), JsonCompactWriter.WriteFraction);
        foreach (T numerator in values)
        {
            AssertWritesTextOfToString(new Fraction<T>(numerator), JsonCompactWriter.WriteFraction);
            foreach (T denominator in values)
            {
                if (!T.IsZero(denominator) && Fraction<T>.TryCreate(numerator, denominator, out Fraction<T> fraction))
                    AssertWritesTextOfToString(fraction, JsonCompactWriter.WriteFraction);
            }
        }
    }

    /// <summary>
    /// Asserts that 3,000 fractions of seeded random pairs of <paramref name="values" /> that <typeparamref name="T" />
    /// can hold are written exactly as the strings their <c>ToString</c> returns were written.
    /// </summary>
    /// <typeparam name="T">The backing integer type.</typeparam>
    /// <param name="random">The source of randomness.</param>
    /// <param name="values">The component values.</param>
    private static void AssertRandomFractionsWriteTheTextOfToString<T>(Random random, T[] values)
        where T : IBinaryInteger<T>
    {
        for (int i = 0; i < 3000; i++)
        {
            T numerator = values[random.Next(values.Length)];
            T denominator = values[random.Next(values.Length)];
            if (!T.IsZero(denominator) && Fraction<T>.TryCreate(numerator, denominator, out Fraction<T> fraction))
                AssertWritesTextOfToString(fraction, JsonCompactWriter.WriteFraction);
        }
    }
}
