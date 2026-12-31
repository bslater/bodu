// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTextStylerTests.FormatInteger.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Toml.Writer;

public sealed partial class TomlTextStylerTests
{
    /// <summary>
    /// Verifies that integers of every length are written in each base as <see cref="Convert.ToString(long, int)" />
    /// writes them, in upper case after TOML's prefix.
    /// </summary>
    /// <param name="format">The base.</param>
    /// <param name="radix">Its number.</param>
    /// <param name="prefix">Its prefix.</param>
    [TestMethod]
    [DataRow(TomlIntegerFormat.Decimal, 10, "")]
    [DataRow(TomlIntegerFormat.Hexadecimal, 16, "0x")]
    [DataRow(TomlIntegerFormat.Octal, 8, "0o")]
    [DataRow(TomlIntegerFormat.Binary, 2, "0b")]
    public void FormatInteger_WhenIntegerIsNotNegative_ShouldWriteItsDigits(TomlIntegerFormat format, int radix, string prefix)
    {
        var random = new Random(1);
        byte[] text = new byte[TomlTextStyler.MaxIntegerLength];
        for (int bits = 0; bits < 64; bits++)
        {
            long lowest = bits == 0 ? 0 : 1L << (bits - 1);
            long highest = bits == 0 ? 0 : lowest + (lowest - 1);
            foreach (long value in new[] { lowest, highest, bits == 0 ? 0 : random.NextInt64(lowest, highest) })
            {
                int length = TomlTextStyler.FormatInteger(text, value, format);

                Assert.AreEqual(prefix + Convert.ToString(value, radix).ToUpperInvariant(), Encoding.UTF8.GetString(text, 0, length));
            }
        }
    }

    /// <summary>
    /// Verifies that a negative integer is written in decimal whatever the base asked for.
    /// </summary>
    /// <param name="format">The base.</param>
    [TestMethod]
    [DataRow(TomlIntegerFormat.Hexadecimal)]
    [DataRow(TomlIntegerFormat.Octal)]
    [DataRow(TomlIntegerFormat.Binary)]
    public void FormatInteger_WhenIntegerIsNegative_ShouldWriteDecimal(TomlIntegerFormat format)
    {
        Span<byte> text = stackalloc byte[TomlTextStyler.MaxIntegerLength];

        Assert.AreEqual("-255", Encoding.UTF8.GetString(text[..TomlTextStyler.FormatInteger(text, -255, format)]));
        Assert.AreEqual("-9223372036854775808", Encoding.UTF8.GetString(text[..TomlTextStyler.FormatInteger(text, long.MinValue, format)]));
    }
}
