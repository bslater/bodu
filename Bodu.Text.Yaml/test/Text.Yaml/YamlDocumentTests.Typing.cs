// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.Typing.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Document;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies implicit scalar typing under the YAML 1.2 core and YAML 1.1 schemas: booleans, the Norway problem,
/// integer radices, digit grouping, and the special floating-point forms.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>Verifies that the YAML 1.2 core schema keeps <c>no</c> a string (the Norway problem).</summary>
    [TestMethod]
    public void Parse_WhenNorwayUnderV12_ShouldStayString()
    {
        using var doc = YamlDocument.Parse("country: no\n");
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("country").ValueKind);
        Assert.AreEqual("no", doc.RootElement.GetProperty("country").GetString());
    }

    /// <summary>Verifies that the YAML 1.1 schema treats <c>no</c> as the boolean false.</summary>
    [TestMethod]
    public void Parse_WhenNorwayUnderV11_ShouldBeBoolean()
    {
        using var doc = YamlDocument.Parse("country: no\n", new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.AreEqual(YamlValueKind.Boolean, doc.RootElement.GetProperty("country").ValueKind);
        Assert.IsFalse(doc.RootElement.GetProperty("country").GetBoolean());
    }

    /// <summary>Verifies that boolean case variants are recognized under the core schema.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenBooleanCaseVariants_ShouldResolveToBoolean()
    {
        using var doc = YamlDocument.Parse("a: true\nb: True\nc: TRUE\nd: false\ne: False\n");
        Assert.IsTrue(doc.RootElement.GetProperty("a").GetBoolean());
        Assert.IsTrue(doc.RootElement.GetProperty("b").GetBoolean());
        Assert.IsTrue(doc.RootElement.GetProperty("c").GetBoolean());
        Assert.IsFalse(doc.RootElement.GetProperty("d").GetBoolean());
        Assert.IsFalse(doc.RootElement.GetProperty("e").GetBoolean());
    }

    /// <summary>Verifies that <c>yes</c>/<c>no</c> stay strings under 1.2 but are booleans under 1.1.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenYesNoUnderBothVersions_ShouldFollowSchema()
    {
        using var d12 = YamlDocument.Parse("a: NO\nb: YES\n");
        Assert.AreEqual(YamlValueKind.String, d12.RootElement.GetProperty("a").ValueKind);
        Assert.AreEqual(YamlValueKind.String, d12.RootElement.GetProperty("b").ValueKind);

        using var d11 = YamlDocument.Parse("a: NO\nb: YES\n", new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.IsFalse(d11.RootElement.GetProperty("a").GetBoolean());
        Assert.IsTrue(d11.RootElement.GetProperty("b").GetBoolean());
    }

    /// <summary>Verifies that hexadecimal and negative integers resolve.</summary>
    [TestMethod]
    public void Parse_WhenHexAndNegativeIntegers_ShouldResolve()
    {
        using var doc = YamlDocument.Parse("hex: 0x1F\nneg: -42\n");
        Assert.AreEqual(31L, doc.RootElement.GetProperty("hex").GetInt64());
        Assert.AreEqual(-42L, doc.RootElement.GetProperty("neg").GetInt64());
    }

    /// <summary>Verifies that hexadecimal and octal integer forms resolve.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenHexAndOctalIntegers_ShouldResolve()
    {
        using var doc = YamlDocument.Parse("hex: 0x1A\noct: 0o12\n");
        Assert.AreEqual(26L, doc.RootElement.GetProperty("hex").GetInt64());
        Assert.AreEqual(10L, doc.RootElement.GetProperty("oct").GetInt64());
    }

    /// <summary>Verifies that an unsigned hexadecimal literal resolves to an integer under the core schema.</summary>
    [TestMethod]
    public void Parse_WhenUnsignedHexLiteral_ForV12_ShouldResolveInteger()
    {
        using var doc = YamlDocument.Parse("v: 0xF\n");
        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(15L, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>Verifies that a signed hexadecimal literal is not an integer and stays a string under the core schema.</summary>
    [TestMethod]
    public void Parse_WhenSignedHexLiteral_ForV12_ShouldStayString()
    {
        using var doc = YamlDocument.Parse("v: -0xF\n");
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual("-0xF", doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that a signed literal in the core schema's <c>0o</c> octal form, which takes no sign, stays a string
    /// under YAML 1.1, whose own octal form is the leading-zero one.
    /// </summary>
    [TestMethod]
    public void Parse_WhenSignedCoreOctalLiteral_ForV11_ShouldStayString()
    {
        using var doc = YamlDocument.Parse("v: -0o7\n", new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual("-0o7", doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>Verifies that an integer just above 2^53 is preserved exactly rather than rounded through a double.</summary>
    [TestMethod]
    public void Parse_WhenIntegerAbovePow2_53_ShouldPreserveExactValue()
    {
        using var doc = YamlDocument.Parse("v: 9007199254740993\n");
        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(9007199254740993L, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>Verifies that <see cref="long.MaxValue" /> resolves to an integer with its exact value.</summary>
    [TestMethod]
    public void Parse_WhenInt64MaxValue_ShouldResolveExactly()
    {
        using var doc = YamlDocument.Parse("v: 9223372036854775807\n");
        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(long.MaxValue, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>
    /// Verifies that an integer beyond the profile's 64-bit integer range is not silently coerced to a lossy integer.
    /// </summary>
    [TestMethod]
    public void Parse_WhenIntegerBeyondInt64Range_ShouldNotResolveToInteger()
    {
        using var doc = YamlDocument.Parse("v: 18446744073709551615\n");
        Assert.AreNotEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
    }

    /// <summary>
    /// Verifies that a hexadecimal or octal literal beyond the signed 64-bit range stays a string under the YAML 1.2
    /// core schema, as an out-of-range decimal does, rather than wrapping to another integer.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    [TestMethod]
    [DataRow("0x12000000000000000", DisplayName = "hexadecimal that wraps to 2^61")]
    [DataRow("0o2600000000000000000000", DisplayName = "octal that wraps to 6 times 2^60")]
    [DataRow("0o2777777777777777777777", DisplayName = "octal that wraps to the maximum 64-bit integer")]
    public void Parse_WhenRadixIntegerExceedsInt64Range_ForV12Core_ShouldStayString(string scalar)
    {
        using var doc = YamlDocument.Parse($"v: {scalar}\n");

        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that a hexadecimal or octal literal beyond the signed 64-bit range stays a string under YAML 1.1, in
    /// the core forms and the YAML 1.1 signed, grouped and leading-zero forms, rather than wrapping to another integer.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    [TestMethod]
    [DataRow("0x12000000000000000", DisplayName = "hexadecimal that wraps to 2^61")]
    [DataRow("-0x12000000000000000", DisplayName = "negative hexadecimal that wraps to -2^61")]
    [DataRow("0x1_2000_0000_0000_0000", DisplayName = "grouped hexadecimal that wraps to 2^61")]
    [DataRow("0o2600000000000000000000", DisplayName = "core octal that wraps to 6 times 2^60")]
    [DataRow("0o2777777777777777777777", DisplayName = "core octal that wraps to the maximum 64-bit integer")]
    [DataRow("02600000000000000000000", DisplayName = "leading-zero octal that wraps to 6 times 2^60")]
    [DataRow("02777777777777777777777", DisplayName = "leading-zero octal that wraps to the maximum 64-bit integer")]
    [DataRow("-03000000000000000000000", DisplayName = "negative leading-zero octal that wraps to the minimum 64-bit integer")]
    public void Parse_WhenRadixIntegerExceedsInt64Range_ForV11_ShouldStayString(string scalar)
    {
        var options = new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that a hexadecimal or octal literal at the limit of the signed 64-bit range still resolves to that
    /// integer exactly, under the version whose forms it uses.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    /// <param name="version">The specification version the scalar is read under.</param>
    /// <param name="expected">The integer the scalar resolves to.</param>
    [TestMethod]
    [DataRow("0x7FFFFFFFFFFFFFFF", YamlSpecVersion.V1_2, long.MaxValue, DisplayName = "the maximum in hexadecimal")]
    [DataRow("0o777777777777777777777", YamlSpecVersion.V1_2, long.MaxValue, DisplayName = "the maximum in octal")]
    [DataRow("0x7FFFFFFFFFFFFFFF", YamlSpecVersion.V1_1, long.MaxValue, DisplayName = "the maximum in YAML 1.1 hexadecimal")]
    [DataRow("0777777777777777777777", YamlSpecVersion.V1_1, long.MaxValue, DisplayName = "the maximum in YAML 1.1 octal")]
    [DataRow("-0x8000000000000000", YamlSpecVersion.V1_1, long.MinValue, DisplayName = "the minimum in YAML 1.1 hexadecimal")]
    [DataRow("-01000000000000000000000", YamlSpecVersion.V1_1, long.MinValue, DisplayName = "the minimum in YAML 1.1 octal")]
    public void Parse_WhenRadixIntegerIsAtInt64Limit_ShouldResolveExactly(string scalar, YamlSpecVersion version, long expected)
    {
        var options = new YamlDocumentOptions { SpecVersion = version };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(expected, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>Verifies that binary integers and underscore digit groups resolve under YAML 1.1.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenBinaryAndUnderscoreDigits_ForV11_ShouldResolve()
    {
        using var doc = YamlDocument.Parse(
            "bin: 0b1010\nbig: 1_000\nflt: 1_000.5\n",
            new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.AreEqual(10L, doc.RootElement.GetProperty("bin").GetInt64());
        Assert.AreEqual(1000L, doc.RootElement.GetProperty("big").GetInt64());
        Assert.AreEqual(1000.5, doc.RootElement.GetProperty("flt").GetDouble());
    }

    /// <summary>Verifies that float special forms resolve.</summary>
    [TestMethod]
    public void Parse_WhenFloatSpecials_ShouldResolve()
    {
        using var doc = YamlDocument.Parse("inf: .inf\nninf: -.Inf\nnan: .nan\nexp: 1e3\n");
        Assert.IsTrue(double.IsPositiveInfinity(doc.RootElement.GetProperty("inf").GetDouble()));
        Assert.IsTrue(double.IsNegativeInfinity(doc.RootElement.GetProperty("ninf").GetDouble()));
        Assert.IsTrue(double.IsNaN(doc.RootElement.GetProperty("nan").GetDouble()));
        Assert.AreEqual(1000.0, doc.RootElement.GetProperty("exp").GetDouble());
    }

    /// <summary>Verifies that the special floating-point forms resolve to infinity and NaN.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenSpecialFloatForms_ShouldResolve()
    {
        using var doc = YamlDocument.Parse("a: .inf\nb: -.inf\nc: .Inf\nd: .nan\n");
        Assert.IsTrue(double.IsPositiveInfinity(doc.RootElement.GetProperty("a").GetDouble()));
        Assert.IsTrue(double.IsNegativeInfinity(doc.RootElement.GetProperty("b").GetDouble()));
        Assert.IsTrue(double.IsPositiveInfinity(doc.RootElement.GetProperty("c").GetDouble()));
        Assert.IsTrue(double.IsNaN(doc.RootElement.GetProperty("d").GetDouble()));
    }

    /// <summary>
    /// Verifies that colon-separated base-60 ("sexagesimal") scalars remain strings under the YAML 1.2 core schema,
    /// so tokens such as a time-of-day, a port range, or a git duration are never silently reinterpreted as numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("22:22")]
    [DataRow("1:2:3")]
    [DataRow("190:20:30")]
    [DataRow("22:22:22.5")]
    public void Parse_WhenSexagesimalUnderV12_ShouldStayString(string scalar)
    {
        using var doc = YamlDocument.Parse($"v: {scalar}\n");
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that colon-separated base-60 ("sexagesimal") scalars remain strings even under the YAML 1.1 schema.
    /// The historical 1.1 schema resolved <c>base-60</c> integers and floats - a notorious footgun that silently
    /// turned MAC-address-like or time-like values into large numbers - so this parser deliberately does not honor it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("22:22")]
    [DataRow("1:2:3")]
    [DataRow("190:20:30")]
    public void Parse_WhenSexagesimalUnderV11_ShouldStayString(string scalar)
    {
        using var doc = YamlDocument.Parse($"v: {scalar}\n", new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that a leading-zero integer is read as octal under YAML 1.1, where the legacy schema treats
    /// <c>0NNN</c> as base-8.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenLeadingZeroInteger_ForV11_ShouldResolveAsOctal()
    {
        using var doc = YamlDocument.Parse("a: 010\nb: 0777\n", new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.AreEqual(8L, doc.RootElement.GetProperty("a").GetInt64());
        Assert.AreEqual(511L, doc.RootElement.GetProperty("b").GetInt64());
    }

    /// <summary>
    /// Verifies that the same leading-zero integer is read as decimal under the YAML 1.2 core schema, whose integer
    /// production is plain base-10. The identical literal <c>010</c> therefore means 8 under 1.1 but 10 under 1.2 - the
    /// version-dependent octal ambiguity is pinned on both sides so the divergence stays intentional.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenLeadingZeroInteger_ForV12Core_ShouldResolveAsDecimal()
    {
        using var doc = YamlDocument.Parse("a: 010\nb: 0777\n");
        Assert.AreEqual(10L, doc.RootElement.GetProperty("a").GetInt64());
        Assert.AreEqual(777L, doc.RootElement.GetProperty("b").GetInt64());
    }

    /// <summary>
    /// Verifies that a leading-zero token containing a non-octal digit stays a string under YAML 1.1. Because a
    /// leading zero denotes octal in the 1.1 schema, tokens such as <c>083</c> or <c>09</c> match no 1.1 integer
    /// production and must not be silently read as decimals (the js-yaml#684 class of bug).
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("083")]
    [DataRow("09")]
    [DataRow("0899")]
    public void Parse_WhenLeadingZeroHasNonOctalDigit_ForV11_ShouldStayString(string scalar)
    {
        using var doc = YamlDocument.Parse($"v: {scalar}\n", new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 });
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that the same leading-zero non-octal token is read as a decimal integer under the YAML 1.2 core
    /// schema, which has no octal-by-leading-zero rule, so <c>083</c> resolves to 83.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenLeadingZeroHasNonOctalDigit_ForV12Core_ShouldResolveAsDecimal()
    {
        using var doc = YamlDocument.Parse("v: 083\n");
        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(83L, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>
    /// Verifies that ISO-8601-like date and timestamp scalars remain strings under the YAML 1.2 core schema, which -
    /// unlike YAML 1.1 - carries no implicit <c>!!timestamp</c> resolution, so a date is never coerced to a number.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("2002-12-14")]
    [DataRow("2001-12-14T21:59:43.10-05:00")]
    [DataRow("2001-12-14t21:59:43.10-05:00")]
    [DataRow("2001-12-15 2:59:43.10")]
    public void Parse_WhenTimestampLikeScalar_ForV12Core_ShouldStayString(string scalar)
    {
        using var doc = YamlDocument.Parse($"when: {scalar}\n");
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("when").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("when").GetString());
    }

    /// <summary>Verifies that every recognized null spelling and the empty value resolve to the null kind.</summary>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("~")]
    [DataRow("null")]
    [DataRow("Null")]
    [DataRow("NULL")]
    public void Parse_WhenNullSpelling_ShouldResolveToNull(string scalar)
    {
        using var doc = YamlDocument.Parse($"v: {scalar}\n");
        Assert.AreEqual(YamlValueKind.Null, doc.RootElement.GetProperty("v").ValueKind);
    }

    /// <summary>
    /// Verifies that null spellings borrowed from other languages are not recognized and stay strings, so the null
    /// set is exactly the three case forms and <c>~</c> rather than an open-ended list.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("None")]
    [DataRow("nil")]
    [DataRow("NuLL")]
    [DataRow("nan")]
    public void Parse_WhenNonCanonicalNullSpelling_ShouldStayString(string scalar)
    {
        using var doc = YamlDocument.Parse($"v: {scalar}\n");
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that floating-point literals with a bare leading or trailing decimal point resolve to floats, matching
    /// the YAML 1.2 core float production which permits <c>.5</c> and <c>5.</c>.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenBareDecimalPointFloats_ShouldResolve()
    {
        using var doc = YamlDocument.Parse("a: .5\nb: 5.\n");
        Assert.AreEqual(YamlValueKind.Float, doc.RootElement.GetProperty("a").ValueKind);
        Assert.AreEqual(0.5, doc.RootElement.GetProperty("a").GetDouble());
        Assert.AreEqual(YamlValueKind.Float, doc.RootElement.GetProperty("b").ValueKind);
        Assert.AreEqual(5.0, doc.RootElement.GetProperty("b").GetDouble());
    }

    /// <summary>
    /// Verifies that a YAML 1.1 octal, binary or hexadecimal integer resolves with its sign, as the YAML 1.1 int type
    /// allows, and that the unsigned forms resolve to the same magnitude.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    /// <param name="expected">The integer the scalar resolves to.</param>
    [TestMethod]
    [DataRow("-02472256", -685230L, DisplayName = "negative octal")]
    [DataRow("02472256", 685230L, DisplayName = "octal")]
    [DataRow("+071_352", 29418L, DisplayName = "positive octal with a digit group")]
    [DataRow("071_352", 29418L, DisplayName = "octal with a digit group")]
    [DataRow("-017", -15L, DisplayName = "short negative octal")]
    [DataRow(
        "-0b1000000000000000000000000000000000000000000000000000000000000000",
        long.MinValue,
        DisplayName = "the minimum 64-bit integer in binary")]
    [DataRow(
        "0b111111111111111111111111111111111111111111111111111111111111111",
        long.MaxValue,
        DisplayName = "the maximum 64-bit integer in binary")]
    [DataRow("-0b101", -5L, DisplayName = "negative binary")]
    [DataRow("+0b1010_1010", 170L, DisplayName = "positive binary with a digit group")]
    [DataRow("-0x1F", -31L, DisplayName = "negative hexadecimal")]
    [DataRow("+0x1F", 31L, DisplayName = "positive hexadecimal")]
    [DataRow("0x1F", 31L, DisplayName = "hexadecimal")]
    public void Parse_WhenSignedRadixInteger_ForV11_ShouldResolveWithSign(string scalar, long expected)
    {
        var options = new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(expected, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>
    /// Verifies that a scalar whose digits begin with an underscore stays a string under YAML 1.1, whose int type
    /// allows a digit-group underscore only after the first digit.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    [TestMethod]
    [DataRow("_123")]
    [DataRow("-_123")]
    [DataRow("+_123")]
    [DataRow("_017")]
    [DataRow("_0b101")]
    [DataRow("_0x1F")]
    public void Parse_WhenUnderscoreBeginsDigits_ForV11_ShouldStayString(string scalar)
    {
        var options = new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that a float-shaped scalar whose digits begin with an underscore stays a string under YAML 1.1, whose
    /// float type begins every form, after any sign, with a digit or the decimal point, as an integer whose digits
    /// begin with an underscore does.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    [TestMethod]
    [DataRow("_1.5")]
    [DataRow("-_1.5")]
    [DataRow("+_.5")]
    [DataRow("_.5")]
    public void Parse_WhenUnderscoreBeginsFloatDigits_ForV11_ShouldStayString(string scalar)
    {
        var options = new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that a float with no integer part whose decimal point is followed directly by an underscore stays a
    /// string under YAML 1.1, whose float type requires a digit right after such a point, with or without a sign.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    [TestMethod]
    [DataRow("._5")]
    [DataRow("+._5")]
    [DataRow("-._5")]
    public void Parse_WhenUnderscoreFollowsLeadingPoint_ForV11_ShouldStayString(string scalar)
    {
        var options = new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(scalar, doc.RootElement.GetProperty("v").GetString());
    }

    /// <summary>
    /// Verifies that under YAML 1.1 a float whose digits are grouped with underscores after its first digit still
    /// resolves, with or without a sign, and with or without an integer part.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    /// <param name="expected">The value the scalar resolves to.</param>
    [TestMethod]
    [DataRow("1_000.5", 1000.5)]
    [DataRow("-1_0.5", -10.5)]
    [DataRow("+1_0.25", 10.25)]
    [DataRow(".5_0", 0.5)]
    [DataRow("1.5_0", 1.5)]
    public void Parse_WhenUnderscoreFollowsFirstFloatDigit_ForV11_ShouldResolveFloat(string scalar, double expected)
    {
        var options = new YamlDocumentOptions { SpecVersion = YamlSpecVersion.V1_1 };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.Float, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(expected, doc.RootElement.GetProperty("v").GetDouble());
    }

    /// <summary>
    /// Verifies that the YAML 1.2 core schema still gives a binary or hexadecimal form no sign and reads a signed
    /// leading-zero integer as decimal, so the YAML 1.1 forms leave the default version unchanged.
    /// </summary>
    [TestMethod]
    public void Parse_WhenSignedRadixInteger_ForV12Core_ShouldKeepCoreReading()
    {
        using var doc = YamlDocument.Parse("bin: -0b101\nhex: +0x1F\noct: -02472256\nund: _123\n");

        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("bin").ValueKind);
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("hex").ValueKind);
        Assert.AreEqual(-2472256L, doc.RootElement.GetProperty("oct").GetInt64());
        Assert.AreEqual(YamlValueKind.String, doc.RootElement.GetProperty("und").ValueKind);
    }

    /// <summary>
    /// Verifies that a run of decimal digits after an optional sign resolves to its decimal value on either side of 18
    /// digits, the most a plain scalar is read with in one pass, and that YAML 1.1 still reads a run that begins with a
    /// zero as octal.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    /// <param name="version">The specification version the scalar is read under.</param>
    /// <param name="expected">The integer the scalar resolves to.</param>
    [TestMethod]
    [DataRow("0", YamlSpecVersion.V1_2, 0L)]
    [DataRow("-0", YamlSpecVersion.V1_2, 0L)]
    [DataRow("+7", YamlSpecVersion.V1_2, 7L)]
    [DataRow("007", YamlSpecVersion.V1_2, 7L)]
    [DataRow("-007", YamlSpecVersion.V1_2, -7L)]
    [DataRow("999999999999999999", YamlSpecVersion.V1_2, 999_999_999_999_999_999L)]
    [DataRow("-999999999999999999", YamlSpecVersion.V1_2, -999_999_999_999_999_999L)]
    [DataRow("1000000000000000000", YamlSpecVersion.V1_2, 1_000_000_000_000_000_000L)]
    [DataRow("-9223372036854775808", YamlSpecVersion.V1_2, long.MinValue)]
    [DataRow("0000000000000000042", YamlSpecVersion.V1_2, 42L)]
    [DataRow("0", YamlSpecVersion.V1_1, 0L)]
    [DataRow("-0", YamlSpecVersion.V1_1, 0L)]
    [DataRow("017", YamlSpecVersion.V1_1, 15L)]
    [DataRow("-017", YamlSpecVersion.V1_1, -15L)]
    [DataRow("999999999999999999", YamlSpecVersion.V1_1, 999_999_999_999_999_999L)]
    [DataRow("9223372036854775807", YamlSpecVersion.V1_1, long.MaxValue)]
    public void Parse_WhenDecimalDigitsAreEitherSideOf18_ShouldResolveTheirValue(string scalar, YamlSpecVersion version, long expected)
    {
        var options = new YamlDocumentOptions { SpecVersion = version };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(YamlValueKind.Integer, doc.RootElement.GetProperty("v").ValueKind);
        Assert.AreEqual(expected, doc.RootElement.GetProperty("v").GetInt64());
    }

    /// <summary>
    /// Verifies that a plain scalar is read as the kind its first byte allows: a word that begins with any letter but
    /// those of the null and Boolean forms is a string, and a word that begins with one of those letters is a string
    /// unless it is one of the forms, under either version.
    /// </summary>
    /// <param name="scalar">The plain scalar.</param>
    /// <param name="version">The specification version the scalar is read under.</param>
    /// <param name="expected">The kind the scalar resolves to.</param>
    [TestMethod]
    [DataRow("yes", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("yes", YamlSpecVersion.V1_1, YamlValueKind.Boolean)]
    [DataRow("On", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("On", YamlSpecVersion.V1_1, YamlValueKind.Boolean)]
    [DataRow("Y", YamlSpecVersion.V1_1, YamlValueKind.Boolean)]
    [DataRow("off", YamlSpecVersion.V1_1, YamlValueKind.Boolean)]
    [DataRow("other", YamlSpecVersion.V1_1, YamlValueKind.String)]
    [DataRow("N", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("N", YamlSpecVersion.V1_1, YamlValueKind.Boolean)]
    [DataRow("Null", YamlSpecVersion.V1_2, YamlValueKind.Null)]
    [DataRow("nothing", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("~", YamlSpecVersion.V1_2, YamlValueKind.Null)]
    [DataRow("~x", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("TRUE", YamlSpecVersion.V1_2, YamlValueKind.Boolean)]
    [DataRow("Truest", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("False", YamlSpecVersion.V1_1, YamlValueKind.Boolean)]
    [DataRow("e3", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("Infinity", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow(".5", YamlSpecVersion.V1_2, YamlValueKind.Float)]
    [DataRow("-.inf", YamlSpecVersion.V1_2, YamlValueKind.Float)]
    [DataRow("+", YamlSpecVersion.V1_2, YamlValueKind.String)]
    [DataRow("-x", YamlSpecVersion.V1_1, YamlValueKind.String)]
    [DataRow("1e3", YamlSpecVersion.V1_2, YamlValueKind.Float)]
    [DataRow("12a", YamlSpecVersion.V1_2, YamlValueKind.String)]
    public void Parse_WhenPlainScalarBeginsWithAByte_ShouldResolveTheKindItAllows(string scalar, YamlSpecVersion version, YamlValueKind expected)
    {
        var options = new YamlDocumentOptions { SpecVersion = version };
        using var doc = YamlDocument.Parse($"v: {scalar}\n", options);

        Assert.AreEqual(expected, doc.RootElement.GetProperty("v").ValueKind);
    }
}
