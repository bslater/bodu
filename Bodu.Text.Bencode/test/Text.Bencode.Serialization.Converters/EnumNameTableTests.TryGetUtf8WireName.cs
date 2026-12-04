// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumNameTableTests.TryGetUtf8WireName.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="EnumNameTable{T}.TryGetUtf8WireName(T, out byte[])" />.
/// </summary>
public partial class EnumNameTableTests
{
    /// <summary>
    /// Verifies that every member's UTF-8 wire name is the encoding of the name
    /// <see cref="EnumNameTable{T}.TryFormat(T, out string)" /> gives it, made as the writer encodes a string, under every
    /// naming policy, a name holding a lone surrogate and a value several members share included.
    /// </summary>
    [TestMethod]
    public void TryGetUtf8WireName_WhenValueIsMember_ShouldReturnTheEncodingOfItsName()
    {
        foreach (NamingPolicy? policy in Policies)
        {
            AssertUtf8WireNames<ShadowedStatus>(policy);
            AssertUtf8WireNames<SharedNames>(policy);
            AssertUtf8WireNames<OddNames>(policy);
            AssertUtf8WireNames<DayOfWeek>(policy);
            AssertUtf8WireNames<HttpStatusCode>(policy);
            AssertUtf8WireNames<ConsoleKey>(policy);
        }
    }

    /// <summary>
    /// Verifies that a value that is no member, a combination of flags or an undefined bit, has no UTF-8 wire name, and
    /// is left to <see cref="EnumNameTable{T}.TryFormat(T, out string)" />.
    /// </summary>
    /// <param name="bits">The value's underlying bits.</param>
    [TestMethod]
    [DataRow(3, DisplayName = "a combination of flags")]
    [DataRow(256, DisplayName = "an undefined bit")]
    public void TryGetUtf8WireName_WhenValueIsNotMember_ShouldReturnFalse(int bits)
    {
        var table = new EnumNameTable<OddNames>(namingPolicy: null);

        bool found = table.TryGetUtf8WireName((OddNames)bits, out byte[]? utf8WireName);

        Assert.IsFalse(found);
        Assert.IsNull(utf8WireName);
    }

    /// <summary>
    /// Asserts that the UTF-8 wire name of each member of <typeparamref name="T" /> is the encoding of the name the table
    /// formats it as.
    /// </summary>
    /// <typeparam name="T">The enumeration type.</typeparam>
    /// <param name="policy">The naming policy, or <see langword="null" /> for none.</param>
    private static void AssertUtf8WireNames<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>(NamingPolicy? policy)
        where T : struct, Enum
    {
        var table = new EnumNameTable<T>(policy);
        foreach (T member in Enum.GetValues<T>())
        {
            string label = $"{typeof(T).Name} under {policy?.GetType().Name ?? "no policy"}: {member}";
            Assert.IsTrue(table.TryFormat(member, out string name), label);
            Assert.IsTrue(table.TryGetUtf8WireName(member, out byte[]? utf8WireName), label);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(name), utf8WireName, label);
        }
    }
}
