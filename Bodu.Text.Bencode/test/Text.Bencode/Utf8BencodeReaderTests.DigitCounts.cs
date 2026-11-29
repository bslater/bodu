// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReaderTests.DigitCounts.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text;
using Bodu.Text.Bencode.Reader;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that <see cref="Utf8BencodeReader" /> reads a byte-string length and an integer of every digit count as its
/// decimal text says, measured against <see cref="BigInteger" /> arithmetic, on both sides of the digit counts at
/// which the reader stops accumulating a value as it scans the digits and parses the digits instead.
/// </summary>
public partial class Utf8BencodeReaderTests
{
    /// <summary>The most digits a swept length or integer has.</summary>
    private const int LongestDigitRun = 25;

    /// <summary>
    /// Verifies that an integer within the 64-bit range its sign allows reads as its text says, through each typed
    /// accessor, whatever its digit count.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAnIntegerOfAnyDigitCountIsWithinItsRange_ShouldReadItsValue()
    {
        foreach (string text in CanonicalNumberTexts(negatives: true))
        {
            var value = BigInteger.Parse(text, CultureInfo.InvariantCulture);
            if (value < long.MinValue || value > ulong.MaxValue)
                continue;

            var reader = new Utf8BencodeReader(Encoding.ASCII.GetBytes("li" + text + "ee"));
            Assert.IsTrue(reader.Read(), text);
            Assert.IsTrue(reader.Read(), text);

            string int64 = reader.TryGetInt64(out long signed) ? signed.ToString(CultureInfo.InvariantCulture) : "no";
            string uint64 = reader.TryGetUInt64(out ulong unsigned) ? unsigned.ToString(CultureInfo.InvariantCulture) : "no";
            string int32 = reader.TryGetInt32(out int narrow) ? narrow.ToString(CultureInfo.InvariantCulture) : "no";
            string expected = string.Create(
                CultureInfo.InvariantCulture,
                $"{BencodeTokenType.Integer} {text} {text.Length + 3} {Describe(value, long.MinValue, long.MaxValue)} {Describe(value, ulong.MinValue, ulong.MaxValue)} {Describe(value, int.MinValue, int.MaxValue)}");
            string actual = string.Create(
                CultureInfo.InvariantCulture,
                $"{reader.TokenType} {Encoding.ASCII.GetString(reader.ValueSpan)} {reader.BytesConsumed} {int64} {uint64} {int32}");
            Assert.AreEqual(expected, actual, text);
        }
    }

