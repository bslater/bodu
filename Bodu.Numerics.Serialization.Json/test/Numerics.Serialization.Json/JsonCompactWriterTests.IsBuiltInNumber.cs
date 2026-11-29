// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.IsBuiltInNumber.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Bodu.Test;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that the nineteen number types of the BCL are the ones whose text is formatted in place, and that the
    /// numeric types of this library, and a non-numeric type, are not.
    /// </summary>
    [TestMethod]
    public void IsBuiltInNumber_WhenTypeIsOrIsNotABuiltInNumberType_ShouldReportWhichItIs()
    {
        bool[] builtIn =
        [
            JsonCompactWriter.IsBuiltInNumber<byte>(), JsonCompactWriter.IsBuiltInNumber<sbyte>(), JsonCompactWriter.IsBuiltInNumber<short>(),
            JsonCompactWriter.IsBuiltInNumber<ushort>(), JsonCompactWriter.IsBuiltInNumber<int>(), JsonCompactWriter.IsBuiltInNumber<uint>(),
            JsonCompactWriter.IsBuiltInNumber<long>(), JsonCompactWriter.IsBuiltInNumber<ulong>(), JsonCompactWriter.IsBuiltInNumber<nint>(),
            JsonCompactWriter.IsBuiltInNumber<nuint>(), JsonCompactWriter.IsBuiltInNumber<Int128>(), JsonCompactWriter.IsBuiltInNumber<UInt128>(),
            JsonCompactWriter.IsBuiltInNumber<char>(), JsonCompactWriter.IsBuiltInNumber<BigInteger>(), JsonCompactWriter.IsBuiltInNumber<Half>(),
            JsonCompactWriter.IsBuiltInNumber<float>(), JsonCompactWriter.IsBuiltInNumber<double>(), JsonCompactWriter.IsBuiltInNumber<decimal>(),
            JsonCompactWriter.IsBuiltInNumber<NFloat>(),
        ];
        bool[] notBuiltIn =
        [
            JsonCompactWriter.IsBuiltInNumber<Fraction<int>>(), JsonCompactWriter.IsBuiltInNumber<BigDecimal>(),
            JsonCompactWriter.IsBuiltInNumber<Complex<double>>(), JsonCompactWriter.IsBuiltInNumber<System.Numerics.Complex>(),
            JsonCompactWriter.IsBuiltInNumber<string>(),
        ];

        Assert.IsTrue(builtIn.All(value => value));
        Assert.IsFalse(notBuiltIn.Any(value => value));
    }

    /// <summary>
    /// Verifies the premise the list rests on: for every listed type, formatting a value into characters with no format
    /// and the invariant culture writes exactly the text its <c>ToString</c> returns, for every value of the 8- and
    /// 16-bit types and of <see cref="Half" />, and for edge and seeded random values of the wider types.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    public void IsBuiltInNumber_WhenTypeIsListed_ShouldFormatSpansAsToStringFormatsStrings()
    {
        var random = new Random(Seed);

        for (int value = byte.MinValue; value <= byte.MaxValue; value++)
            AssertSpanTextIsToStringText((byte)value);
        for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
            AssertSpanTextIsToStringText((sbyte)value);
        for (int value = short.MinValue; value <= short.MaxValue; value++)
        {
            AssertSpanTextIsToStringText((short)value);
            AssertSpanTextIsToStringText(BitConverter.Int16BitsToHalf((short)value));
        }

        for (int value = ushort.MinValue; value <= ushort.MaxValue; value++)
        {
            AssertSpanTextIsToStringText((ushort)value);
            AssertSpanTextIsToStringText((char)value);
        }

        BigInteger[] integers = [.. IntegerEdges(), .. RandomIntegers(random, 200_000, 17)];
        AssertSpanTextIsToStringText(Saturate<int>(integers));
        AssertSpanTextIsToStringText(Saturate<uint>(integers));
        AssertSpanTextIsToStringText(Saturate<long>(integers));
        AssertSpanTextIsToStringText(Saturate<ulong>(integers));
        AssertSpanTextIsToStringText(Saturate<nint>(integers));
        AssertSpanTextIsToStringText(Saturate<nuint>(integers));
        AssertSpanTextIsToStringText(Saturate<Int128>(integers));
        AssertSpanTextIsToStringText(Saturate<UInt128>(integers));
        AssertSpanTextIsToStringText([.. integers, .. LongIntegers(), .. RandomIntegers(random, 20_000, 400)]);

        double[] doubles = [.. FloatingPointEdges<double>(), .. RandomDoubles(random, 200_000)];
        AssertSpanTextIsToStringText(doubles);
        AssertSpanTextIsToStringText(doubles.Select(value => new NFloat(value)).ToArray());
        AssertSpanTextIsToStringText([.. FloatingPointEdges<float>(), .. doubles.Select(value => BitConverter.Int32BitsToSingle((int)BitConverter.DoubleToInt64Bits(value)))]);
        AssertSpanTextIsToStringText([.. DecimalEdges(), .. RandomDecimals(random, 200_000)]);
    }

    /// <summary>
    /// Asserts that formatting each of <paramref name="values" /> into characters, with no format and the invariant
    /// culture, writes exactly the text its <c>ToString</c> returns.
    /// </summary>
    /// <typeparam name="T">The number type.</typeparam>
    /// <param name="values">The values to format.</param>
    private static void AssertSpanTextIsToStringText<T>(params T[] values)
        where T : ISpanFormattable
    {
        Span<char> buffer = stackalloc char[JsonCompactWriter.StackBufferLength];
        foreach (T value in values)
        {
            string expected = value.ToString(null, CultureInfo.InvariantCulture);
            char[]? array = expected.Length > buffer.Length ? new char[expected.Length] : null;
            Span<char> destination = array ?? buffer;

            Assert.IsTrue(value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture), $"{typeof(T).Name} {expected}");
            if (!destination[..written].SequenceEqual(expected))
                Assert.Fail($"{typeof(T).Name}: expected {expected}, formatted {destination[..written].ToString()}");
        }
    }
}
