// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.WriteComplex.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;
using System.Runtime.InteropServices;
using Bodu.Test;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that complex values over each built-in floating-point type, built from every pair of edge values (NaN,
    /// the infinities and the signed zeros among them), are written exactly as the strings their <c>ToString</c>
    /// returns were written.
    /// </summary>
    [TestMethod]
    public void WriteComplex_WhenComponentsAreEdgeValues_ForEveryBuiltInFloatingPointType_ShouldWriteTheTextOfToString()
    {
        AssertComplexValuesWriteTheTextOfToString(FloatingPointEdges<Half>());
        AssertComplexValuesWriteTheTextOfToString(FloatingPointEdges<float>());
        AssertComplexValuesWriteTheTextOfToString(FloatingPointEdges<double>());
        AssertComplexValuesWriteTheTextOfToString(NFloatEdges());
    }

    /// <summary>
    /// Verifies that complex values whose components are seeded random bit patterns of each built-in floating-point
    /// type, and every <see cref="Half" /> value, are written exactly as the strings their <c>ToString</c> returns were
    /// written.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void WriteComplex_WhenComponentsAreRandom_ForEveryBuiltInFloatingPointType_ShouldWriteTheTextOfToString()
    {
        var random = new Random(Seed);
        for (int i = 0; i < 5000; i++)
        {
            AssertWritesTextOfToString(new Complex<float>(BitConverter.Int32BitsToSingle(random.Next(int.MinValue, int.MaxValue)), BitConverter.Int32BitsToSingle(random.Next())), JsonCompactWriter.WriteComplex);
            AssertWritesTextOfToString(new Complex<double>(BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue)), BitConverter.Int64BitsToDouble(random.NextInt64())), JsonCompactWriter.WriteComplex);
            AssertWritesTextOfToString(new Complex<NFloat>(new NFloat(BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue))), new NFloat(random.NextDouble())), JsonCompactWriter.WriteComplex);
        }

        for (int bits = short.MinValue; bits <= short.MaxValue; bits++)
        {
            Half value = BitConverter.Int16BitsToHalf((short)bits);
            AssertWritesTextOfToString(new Complex<Half>(value, -value), JsonCompactWriter.WriteComplex);
        }
    }

    /// <summary>
    /// Asserts that the complex value of every pair of <paramref name="components" /> is written exactly as the string
    /// its <c>ToString</c> returns was written.
    /// </summary>
    /// <typeparam name="T">The floating-point component type.</typeparam>
    /// <param name="components">The component values.</param>
    private static void AssertComplexValuesWriteTheTextOfToString<T>(T[] components)
        where T : IFloatingPointIeee754<T>
    {
        AssertWritesTextOfToString(default(Complex<T>), JsonCompactWriter.WriteComplex);
        foreach (T real in components)
        {
            foreach (T imaginary in components)
                AssertWritesTextOfToString(new Complex<T>(real, imaginary), JsonCompactWriter.WriteComplex);
        }
    }
}
