// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.TryFormatInteger.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;

namespace Bodu.Numerics.Serialization.Json;

public partial class JsonCompactWriterTests
{
    /// <summary>
    /// Verifies that a <see cref="char" /> component is formatted as the code of the character, which is the text of
    /// the <see cref="BigInteger" /> it converts to, rather than as the character its own <c>TryFormat</c> writes.
    /// </summary>
    [TestMethod]
    public void TryFormatInteger_WhenTypeIsChar_ShouldWriteTheCodeRatherThanTheCharacter()
    {
        foreach (char value in new[] { '\0', '7', 'A', '∅', '￿' })
        {
            char[] destination = new char[8];

            Assert.IsTrue(JsonCompactWriter.TryFormatInteger(value, destination, out int written));
            Assert.AreEqual(BigInteger.CreateChecked(value).ToString(CultureInfo.InvariantCulture), new string(destination, 0, written));
        }
    }

    /// <summary>
    /// Verifies that every built-in integer type, at its extremes, is formatted as the text of the
    /// <see cref="BigInteger" /> it converts to.
    /// </summary>
    [TestMethod]
    public void TryFormatInteger_WhenValueIsAnExtreme_ForEveryBuiltInIntegerType_ShouldWriteTheTextOfItsBigInteger()
    {
        AssertIntegersFormatAsTheirBigInteger(Saturate<byte>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<sbyte>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<short>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<ushort>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<int>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<uint>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<long>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<ulong>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<nint>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<nuint>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<Int128>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<UInt128>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(Saturate<char>(IntegerEdges()));
        AssertIntegersFormatAsTheirBigInteger(IntegerEdges());
    }

    /// <summary>
    /// Asserts that each of <paramref name="values" /> is formatted as the text of the <see cref="BigInteger" /> it
    /// converts to.
    /// </summary>
    /// <typeparam name="T">The integer type.</typeparam>
    /// <param name="values">The values to format.</param>
    private static void AssertIntegersFormatAsTheirBigInteger<T>(T[] values)
        where T : IBinaryInteger<T>
    {
        char[] destination = new char[JsonCompactWriter.StackBufferLength];
        foreach (T value in values)
        {
            string expected = BigInteger.CreateChecked(value).ToString(CultureInfo.InvariantCulture);

            Assert.IsTrue(JsonCompactWriter.TryFormatInteger(value, destination, out int written), $"{typeof(T).Name} {expected}");
            Assert.AreEqual(expected, new string(destination, 0, written), typeof(T).Name);
        }
    }
}
