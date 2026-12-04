// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlScalarResolverTests.Resolve.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="YamlScalarResolver.Resolve" />: the floats against the value
/// <see cref="double.Parse(string, NumberStyles, IFormatProvider?)" /> gives them, and every spelling, numeric or not,
/// against the resolver it replaced, under both schemas.
/// </summary>
public partial class YamlScalarResolverTests
{
    /// <summary>
    /// Verifies that a decimal float resolves, under either schema, to the value
    /// <see cref="double.Parse(string, NumberStyles, IFormatProvider?)" /> gives its text: within and beyond 2^53 and
    /// 10^22, subnormal, overflowing, signed, and with or without its integer part, fraction or exponent.
    /// </summary>
    /// <param name="text">The float's text.</param>
    [TestMethod]
    [DataRow("87.125")]
    [DataRow("0.3125")]
    [DataRow("12.5")]
    [DataRow("-12.5")]
    [DataRow("+12.5")]
    [DataRow("0.1")]
    [DataRow("0.0")]
    [DataRow("-0.0")]
    [DataRow("+0.0")]
    [DataRow("-0e0")]
    [DataRow(".5")]
    [DataRow("-.5")]
    [DataRow("+.5")]
    [DataRow("5.")]
    [DataRow("-5.")]
    [DataRow("1.e5")]
    [DataRow("1e5")]
    [DataRow("1E5")]
    [DataRow("1e+5")]
    [DataRow("1E-5")]
    [DataRow("-1.5e-3")]
    [DataRow("007.5")]
    [DataRow("1e05")]
    [DataRow("1e0001")]
    [DataRow("9007199254740991.0")]
    [DataRow("9007199254740992.0")]
    [DataRow("9007199254740993.0")]
    [DataRow("900719925474099.3")]
    [DataRow("900719925474099.25")]
    [DataRow("4503599627370497.5")]
    [DataRow("1e22")]
    [DataRow("1e23")]
    [DataRow("3e22")]
    [DataRow("3e23")]
    [DataRow("8.5e22")]
    [DataRow("9.999999999999999e22")]
    [DataRow("1e-22")]
    [DataRow("1e-23")]
    [DataRow("3e-22")]
    [DataRow("3e-23")]
    [DataRow("123456789012345678.9")]
    [DataRow("1234567890123456789.0")]
    [DataRow("0.000000000000000000001")]
    [DataRow("0.1000000000000000055511151231257827021181583404541015625")]
    [DataRow("4.9e-324")]
    [DataRow("2.2250738585072011e-308")]
    [DataRow("2.2250738585072014e-308")]
    [DataRow("1.7976931348623157e308")]
    [DataRow("1.7976931348623159e308")]
    [DataRow("1e400")]
    [DataRow("-1e400")]
    [DataRow("1e-400")]
    [DataRow("1e999")]
    public void Resolve_WhenDecimalFloat_ShouldReadTheValueDoubleParseGives(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        long expected = ParsedBits(text);
        foreach (YamlSpecVersion version in s_versions)
        {
            Assert.AreEqual(YamlValueKind.Float, YamlScalarResolver.Resolve(utf8, version, out long bits), $"The kind of '{text}' under {version}.");
            Assert.AreEqual(expected, bits, $"The payload of '{text}' under {version}.");
        }
    }

