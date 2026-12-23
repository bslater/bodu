// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Test.Assertions;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="Utf8TomlWriter.WriteString" /> emits the expected output and enforces its contract.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Verifies that an empty string value is emitted as an empty basic string.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenEmpty_ShouldEmitEmptyQuotes()
    {
        string actual = WriteDocument((ref Utf8TomlWriter writer) =>
        {
            writer.WriteStartTable();
            writer.WritePropertyName("v");
            writer.WriteString(string.Empty);
            writer.WriteEndTable();
        });

        Assert.AreEqual("v = \"\"\n", actual);
    }

    /// <summary>
    /// Verifies that string values escape the reserved characters - quote, backslash, and the named control codes - in
    /// their basic-string form.
    /// </summary>
    /// <param name="value">The string value to write.</param>
    /// <param name="expectedInner">The expected emitted text between the surrounding quotes.</param>
    [TestMethod]
    [DataRow("a\tb", "a\\tb", DisplayName = "tab")]
    [DataRow("a\nb", "a\\nb", DisplayName = "line feed")]
    [DataRow("a\rb", "a\\rb", DisplayName = "carriage return")]
    [DataRow("a\bb", "a\\bb", DisplayName = "backspace")]
    [DataRow("a\fb", "a\\fb", DisplayName = "form feed")]
    [DataRow("a\"b", "a\\\"b", DisplayName = "quote")]
    [DataRow("a\\b", "a\\\\b", DisplayName = "backslash")]
    [TestCategory("Regression")]
    public void WriteString_WhenContainsReservedCharacter_ShouldEscape(string value, string expectedInner)
    {
        string actual = WriteDocument((ref Utf8TomlWriter writer) =>
        {
            writer.WriteStartTable();
            writer.WritePropertyName("v");
            writer.WriteString(value);
            writer.WriteEndTable();
        });

        Assert.AreEqual($"v = \"{expectedInner}\"\n", actual);
    }

    /// <summary>
    /// Verifies that low control characters without a named escape are emitted as the <c>\uXXXX</c> form, including
    /// the delete character U+007F.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenContainsBareControlCharacters_ShouldEmitUnicodeEscapes()
    {
        string value = "a" + (char)0x00 + (char)0x01 + (char)0x7F + "b";

        string actual = WriteDocument((ref Utf8TomlWriter writer) =>
        {
            writer.WriteStartTable();
            writer.WritePropertyName("v");
            writer.WriteString(value);
            writer.WriteEndTable();
        });

        Assert.AreEqual("v = \"a\\u0000\\u0001\\u007Fb\"\n", actual);
    }

    /// <summary>
    /// Verifies that writing a <see langword="null" /> string value throws <see cref="ArgumentNullException" />.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenValueIsNull_ShouldThrowArgumentNullException()
    {
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentNullException>(() =>
        {
            ArrayBufferWriter<byte> buffer = new();
            Utf8TomlWriter writer = new(buffer);
            writer.WriteStartTable();
            writer.WritePropertyName("v");
            writer.WriteString((string)null!);
        }, "value");
    }

    /// <summary>
    /// Verifies that completing a root-level scalar value throws <see cref="InvalidOperationException" />, because the
    /// root of a TOML document must be a table; the writer must not complete silently without emitting output.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenRootValueIsScalar_ShouldThrowInvalidOperationException()
    {
        ArrayBufferWriter<byte> buffer = new();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            Utf8TomlWriter writer = new(buffer);
            writer.WriteString("x");
        });

        Assert.AreEqual(0, buffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a string value containing an unpaired surrogate throws <see cref="ArgumentException" /> at the
    /// <see cref="Utf8TomlWriter.WriteString" /> call that supplied it, rather than deferring the failure to the
    /// root-table close, and that nothing is written.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenValueContainsLoneSurrogate_ShouldThrowArgumentException()
    {
        ArrayBufferWriter<byte> buffer = new();

        _ = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            Utf8TomlWriter writer = new(buffer);

            writer.WriteStartTable();
            writer.WritePropertyName("s");
            writer.WriteString("a\uD800b");
        });

        Assert.AreEqual(0, buffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a UTF-8 overload rejects invalid UTF-8 with <see cref="ArgumentException" />.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenInvalidUtf8_ShouldThrowArgumentException()
    {
        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new Utf8TomlWriter(buffer);
            writer.WriteStartTable();
            writer.WritePropertyName("a");

            ReadOnlySpan<byte> invalid = [0x61, 0xFF, 0x62];
            writer.WriteString(invalid);
        });

        Assert.AreEqual("utf8Value", ex.ParamName);
    }

    /// <summary>
    /// Verifies that the UTF-8 overload writes what the <see cref="string" /> overload writes for the same text,
    /// wherever a string value may stand, in a document the writer renders as it goes and in one it buffers.
    /// </summary>
    /// <param name="value">The text to write.</param>
    [TestMethod]
    [DataRow("", DisplayName = "empty")]
    [DataRow("plain text, 1 + 1 = 2 # not a comment", DisplayName = "plain")]
    [DataRow("a text of more than thirty-two characters, so that a vector scan reads it whole", DisplayName = "long plain")]
    [DataRow("say \"hi\"", DisplayName = "quote")]
    [DataRow("C:\\temp", DisplayName = "backslash")]
    [DataRow("line\nbreak\ttab\u0001\u007f", DisplayName = "controls")]
    [DataRow("caf\u00e9 \U0001F600", DisplayName = "non-ASCII")]
    public void WriteString_WhenValueIsUtf8_ShouldWriteWhatTheStringOverloadWrites(string value)
    {
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(value);

        foreach (bool rendering in (bool[])[false, true])
            Assert.AreEqual(Write(rendering, asUtf8: false), Write(rendering, asUtf8: true), $"rendering: {rendering}");

        Assert.AreEqual(Write(rendering: false, asUtf8: true), Write(rendering: true, asUtf8: true));

        string Write(bool rendering, bool asUtf8)
        {
            ArrayBufferWriter<byte> buffer = new();
            Utf8TomlWriter writer = new(buffer);
            if (rendering)
                Assert.IsTrue(writer.BeginDocument());

            writer.WriteStartTable();
            writer.WritePropertyName("line");
            WriteValue(ref writer);
            writer.WritePropertyName("quoted key");
            WriteValue(ref writer);
            writer.WritePropertyName("strings");
            writer.WriteStartArray();
            WriteValue(ref writer);
            WriteValue(ref writer);
            writer.WriteEndArray();
            writer.WritePropertyName("tableFirst");
            writer.WriteStartArray();
            writer.WriteStartTable();
            writer.WritePropertyName("inner");
            WriteValue(ref writer);
            writer.WriteEndTable();
            WriteValue(ref writer);
            writer.WriteEndArray();
            writer.WriteStartTable("section");
            writer.WritePropertyName("inner");
            WriteValue(ref writer);
            writer.WriteEndTable();
            writer.WritePropertyName("late");
            WriteValue(ref writer);
            writer.WriteEndTable();
            if (rendering)
                writer.EndDocument();

            return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);

            void WriteValue(ref Utf8TomlWriter writer)
            {
                if (asUtf8)
                    writer.WriteString(utf8);
                else
                    writer.WriteString(value);
            }
        }
    }
}
