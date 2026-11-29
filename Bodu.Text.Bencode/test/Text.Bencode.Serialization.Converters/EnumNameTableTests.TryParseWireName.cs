// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumNameTableTests.TryParseWireName.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="EnumNameTable{T}.TryParseWireName(ReadOnlySpan{byte}, out T)" />.
/// </summary>
public partial class EnumNameTableTests
{
    /// <summary>
    /// Verifies that the UTF-8 encoding of every wire name that survives the round trip through UTF-8 matches, and
    /// returns the member that <see cref="EnumNameTable{T}.TryParse(string, out T)" /> returns for the name, under
    /// every naming policy.
    /// </summary>
    [TestMethod]
    public void TryParseWireName_WhenTextIsWireName_ShouldReturnTheMemberTryParseReturns()
    {
        foreach (NamingPolicy? policy in Policies)
        {
            AssertWireNamesMatch<ShadowedStatus>(policy);
            AssertWireNamesMatch<SwappedStatus>(policy);
            AssertWireNamesMatch<SharedNames>(policy);
            AssertWireNamesMatch<OddNames>(policy);
            AssertWireNamesMatch<DayOfWeek>(policy);
        }
    }

    /// <summary>
    /// Verifies that a wire name that holds a lone surrogate does not match the bytes its UTF-8 encoding writes, which
    /// decode to the name with U+FFFD in place of the surrogate.
    /// </summary>
    [TestMethod]
    public void TryParseWireName_WhenWireNameHoldsLoneSurrogate_ShouldNotMatchItsEncoding()
    {
        var table = new EnumNameTable<ShadowedStatus>(new LoneSurrogateSuffixPolicy());

        bool matched = table.TryParseWireName(Encoding.UTF8.GetBytes("Open\uD800"), out ShadowedStatus value);

        Assert.IsFalse(matched);
        Assert.AreEqual(default, value);
    }

    /// <summary>
    /// Verifies that bytes that are not valid UTF-8 never match, even where the text they decode to, U+FFFD in place of
    /// each invalid sequence, is a wire name, which the text lookup then binds.
    /// </summary>
    /// <param name="hex">The bytes, in hexadecimal.</param>
    [TestMethod]
    [DataRow("FF", DisplayName = "a byte UTF-8 never uses, which decodes to the wire name U+FFFD")]
    [DataRow("80", DisplayName = "a stray continuation byte, which decodes to the wire name U+FFFD")]
    [DataRow("C080", DisplayName = "an overlong encoding")]
    [DataRow("EDA080", DisplayName = "the three bytes a lone surrogate would take")]
    [DataRow("416C706861FF", DisplayName = "a wire name followed by a byte UTF-8 never uses")]
    public void TryParseWireName_WhenBytesAreNotValidUtf8_ShouldNotMatch(string hex)
    {
        var table = new EnumNameTable<OddNames>(namingPolicy: null);

        bool matched = table.TryParseWireName(Convert.FromHexString(hex), out OddNames value);

        Assert.IsFalse(matched);
        Assert.AreEqual(default, value);
    }

    /// <summary>
    /// Verifies that a name is matched only in its own case, so that a CLR name in another case, which the text lookup
    /// binds, and another member's configured name are left to the text lookup.
    /// </summary>
    /// <param name="text">The text to match.</param>
    [TestMethod]
    [DataRow("OPEN", DisplayName = "a CLR name in another case")]
    [DataRow("Closed", DisplayName = "the CLR name of a renamed member")]
    [DataRow("open ", DisplayName = "a wire name padded with white space")]
    [DataRow("open, Open", DisplayName = "a list of wire names")]
    public void TryParseWireName_WhenTextIsNotWholeWireName_ShouldNotMatch(string text)
    {
        var table = new EnumNameTable<ShadowedStatus>(namingPolicy: null);

        bool matched = table.TryParseWireName(Encoding.UTF8.GetBytes(text), out ShadowedStatus value);

        Assert.IsFalse(matched);
        Assert.AreEqual(default, value);
    }

