// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.Rows.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the row store a build leaves, byte for byte, and where a repeated key is reported, for the shapes of
/// document the build reads by different paths: keys of one segment and of several, spelled bare, quoted and with
/// escapes, scalar and container values, inline tables, arrays of scalars and of containers, headers, and tables past
/// the key index threshold.
/// </summary>
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// Gets the documents whose row stores are pinned, each with the hash of the rows and key offsets the build leaves.
    /// </summary>
    /// <value>Rows of a <see cref="ValidKat{TInput, TExpected}" /> of a document and the hash of its store.</value>
    public static IEnumerable<object[]> PinnedRowDocuments
    {
        get
        {
            static object[] Row(string name, string toml, string hash) => [new ValidKat<string, string>(name, toml, hash)];

            yield return Row("one-segment keys of every spelling", "a = 1\nb = 'x'\n\"c\" = 1.5\n'd' = true\n", "0811540011CE550C8A938F385262FC8F");
            yield return Row("inline tables", "t = { a = 1, \"b\" = [1, { c = 2 }], d.e = 3, 'f' = {} }\n", "BD53089383DCC75D234A3EC1D35DB5CE");
            yield return Row("arrays of containers and arrays of tables", "[t]\na = [[1, 2], [3], [], [{ x = 1 }]]\n[[aot]]\nx = 1\n[[aot]]\nx = 2\ny = [true, 'z']\n", "FA5D28E766A2716EF5A0ACDE4A994D93");
            yield return Row("dotted keys and headers", "a.b.c = 1\na.d = 2\n[x.y]\nz = 1\n[x]\nw = 3\n", "6CE77258B9C78764B07E7D31924AD6AC");
            yield return Row("keys spelled with escapes", "\"k\\u00e9\" = 1\nplain = 2\n\"q\" = { \"\\u0071\" = 3, r = 4 }\n", "251AA01E32B781F69A4638876A7ABE7A");
            yield return Row(
                "tables past the key index threshold",
                string.Concat(Enumerable.Range(0, 34).Select(i => string.Create(CultureInfo.InvariantCulture, $"k{i} = {i}\n")))
                    + "[t]\n" + string.Concat(Enumerable.Range(0, 33).Select(i => string.Create(CultureInfo.InvariantCulture, $"'v{i}' = {{ w = {i} }}\n"))),
                "CC643F6FCD52D7C55C2A1735BC81F362");
            yield return Row("scalars of every kind", "a = 2020-01-01T00:00:00Z\nb = 07:32:00.5\nc = 1979-05-27\nd = 1979-05-27T07:32:00\ne = -inf\nf = 0x1F\ng = \"\"\"\nml\"\"\"\n", "E12C817F0F027B8A617FB1F48F9050CF");
            yield return Row("comments", "# comment\n[a] # c\nb = 1 # c\n[[c]]\n[[c]]\nd = [ # c\n  1, # c\n  2,\n]\n", "DF4EA232145B4B748926F15B39BABA06");
        }
    }

    /// <summary>
    /// Verifies that a build leaves exactly the pinned rows, every byte of every row in use, and the pinned offsets at
    /// which the keys start.
    /// </summary>
    /// <param name="kat">The document and the hash of its rows and key offsets.</param>
    [TestMethod]
    [DynamicData(nameof(PinnedRowDocuments), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Build_WhenADocumentIsBuilt_ShouldLeaveThePinnedRows(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build(Encoding.UTF8.GetBytes(kat.Input), decodeKeys: false, recordKeyOffsets: true);
        string rendering = "ROWS " + builder.RowCount.ToString(CultureInfo.InvariantCulture) + "\n"
            + Convert.ToHexString(MemoryMarshal.AsBytes(builder.Rows.AsSpan(0, builder.RowCount))) + "\n"
            + "OFFSETS " + string.Join(",", builder.KeyOffsets!.AsSpan(0, builder.KeyOffsetCount).ToArray()) + "\n";
        builder.Release();

        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rendering)))[..32];

        Assert.AreEqual(kat.Expected, hash, rendering);
    }

    /// <summary>
    /// Verifies that a key of one segment that repeats a key of its table, spelled any way, is reported where the
    /// repeated key starts, at the root, in a table, in an inline table and in a table of an array of tables, whether the
    /// value is a scalar or a container.
    /// </summary>
    /// <param name="toml">The document, whose last key repeats an earlier one.</param>
    /// <param name="line">The expected 1-based line of the repeated key.</param>
    /// <param name="column">The expected 1-based column of the repeated key.</param>
    /// <param name="offset">The expected zero-based byte offset of the repeated key.</param>
    [TestMethod]
    [DataRow("a = 1\na = 2\n", 2, 1, 6, DisplayName = "bare at the root")]
    [DataRow("a = 1\n\"a\" = [1]\n", 2, 1, 6, DisplayName = "basic-quoted with an array")]
    [DataRow("a = 1\n'a' = { b = 1 }\n", 2, 1, 6, DisplayName = "literal-quoted with an inline table")]
    [DataRow("a = 1\n\"\\u0061\" = 2\n", 2, 1, 6, DisplayName = "escaped")]
    [DataRow("[t]\nb = 1\n  b = 2\n", 3, 3, 12, DisplayName = "indented in a table")]
    [DataRow("t = { a = 1, b = 2, a = 3 }\n", 1, 21, 20, DisplayName = "in an inline table")]
    [DataRow("[[t]]\nx = 1\n[[t]]\nx = 1\ny = 2\ny = { z = 1 }\n", 6, 1, 30, DisplayName = "in a table of an array of tables")]
    [DataRow("a = { b = 1 }\na = [2]\n", 2, 1, 14, DisplayName = "containers both")]
    public void Build_WhenAOneSegmentKeyRepeats_ShouldReportWhereTheRepeatedKeyStarts(string toml, int line, int column, int offset)
    {
        byte[] source = Encoding.UTF8.GetBytes(toml);

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth).Parse(source);
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlDuplicateKey, ex.Message);
        Assert.AreEqual(line, ex.LineNumber, "The line of the repeated key.");
        Assert.AreEqual(column, ex.ColumnNumber, "The column of the repeated key.");
        Assert.AreEqual(offset, ex.Offset, "The offset of the repeated key.");
    }

    /// <summary>
    /// Verifies that a key that repeats an earlier one and whose value is malformed is reported at the malformed value,
    /// which is read before the key is assigned, rather than as a repeated key.
    /// </summary>
    /// <param name="toml">The document, whose last key repeats an earlier one and holds a malformed value.</param>
    /// <param name="message">The name of the resource string the error carries.</param>
    /// <param name="column">The expected 1-based column of the error.</param>
    [TestMethod]
    [DataRow("a = 1\na = 01\n", nameof(TomlResourceStrings.Format_Invalid_TomlInvalidNumber), 7, DisplayName = "malformed number")]
    [DataRow("a = 1\na = { b = 1, b = 2 }\n", nameof(TomlResourceStrings.Format_Invalid_TomlDuplicateKey), 14, DisplayName = "inline table that repeats a key of its own")]
    [DataRow("a = 1\na = [1, \"x]\n", nameof(TomlResourceStrings.Format_Invalid_TomlUnterminatedString), 12, DisplayName = "unterminated string in an array")]
    public void Build_WhenARepeatedKeyHoldsAMalformedValue_ShouldReportTheValue(string toml, string message, int column)
    {
        byte[] source = Encoding.UTF8.GetBytes(toml);

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth).Parse(source);
        });

        Assert.AreEqual(TomlResourceStrings.ResourceManager.GetString(message, CultureInfo.CurrentCulture), ex.Message);
        Assert.AreEqual(2, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
    }
}
