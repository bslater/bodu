// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.TryFormatStringScalar.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that <see cref="Utf8YamlWriter.TryFormatStringScalar(string, out string?)" /> formats a string as
/// <see cref="Utf8YamlWriter.WriteString" /> writes it, so that <see cref="Utf8YamlWriter.WriteFormattedString" />
/// writes the same bytes.
/// </summary>
public partial class Utf8YamlWriterTests
{
    /// <summary>
    /// Verifies that a string written through its formatted scalar is written as <see cref="Utf8YamlWriter.WriteString" />
    /// writes it, as a mapping value and as a sequence item, plain or quoted and escaped.
    /// </summary>
    /// <param name="value">The string.</param>
    [TestMethod]
    [DataRow("plain")]
    [DataRow("")]
    [DataRow(" pad ")]
    [DataRow("true")]
    [DataRow("null")]
    [DataRow("~")]
    [DataRow("123")]
    [DataRow("019")]
    [DataRow("0x1F")]
    [DataRow(".inf")]
    [DataRow("1:30")]
    [DataRow("<<")]
    [DataRow("a: b")]
    [DataRow("x:")]
    [DataRow("a #b")]
    [DataRow("# c")]
    [DataRow("-x")]
    [DataRow("---")]
    [DataRow("... n")]
    [DataRow("line\nbreak")]
    [DataRow("tab\there")]
    [DataRow("quote\"s")]
    [DataRow("back\\slash")]
    [DataRow("café")]
    [DataRow("\U0001F600")]
    [DataRow("\u0085")]
    [DataRow("!tag")]
    [DataRow("&anchor")]
    [DataRow("*alias")]
    [DataRow("'single'")]
    [DataRow("[a]")]
    [DataRow("a,b")]
    public void TryFormatStringScalar_WhenWrittenThroughWriteFormattedString_ShouldMatchWriteString(string value)
    {
        bool formatted = Utf8YamlWriter.TryFormatStringScalar(value, out string? scalar);

        Assert.IsTrue(formatted);
        Assert.AreEqual(WriteInContexts(value, scalar: null), WriteInContexts(value, scalar));
    }

    /// <summary>
    /// Verifies that a string that holds an unpaired surrogate, which <see cref="Utf8YamlWriter.WriteString" /> rejects,
    /// has no formatted scalar.
    /// </summary>
    /// <param name="codeUnits">
    /// The string's UTF-16 code units in hexadecimal, separated by spaces, since an attribute stores its strings as
    /// UTF-8, in which a lone surrogate does not survive.
    /// </param>
    [TestMethod]
    [DataRow("D800", DisplayName = "a lone high surrogate")]
    [DataRow("0061 DC00 0062", DisplayName = "a lone low surrogate")]
    [DataRow("DC00 D800", DisplayName = "a surrogate pair in reverse")]
    public void TryFormatStringScalar_WhenValueHoldsUnpairedSurrogate_ShouldReturnFalse(string codeUnits)
    {
        string value = string.Concat(codeUnits.Split(' ').Select(static unit => (char)Convert.ToUInt16(unit, 16)));

        bool formatted = Utf8YamlWriter.TryFormatStringScalar(value, out string? scalar);

        Assert.IsFalse(formatted);
        Assert.IsNull(scalar);
    }

    /// <summary>
    /// Verifies that every string of one or two characters drawn from the first 768 code points and a set of YAML
    /// indicators, and every YAML 1.1 and 1.2 keyword in three cases, is written through its formatted scalar as
    /// <see cref="Utf8YamlWriter.WriteString" /> writes it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryFormatStringScalar_WhenSweptOverStrings_ShouldMatchWriteString()
    {
        const string indicators = " -?:,[]{}#&*!|>'\"%@`.~0+_";
        List<string> values = [];
        for (char c = '\0'; c < '̀'; c++)
        {
            values.Add(c.ToString());
            foreach (char d in indicators)
            {
                values.Add($"{c}{d}");
                values.Add($"{d}{c}");
            }
        }

        foreach (string keyword in (string[])["yes", "no", "on", "off", "y", "n", "true", "false", "null", "nan", "inf", ".nan", ".inf", "-.inf", "<<", "="])
        {
            values.Add(keyword);
            values.Add(keyword.ToUpperInvariant());
            values.Add(string.Concat(keyword[..1].ToUpperInvariant(), keyword[1..]));
        }

        foreach (string value in values)
        {
            if (!Utf8YamlWriter.TryFormatStringScalar(value, out string? scalar))
                Assert.Fail($"U+{(int)value[0]:X4} ({value.Length} characters) had no scalar.");

            string expected = WriteInContexts(value, scalar: null);
            string actual = WriteInContexts(value, scalar);
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                Assert.Fail($"'{value}' was written as {actual} rather than {expected}.");
        }
    }

    /// <summary>
    /// Writes a string as a mapping value and as a sequence item, through <see cref="Utf8YamlWriter.WriteString" /> or,
    /// when a scalar is given, through <see cref="Utf8YamlWriter.WriteFormattedString" />.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <param name="scalar">The scalar formatted from <paramref name="value" />, or <see langword="null" />.</param>
    /// <returns>The written YAML text.</returns>
    private static string WriteInContexts(string value, string? scalar) =>
        Write((Utf8YamlWriter w) =>
        {
            w.WriteStartMapping();
            w.WritePropertyName("value");
            WriteValue(w, value, scalar);
            w.WritePropertyName("items");
            w.WriteStartSequence();
            WriteValue(w, value, scalar);
            w.WriteEndSequence();
            w.WriteEndMapping();
        });

    /// <summary>
    /// Writes a string through <see cref="Utf8YamlWriter.WriteString" />, or through
    /// <see cref="Utf8YamlWriter.WriteFormattedString" /> when its scalar is given.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The string.</param>
    /// <param name="scalar">The scalar formatted from <paramref name="value" />, or <see langword="null" />.</param>
    private static void WriteValue(Utf8YamlWriter writer, string value, string? scalar)
    {
        if (scalar is null)
            writer.WriteString(value);
        else
            writer.WriteFormattedString(scalar);
    }

    /// <summary>
    /// Verifies that every text of up to six characters that numbers are spelled with, beginning with a digit, a plus
    /// sign or a decimal point, is written plain exactly when the reader reads it as a string under both schemas.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryFormatStringScalar_WhenTextIsSpelledAsANumber_ShouldWriteItPlainOnlyWhenBothSchemasReadAString()
    {
        const string Alphabet = "017.-+_ex";
        var failures = new List<string>();
        foreach (char first in "017.+")
        {
            for (int length = 1; length <= 6; length++)
            {
                char[] text = new char[length];
                text[0] = first;
                int combinations = (int)Math.Pow(Alphabet.Length, length - 1);
                for (int combination = 0; combination < combinations; combination++)
                {
                    int rest = combination;
                    for (int i = 1; i < length; i++, rest /= Alphabet.Length)
                        text[i] = Alphabet[rest % Alphabet.Length];

                    string value = new(text);
                    byte[] utf8 = Encoding.UTF8.GetBytes(value);
                    bool readsAsString = value != "..."
                        && YamlScalarResolver.Resolve(utf8, YamlSpecVersion.V1_1, out _) == YamlValueKind.String
                        && YamlScalarResolver.Resolve(utf8, YamlSpecVersion.V1_2, out _) == YamlValueKind.String;

                    if (!Utf8YamlWriter.TryFormatStringScalar(value, out string? scalar) || (scalar == value) != readsAsString)
                        failures.Add(value);
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(' ', failures.Take(20)));
    }
}
