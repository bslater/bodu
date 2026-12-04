// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteEncodedString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="Utf8TomlWriter.WriteEncodedString" /> writes a string from the encoding
/// <see cref="TomlTextEncoder.EncodeString" /> made of it exactly as <see cref="Utf8TomlWriter.WriteString(string)" />
/// writes the string, and fails where it fails.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Verifies that a string written from its encoding - plain text, text needing escapes, text beyond ASCII with a
    /// surrogate pair, the empty string, and seeded random text - is written in every place a value goes as
    /// <see cref="Utf8TomlWriter.WriteString(string)" /> writes it, by a rendering writer and by a buffering one.
    /// </summary>
    [TestMethod]
    public void WriteEncodedString_WhenWrittenInEveryPlace_ShouldWriteWhatWriteStringWrites()
    {
        var random = new Random(2468);
        var values = new List<string> { "plain", string.Empty, "say \"hi\" \\ bye", "tab\there\nline\u0001end\u007f", "caf\u00E9 \U0001F600" };
        for (int i = 0; i < 300; i++)
            values.Add(RandomText(random, random.Next(0, 40)));

        foreach (string value in values)
        {
            byte[] encoded = TomlTextEncoder.EncodeString(value)!;
            string expected = WriteDocument((ref Utf8TomlWriter w) => WriteEverywhere(ref w, (ref Utf8TomlWriter x) => x.WriteString(value)));
            string label = Convert.ToHexString(Encoding.Unicode.GetBytes(value));

            Assert.AreEqual(expected, WriteRenderedDocument((ref Utf8TomlWriter w) => WriteEverywhere(ref w, (ref Utf8TomlWriter x) => x.WriteEncodedString(value, encoded))), label);
            Assert.AreEqual(expected, WriteDocument((ref Utf8TomlWriter w) => WriteEverywhere(ref w, (ref Utf8TomlWriter x) => x.WriteEncodedString(value, encoded))), label);
        }
    }

    /// <summary>
    /// Verifies that a string written from its encoding where no value may go - at the document root, in a table with
    /// no pending property name, and after the document has completed - throws the
    /// <see cref="InvalidOperationException" /> <see cref="Utf8TomlWriter.WriteString(string)" /> throws there, with
    /// its message, from a rendering writer and from a buffering one.
    /// </summary>
    [TestMethod]
    public void WriteEncodedString_WhenWrittenWhereNoValueGoes_ShouldThrowAsWriteStringDoes()
    {
        byte[] encoded = TomlTextEncoder.EncodeString("x")!;
        (DocumentBuild Plain, DocumentBuild Encoded)[] misplaced =
        [
            ((ref Utf8TomlWriter w) => w.WriteString("x"), (ref Utf8TomlWriter w) => w.WriteEncodedString("x", encoded)),
            (
                (ref Utf8TomlWriter w) =>
                {
                    w.WriteStartTable();
                    w.WriteString("x");
                },
                (ref Utf8TomlWriter w) =>
                {
                    w.WriteStartTable();
                    w.WriteEncodedString("x", encoded);
                }),
            (
                (ref Utf8TomlWriter w) =>
                {
                    w.WriteStartTable();
                    w.WriteEndTable();
                    w.WriteString("x");
                },
                (ref Utf8TomlWriter w) =>
                {
                    w.WriteStartTable();
                    w.WriteEndTable();
                    w.WriteEncodedString("x", encoded);
                }),
        ];

        for (int i = 0; i < misplaced.Length; i++)
        {
            (DocumentBuild plain, DocumentBuild encodedBuild) = misplaced[i];
            foreach (bool rendered in (bool[])[false, true])
            {
                string expected = Assert.ThrowsExactly<InvalidOperationException>(() =>
                {
                    _ = rendered ? WriteRenderedDocument(plain) : WriteDocument((ref Utf8TomlWriter w) => plain(ref w));
                }).Message;

                string actual = Assert.ThrowsExactly<InvalidOperationException>(() =>
                {
                    _ = rendered ? WriteRenderedDocument(encodedBuild) : WriteDocument((ref Utf8TomlWriter w) => encodedBuild(ref w));
                }).Message;

                Assert.AreEqual(expected, actual, $"place {i}, rendered {rendered}");
            }
        }
    }

    /// <summary>
    /// Writes a value in every place a TOML document holds one: on the root table's line, in an inline array, in an
    /// inline table inside an inline array, in a section, on the root table's line after a section, in an array of
    /// tables, and in an array buffered because its first element is a table.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="write">The callback that writes the value.</param>
    private static void WriteEverywhere(ref Utf8TomlWriter writer, DocumentBuild write)
    {
        writer.WriteStartTable();
        writer.WritePropertyName("line");
        write(ref writer);
        writer.WriteStartArray("inline");
        write(ref writer);
        write(ref writer);
        writer.WriteStartTable();
        writer.WritePropertyName("t");
        write(ref writer);
        writer.WriteEndTable();
        writer.WriteEndArray();
        writer.WriteStartTable("section");
        writer.WritePropertyName("s");
        write(ref writer);
        writer.WriteEndTable();
        writer.WritePropertyName("late");
        write(ref writer);
        writer.WritePropertyName("tables");
        writer.WriteStartArrayOfTables();
        writer.WriteStartTable();
        writer.WritePropertyName("e");
        write(ref writer);
        writer.WriteEndTable();
        writer.WriteEndArray();
        writer.WriteStartArray("buffered");
        writer.WriteStartTable();
        writer.WritePropertyName("b");
        write(ref writer);
        writer.WriteEndTable();
        write(ref writer);
        writer.WriteEndArray();
        writer.WriteEndTable();
    }
}