    /// <summary>
    /// Verifies that a spelling that is not a plain decimal float, though it looks like a number or part of one,
    /// resolves under either schema exactly as the replaced resolver resolves it: a malformed fraction or exponent, a
    /// sign out of place, a digit separator, a radix prefix, the special floats, an integer at the edges of the 64-bit
    /// range, and text around a number.
    /// </summary>
    /// <param name="text">The scalar's text.</param>
    [TestMethod]
    [DataRow("1e")]
    [DataRow("1e+")]
    [DataRow("1E-")]
    [DataRow("1.2.3")]
    [DataRow("1e5e5")]
    [DataRow("1e5.5")]
    [DataRow("+-1")]
    [DataRow("--1")]
    [DataRow("-+1.5")]
    [DataRow("1-2")]
    [DataRow("1.5-2")]
    [DataRow("1+")]
    [DataRow(".")]
    [DataRow("+.")]
    [DataRow("-.")]
    [DataRow(".e5")]
    [DataRow("-.e5")]
    [DataRow("e5")]
    [DataRow("-e5")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow("1_000.5")]
    [DataRow("1_000")]
    [DataRow("1__5")]
    [DataRow("_1.5")]
    [DataRow("-_1.5")]
    [DataRow("._5")]
    [DataRow("1._5")]
    [DataRow("1.5_")]
    [DataRow("1e1_0")]
    [DataRow("1_e5")]
    [DataRow("0x1e5")]
    [DataRow("0x1E")]
    [DataRow("0xe")]
    [DataRow("0o17")]
    [DataRow("0o1e5")]
    [DataRow("0b101")]
    [DataRow("0b1.1")]
    [DataRow("+0x1")]
    [DataRow("-0o7")]
    [DataRow("0e5")]
    [DataRow("0.")]
    [DataRow("00")]
    [DataRow("01")]
    [DataRow("012")]
    [DataRow("09")]
    [DataRow("09.5")]
    [DataRow(".inf")]
    [DataRow("-.Inf")]
    [DataRow("+.INF")]
    [DataRow(".nan")]
    [DataRow("+.nan")]
    [DataRow(".NaN")]
    [DataRow("-.NAN")]
    [DataRow("1.5 ")]
    [DataRow("1.5\t")]
    [DataRow("1,5")]
    [DataRow("1.5f")]
    [DataRow("1.5d")]
    [DataRow("1.5m")]
    [DataRow("0.5e")]
    [DataRow("Infinity")]
    [DataRow("NaN")]
    [DataRow("1.0.0")]
    [DataRow("12:30")]
    [DataRow("190:20:30")]
    [DataRow("1.5é")]
    [DataRow("9223372036854775807")]
    [DataRow("9223372036854775808")]
    [DataRow("-9223372036854775808")]
    [DataRow("-9223372036854775809")]
    [DataRow("99999999999999999999")]
    [DataRow("1234567890123456789")]
    [DataRow("123456789012345678")]
    public void Resolve_WhenSpellingIsNotAPlainDecimalFloat_ShouldResolveAsTheReplacedResolver(string text)
    {
        foreach (YamlSpecVersion version in s_versions)
            AssertResolvesAsReference(text, version);
    }

    /// <summary>
    /// Verifies that a date, a time or a date-time, whose digits a number's would be but for a byte no number holds,
    /// stays a string under either schema.
    /// </summary>
    /// <param name="text">The scalar's text.</param>
    [TestMethod]
    [DataRow("2025-04-01T09:30:15.0000000+10:00")]
    [DataRow("2026-02-03T04:05:06.0000000Z")]
    [DataRow("2026-02-03 04:05:06")]
    [DataRow("2025-04-01")]
    [DataRow("09:30:15")]
    [DataRow("1.5:30")]
    public void Resolve_WhenDateOrTime_ShouldStayString(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        foreach (YamlSpecVersion version in s_versions)
        {
            Assert.AreEqual(YamlValueKind.String, YamlScalarResolver.Resolve(utf8, version, out long bits), $"The kind of '{text}' under {version}.");
            Assert.AreEqual(0L, bits, $"The payload of '{text}' under {version}.");
        }
    }

    /// <summary>
    /// Verifies that every scalar of up to seven bytes over the bytes a decimal float is made of, and a digit separator,
    /// resolves under either schema exactly as the replaced resolver resolves it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Resolve_ForEveryShortFloatShapedSpelling_ShouldResolveAsTheReplacedResolver()
    {
        Assert.AreEqual(0, CountMismatchesOverAlphabet("019.eE+-_"u8, 7, out string detail), detail);
    }

    /// <summary>
    /// Verifies that every scalar of up to five bytes over the bytes of the radix prefixes, the special floats, a digit
    /// separator, a time and a space resolves under either schema exactly as the replaced resolver resolves it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Resolve_ForEveryShortPrefixedSpelling_ShouldResolveAsTheReplacedResolver()
    {
        Assert.AreEqual(0, CountMismatchesOverAlphabet("07xob.infaN_-:T "u8, 5, out string detail), detail);
    }