    /// <summary>
    /// Verifies that an integer outside the 64-bit range its sign allows is rejected at its <c>i</c> with the
    /// out-of-range error, whatever its digit count.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAnIntegerOfAnyDigitCountIsOutsideItsRange_ShouldThrowBencodeFormatException()
    {
        foreach (string text in CanonicalNumberTexts(negatives: true))
        {
            var value = BigInteger.Parse(text, CultureInfo.InvariantCulture);
            if (value >= long.MinValue && value <= ulong.MaxValue)
                continue;

            byte[] data = Encoding.ASCII.GetBytes("li" + text + "ee");
            BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                () =>
                {
                    var reader = new Utf8BencodeReader(data);
                    while (reader.Read())
                    {
                        // Read to the integer, which fails.
                    }
                },
                text);

            Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeIntegerLiteralOutOfRange, ex.Message, text);
            Assert.AreEqual(1, ex.Offset, text);
        }
    }

    /// <summary>
    /// Verifies that a byte string whose length prefix has one to seven digits reads exactly the bytes the prefix
    /// counts.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAByteStringLengthHasAnyDigitCountTheInputHolds_ShouldReadThatManyBytes()
    {
        IEnumerable<int> lengths = Enumerable.Range(0, 301).Concat([999, 1000, 4095, 65536, 99_999, 1_000_000]);
        foreach (int length in lengths)
        {
            string prefix = length.ToString(CultureInfo.InvariantCulture) + ":";
            var data = new byte[1 + prefix.Length + length + 1];
            data[0] = (byte)'l';
            Encoding.ASCII.GetBytes(prefix, data.AsSpan(1));
            data.AsSpan(1 + prefix.Length, length).Fill((byte)'y');
            data[^1] = (byte)'e';

            var reader = new Utf8BencodeReader(data);
            Assert.IsTrue(reader.Read());
            Assert.IsTrue(reader.Read());

            Assert.AreEqual(
                string.Create(CultureInfo.InvariantCulture, $"{BencodeTokenType.ByteString} 1 {1 + prefix.Length + length} {length} True"),
                string.Create(CultureInfo.InvariantCulture, $"{reader.TokenType} {reader.TokenStartIndex} {reader.BytesConsumed} {reader.ValueSpan.Length} {reader.ValueSpan.IndexOfAnyExcept((byte)'y') < 0}"),
                prefix);
        }
    }

    /// <summary>
    /// Verifies that a length prefix whose value exceeds <see cref="int.MaxValue" /> is rejected at the prefix with
    /// the length-too-large error, whatever its digit count.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAByteStringLengthOfAnyDigitCountExceedsInt32_ShouldThrowBencodeFormatException()
    {
        foreach (string text in CanonicalNumberTexts(negatives: false))
        {
            if (BigInteger.Parse(text, CultureInfo.InvariantCulture) <= int.MaxValue)
                continue;

            byte[] data = Encoding.ASCII.GetBytes("l" + text + ":yyyye");
            BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                () =>
                {
                    var reader = new Utf8BencodeReader(data);
                    while (reader.Read())
                    {
                        // Read to the byte string, which fails.
                    }
                },
                text);

            Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeStringLengthTooLarge, ex.Message, text);
            Assert.AreEqual(1, ex.Offset, text);
        }
    }

    /// <summary>
    /// Verifies that a length prefix whose value fits an <see cref="int" /> but counts more bytes than the input holds
    /// is rejected at the prefix with the length-exceeds-input error, whatever its digit count, one byte too many
    /// included.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAByteStringLengthOfAnyDigitCountExceedsTheInput_ShouldThrowBencodeFormatException()
    {
        foreach (string text in CanonicalNumberTexts(negatives: false).Concat(["6", "7", "8"]))
        {
            var value = BigInteger.Parse(text, CultureInfo.InvariantCulture);
            if (value > int.MaxValue || value <= 5)
                continue;

            byte[] data = Encoding.ASCII.GetBytes("l" + text + ":yyyye");
            BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                () =>
                {
                    var reader = new Utf8BencodeReader(data);
                    while (reader.Read())
                    {
                        // Read to the byte string, which fails.
                    }
                },
                text);

            Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeStringLengthExceedsInput, ex.Message, text);
            Assert.AreEqual(1, ex.Offset, text);
        }
    }

    /// <summary>
    /// Lists decimal texts without leading zeros of every digit count up to <see cref="LongestDigitRun" />: for each
    /// count its smallest and largest value and seeded values beginning with 1 and 9, together with the values either
    /// side of the 32- and 64-bit limits.
    /// </summary>
    /// <param name="negatives">Whether to list the negative of each value as well.</param>
    /// <returns>The texts, a negative one with its minus sign.</returns>
    private static IEnumerable<string> CanonicalNumberTexts(bool negatives)
    {
        var random = new Random(1234);
        var values = new List<BigInteger> { 0 };
        for (int digits = 1; digits <= LongestDigitRun; digits++)
        {
            values.Add(BigInteger.Pow(10, digits - 1));
            values.Add(BigInteger.Pow(10, digits) - 1);
            foreach (char lead in "19")
            {
                var text = new StringBuilder().Append(lead);
                for (int i = 1; i < digits; i++)
                    text.Append((char)('0' + random.Next(10)));

                values.Add(BigInteger.Parse(text.ToString(), CultureInfo.InvariantCulture));
            }
        }

        foreach (BigInteger limit in (BigInteger[])[int.MaxValue, uint.MaxValue, long.MaxValue, ulong.MaxValue])
        {
            values.Add(limit - 1);
            values.Add(limit);
            values.Add(limit + 1);
            values.Add(limit + 2);
        }

        foreach (BigInteger value in values)
        {
            yield return value.ToString(CultureInfo.InvariantCulture);
            if (negatives && !value.IsZero)
                yield return "-" + value.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Describes what a typed accessor returns for a value: the value when the accessor's range holds it, otherwise
    /// <c>no</c>.
    /// </summary>
    /// <param name="value">The integer's value.</param>
    /// <param name="minimum">The least value the accessor's type holds.</param>
    /// <param name="maximum">The greatest value the accessor's type holds.</param>
    /// <returns>The value's invariant text, or <c>no</c>.</returns>
    private static string Describe(BigInteger value, BigInteger minimum, BigInteger maximum) =>
        value >= minimum && value <= maximum ? value.ToString(CultureInfo.InvariantCulture) : "no";
}