    /// <summary>
    /// Verifies, over every candidate byte string built from the members' names under every naming policy, in many
    /// enumerations, that a candidate matches exactly when it is the UTF-8 encoding of a whole wire name, and that a
    /// match returns the member <see cref="EnumNameTable{T}.TryParse(string, out T)" /> returns for its decoded text.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseWireName_WhenSweptOverCandidateTexts_ShouldMatchExactlyTheWholeWireNames()
    {
        foreach (NamingPolicy? policy in Policies)
        {
            AssertSweep<ShadowedStatus>(policy);
            AssertSweep<SwappedStatus>(policy);
            AssertSweep<SharedNames>(policy);
            AssertSweep<OddNames>(policy);
            AssertSweep<DayOfWeek>(policy);
            AssertSweep<TypeCode>(policy);
            AssertSweep<HttpStatusCode>(policy);
            AssertSweep<ConsoleKey>(policy);
        }
    }

    /// <summary>
    /// Asserts that the UTF-8 encoding of each wire name of <typeparamref name="T" /> that survives the round trip
    /// matches the member the name binds.
    /// </summary>
    /// <typeparam name="T">The enumeration type.</typeparam>
    /// <param name="policy">The naming policy, or <see langword="null" /> for none.</param>
    private static void AssertWireNamesMatch<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>(NamingPolicy? policy)
        where T : struct, Enum
    {
        var table = new EnumNameTable<T>(policy);
        foreach ((string name, T expected) in WireNames<T>(policy))
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(name);
            if (!string.Equals(Encoding.UTF8.GetString(utf8), name, StringComparison.Ordinal))
                continue;

            string label = $"{typeof(T).Name} under {policy?.GetType().Name ?? "no policy"}: '{name}'";
            Assert.IsTrue(table.TryParseWireName(utf8, out T value), label);
            Assert.IsTrue(table.TryParse(name, out T parsed), label);
            Assert.AreEqual(parsed, value, label);
            Assert.AreEqual(expected, value, label);
        }
    }

    /// <summary>
    /// Asserts that each candidate byte string built from the names of <typeparamref name="T" /> matches exactly when it
    /// is the UTF-8 encoding of a whole wire name, and returns what the text lookup returns when it does.
    /// </summary>
    /// <typeparam name="T">The enumeration type.</typeparam>
    /// <param name="policy">The naming policy, or <see langword="null" /> for none.</param>
    private static void AssertSweep<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>(NamingPolicy? policy)
        where T : struct, Enum
    {
        var table = new EnumNameTable<T>(policy);
        Dictionary<string, T> wireNames = WireNames<T>(policy);
        IEnumerable<string> sources = wireNames.Keys
            .Concat(Enum.GetNames<T>())
            .Concat(Policies.OfType<NamingPolicy>().SelectMany(static other => Enum.GetNames<T>().Select(other.ConvertName)));

        foreach (byte[] candidate in Candidates(sources))
        {
            string text = Encoding.UTF8.GetString(candidate);
            bool expected = wireNames.ContainsKey(text) && Encoding.UTF8.GetBytes(text).AsSpan().SequenceEqual(candidate);

            bool matched = table.TryParseWireName(candidate, out T value);

            if (matched != expected)
                Assert.Fail($"{typeof(T).Name} under {policy?.GetType().Name ?? "no policy"}: {Convert.ToHexString(candidate)} matched {matched}, expected {expected}.");

            if (matched && (!table.TryParse(text, out T parsed) || !parsed.Equals(value)))
                Assert.Fail($"{typeof(T).Name} under {policy?.GetType().Name ?? "no policy"}: {Convert.ToHexString(candidate)} matched {value}, which the text lookup does not return.");

            if (!matched && !value.Equals(default(T)))
                Assert.Fail($"{typeof(T).Name} under {policy?.GetType().Name ?? "no policy"}: {Convert.ToHexString(candidate)} did not match but returned {value}.");
        }
    }
}
