// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlScalarResolverTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the implicit typing of plain scalars by <see cref="YamlScalarResolver" />, held to
/// <see cref="YamlScalarResolverReference" />, the resolver it replaced, and to
/// <see cref="double.Parse(string, NumberStyles, IFormatProvider?)" /> for the floats. Test methods live in the
/// member-specific partial files (for example <c>YamlScalarResolverTests.Resolve.cs</c>).
/// </summary>
[TestClass]
public partial class YamlScalarResolverTests
{
    /// <summary>The two schemas whose rules the resolver applies.</summary>
    private static readonly YamlSpecVersion[] s_versions = [YamlSpecVersion.V1_2, YamlSpecVersion.V1_1];

    /// <summary>
    /// Asserts that a plain scalar resolves, under a schema, to the kind and payload the replaced resolver gives it.
    /// </summary>
    /// <param name="text">The scalar's text.</param>
    /// <param name="version">The schema.</param>
    private static void AssertResolvesAsReference(string text, YamlSpecVersion version)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        YamlValueKind expected = YamlScalarResolverReference.Resolve(utf8, version, out long expectedBits);
        YamlValueKind actual = YamlScalarResolver.Resolve(utf8, version, out long actualBits);

        Assert.AreEqual(expected, actual, $"The kind of '{text}' under {version}.");
        Assert.AreEqual(expectedBits, actualBits, $"The payload of '{text}' under {version}.");
    }

    /// <summary>
    /// Counts the scalars, under a schema, whose kind or payload differs from the replaced resolver's, naming the first
    /// few of them.
    /// </summary>
    /// <param name="utf8">The scalar's text.</param>
    /// <param name="version">The schema.</param>
    /// <param name="mismatches">The descriptions of the first mismatches, to which a mismatch is added.</param>
    /// <returns><c>1</c> when the scalar resolves differently; otherwise <c>0</c>.</returns>
    private static int CountMismatch(ReadOnlySpan<byte> utf8, YamlSpecVersion version, List<string> mismatches)
    {
        YamlValueKind expected = YamlScalarResolverReference.Resolve(utf8, version, out long expectedBits);
        YamlValueKind actual = YamlScalarResolver.Resolve(utf8, version, out long actualBits);
        if (expected == actual && expectedBits == actualBits)
            return 0;

        if (mismatches.Count < 10)
            mismatches.Add($"'{Encoding.UTF8.GetString(utf8)}' under {version}: {actual} {actualBits} rather than {expected} {expectedBits}");

        return 1;
    }

    /// <summary>
    /// Gets the payload <see cref="double.Parse(string, NumberStyles, IFormatProvider?)" /> gives a float's text, which
    /// the resolver's float attempt has always parsed it with.
    /// </summary>
    /// <param name="text">The float's text.</param>
    /// <returns>The raw bits of the parsed value.</returns>
    private static long ParsedBits(string text) =>
        BitConverter.DoubleToInt64Bits(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
}
