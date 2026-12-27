// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteInteger.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="Utf8TomlWriter.WriteInteger" /> emits the expected output and enforces its contract.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Verifies that integer values, including the signed 64-bit boundaries and zero, are emitted in decimal form.
    /// </summary>
    /// <param name="value">The integer value to write.</param>
    /// <param name="expected">The expected emitted value text.</param>
    [TestMethod]
    [DataRow(0L, "0", DisplayName = "zero")]
    [DataRow(42L, "42", DisplayName = "positive")]
    [DataRow(-42L, "-42", DisplayName = "negative")]
    [DataRow(long.MaxValue, "9223372036854775807", DisplayName = "Int64 max")]
    [DataRow(long.MinValue, "-9223372036854775808", DisplayName = "Int64 min")]
    public void WriteInteger_WhenValue_ShouldEmitDecimal(long value, string expected)
    {
        string actual = WriteDocument((ref Utf8TomlWriter writer) =>
        {
            writer.WriteStartTable();
            writer.WritePropertyName("v");
            writer.WriteInteger(value);
            writer.WriteEndTable();
        });

        Assert.AreEqual($"v = {expected}\n", actual);
    }

    /// <summary>
    /// Verifies that writing a value into a table without first supplying a property name throws
    /// <see cref="InvalidOperationException" /> at the offending call, rather than deferring failure to emit time.
    /// </summary>
    [TestMethod]
    public void WriteInteger_WhenWrittenWithoutPropertyName_ShouldThrowInvalidOperationException()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            ArrayBufferWriter<byte> buffer = new();
            Utf8TomlWriter writer = new(buffer);

            writer.WriteStartTable();
            writer.WriteInteger(1);
            writer.WriteEndTable();
        });
    }

    /// <summary>
    /// Verifies that the paired overloads enforce the same state rules as the separate calls - a duplicate key is
    /// rejected.
    /// </summary>
    [TestMethod]
    public void WriteInteger_WhenNamedPairRepeatsKey_ShouldThrowInvalidOperationException()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new Utf8TomlWriter(buffer);
            writer.WriteStartTable();
            writer.WriteInteger("a", 1);
            writer.WriteInteger("a", 2);
        });
    }

    /// <summary>
    /// Verifies that an integer is written in the base it is given, as the value of a key, an element and a value of an
    /// inline table, and that a negative one is written in decimal, which is the only base TOML has a sign in.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <param name="format">The base.</param>
    /// <param name="expected">The expected text.</param>
    [TestMethod]
    [DataRow(255L, TomlIntegerFormat.Hexadecimal, "0xFF", DisplayName = "hexadecimal")]
    [DataRow(493L, TomlIntegerFormat.Octal, "0o755", DisplayName = "octal")]
    [DataRow(10L, TomlIntegerFormat.Binary, "0b1010", DisplayName = "binary")]
    [DataRow(255L, TomlIntegerFormat.Decimal, "255", DisplayName = "decimal")]
    [DataRow(0L, TomlIntegerFormat.Hexadecimal, "0x0", DisplayName = "zero, hexadecimal")]
    [DataRow(0L, TomlIntegerFormat.Binary, "0b0", DisplayName = "zero, binary")]
    [DataRow(-1L, TomlIntegerFormat.Hexadecimal, "-1", DisplayName = "negative")]
    [DataRow(long.MinValue, TomlIntegerFormat.Binary, "-9223372036854775808", DisplayName = "Int64 min")]
    [DataRow(long.MaxValue, TomlIntegerFormat.Hexadecimal, "0x7FFFFFFFFFFFFFFF", DisplayName = "Int64 max, hexadecimal")]
    [DataRow(long.MaxValue, TomlIntegerFormat.Octal, "0o777777777777777777777", DisplayName = "Int64 max, octal")]
    [DataRow(long.MaxValue, TomlIntegerFormat.Binary, "0b111111111111111111111111111111111111111111111111111111111111111", DisplayName = "Int64 max, binary")]
    public void WriteInteger_WhenFormatIsGiven_ShouldWriteThatBase(long value, TomlIntegerFormat format, string expected)
    {
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WriteInteger("v", value, format);
            w.WriteStartArray("a");
            w.WriteInteger(value, format);
            w.WriteStartTable();
            w.WriteInteger("i", value, format);
            w.WriteEndTable();
            w.WriteEndArray();
            w.WriteEndTable();
        };

        string text = $"v = {expected}\na = [{expected}, {{ i = {expected} }}]\n";
        Assert.AreEqual(text, WriteDocument((ref Utf8TomlWriter w) => build(ref w)));
        Assert.AreEqual(text, WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that an undefined base is refused.
    /// </summary>
    [TestMethod]
    public void WriteInteger_WhenFormatIsUndefined_ShouldThrowArgumentOutOfRangeException()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            writer.WriteStartTable();
            writer.WriteInteger("v", 1, (TomlIntegerFormat)4);
        });

        Assert.AreEqual("format", exception.ParamName);
    }
}