    /// <summary>
    /// Verifies that decimal floats whose significands lie on either side of 2^53 and whose powers of ten lie on either
    /// side of 10^22 and 10^-22, written with and without a point, a fraction, a sign and an upper-case exponent mark,
    /// resolve under either schema exactly as the replaced resolver resolves them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Resolve_ForFloatsAroundTheExactLimits_ShouldResolveAsTheReplacedResolver()
    {
        ulong[] significands =
        [
            0, 1, 2, 3, 5, 7, 9, 10, 99, 123456789, 999999999999999, 4503599627370495, 4503599627370496,
            4503599627370497, 9007199254740989, 9007199254740991, 9007199254740992, 9007199254740993, 9007199254740995,
            18014398509481984, 18014398509481985, 99999999999999999, 1000000000000000000, 9999999999999999999,
        ];

        var mismatches = new List<string>();
        int count = 0;
        foreach (ulong significand in significands)
        {
            string digits = significand.ToString(CultureInfo.InvariantCulture);
            for (int exponent = -30; exponent <= 30; exponent++)
            {
                string power = exponent.ToString(CultureInfo.InvariantCulture);
                foreach (string mantissa in Mantissas(digits))
                {
                    foreach (string text in new[] { $"{mantissa}e{power}", $"-{mantissa}E{power}", $"+{mantissa}e+{Math.Abs(exponent)}" })
                    {
                        byte[] utf8 = Encoding.ASCII.GetBytes(text);
                        foreach (YamlSpecVersion version in s_versions)
                            count += CountMismatch(utf8, version, mismatches);
                    }
                }
            }
        }

        Assert.AreEqual(0, count, string.Join(Environment.NewLine, mismatches));
    }

    /// <summary>
    /// Verifies that seeded random doubles in their round-trip, exponent, fixed and general forms, and seeded random
    /// decimal spellings of up to 22 digits with a point anywhere and an exponent of up to 30, resolve under either
    /// schema exactly as the replaced resolver resolves them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Resolve_ForSeededRandomFloats_ShouldResolveAsTheReplacedResolver()
    {
        var random = new Random(20261201);
        string[] formats = ["R", "E3", "E16", "F2", "F6", "G6", "G17"];
        var mismatches = new List<string>();
        int count = 0;
        for (int i = 0; i < 20_000; i++)
        {
            double value = BitConverter.Int64BitsToDouble(random.NextInt64());
            if (!double.IsFinite(value))
                continue;

            foreach (string format in formats)
            {
                byte[] utf8 = Encoding.ASCII.GetBytes(value.ToString(format, CultureInfo.InvariantCulture));
                foreach (YamlSpecVersion version in s_versions)
                    count += CountMismatch(utf8, version, mismatches);
            }
        }

        for (int i = 0; i < 100_000; i++)
        {
            var builder = new StringBuilder();
            int digits = random.Next(1, 23);
            int point = random.Next(-1, digits + 1);
            for (int d = 0; d < digits; d++)
            {
                if (d == point)
                    builder.Append('.');

                builder.Append((char)('0' + random.Next(10)));
            }

            if (point == digits)
                builder.Append('.');

            if (point < 0 || random.Next(2) == 0)
                builder.Append('e').Append(random.Next(-30, 31).ToString(CultureInfo.InvariantCulture));

            byte[] utf8 = Encoding.ASCII.GetBytes(builder.ToString());
            foreach (YamlSpecVersion version in s_versions)
                count += CountMismatch(utf8, version, mismatches);
        }

        Assert.AreEqual(0, count, string.Join(Environment.NewLine, mismatches));
    }

    /// <summary>
    /// Produces the mantissas of a run of digits: the digits as they are, with a point after them, and with a point
    /// before each of them.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The mantissas.</returns>
    private static IEnumerable<string> Mantissas(string digits)
    {
        yield return digits;
        yield return digits + ".";
        for (int i = 0; i < digits.Length; i++)
            yield return digits[..i] + "." + digits[i..];
    }

    /// <summary>
    /// Resolves, under both schemas, every scalar of one to a given number of bytes drawn from an alphabet, and counts
    /// those that resolve differently from the replaced resolver.
    /// </summary>
    /// <param name="alphabet">The bytes the scalars are made of.</param>
    /// <param name="maxLength">The largest number of bytes of a scalar.</param>
    /// <param name="detail">When this method returns, the first mismatches, one per line.</param>
    /// <returns>The number of mismatches.</returns>
    private static int CountMismatchesOverAlphabet(ReadOnlySpan<byte> alphabet, int maxLength, out string detail)
    {
        var mismatches = new List<string>();
        int count = 0;
        Span<byte> text = stackalloc byte[maxLength];
        Span<int> digits = stackalloc int[maxLength];
        for (int length = 1; length <= maxLength; length++)
        {
            digits[..length].Clear();
            while (true)
            {
                for (int i = 0; i < length; i++)
                    text[i] = alphabet[digits[i]];

                foreach (YamlSpecVersion version in s_versions)
                    count += CountMismatch(text[..length], version, mismatches);

                int position = length - 1;
                while (position >= 0 && ++digits[position] == alphabet.Length)
                {
                    digits[position] = 0;
                    position--;
                }

                if (position < 0)
                    break;
            }
        }

        detail = string.Join(Environment.NewLine, mismatches);
        return count;
    }
}
