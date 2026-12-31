// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.PropertyName.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Assertions;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies how the <see cref="TomlSerializer" /> resolves table keys to members on read: the
/// <see cref="TomlSerializerOptions.PropertyNameCaseInsensitive" /> matching behavior, the precedence of
/// <see cref="PropertyNameAttribute" /> over any naming policy, and the guard on a null attribute name.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that, when case-insensitive matching is enabled, a table key whose casing differs from the member's
    /// CLR name is still bound to that member on read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCaseInsensitiveEnabledAndKeyCasingDiffers_ShouldBindMember()
    {
        var options = new TomlSerializerOptions { PropertyNameCaseInsensitive = true };

        CaseInsensitiveModel model = TomlSerializer.Deserialize<CaseInsensitiveModel>("VALUE = 7\n", options);

        Assert.AreEqual(7, model.Value);
    }

    /// <summary>
    /// Verifies that, under the default (general) options, a table key whose casing differs from the member's CLR name
    /// is treated as unmapped and not bound, because the general default is case-sensitive - matching both
    /// <see cref="System.Text.Json.JsonSerializer" /> and TOML's case-sensitive keys.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDefaultOptionsAndKeyCasingDiffers_ShouldNotBindMember()
    {
        CaseInsensitiveModel model = TomlSerializer.Deserialize<CaseInsensitiveModel>("VALUE = 7\n");

        Assert.AreEqual(0, model.Value);
    }

    /// <summary>
    /// Verifies that the <see cref="TomlSerializerDefaults.Web" /> preset retains case-insensitive matching, so a table
    /// key whose casing differs from the member's CLR name is still bound.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenWebDefaultsAndKeyCasingDiffers_ShouldBindMember()
    {
        var options = new TomlSerializerOptions(TomlSerializerDefaults.Web);

        CaseInsensitiveModel model = TomlSerializer.Deserialize<CaseInsensitiveModel>("VALUE = 7\n", options);

        Assert.AreEqual(7, model.Value);
    }

    /// <summary>
    /// Verifies that, when case-insensitive matching is disabled, a table key whose casing differs from the member's
    /// CLR name is treated as unmapped and silently skipped, so the member retains its default value.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCaseSensitiveAndKeyCasingDiffers_ShouldNotBindMember()
    {
        var options = new TomlSerializerOptions { PropertyNameCaseInsensitive = false };

        CaseInsensitiveModel model = TomlSerializer.Deserialize<CaseInsensitiveModel>("VALUE = 7\n", options);

        Assert.AreEqual(0, model.Value);
    }

    /// <summary>
    /// Verifies that, when case-insensitive matching is disabled, a table key matching the member's CLR name exactly is
    /// bound, confirming the setting narrows rather than disables matching.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCaseSensitiveAndKeyMatchesExactly_ShouldBindMember()
    {
        var options = new TomlSerializerOptions { PropertyNameCaseInsensitive = false };

        CaseInsensitiveModel model = TomlSerializer.Deserialize<CaseInsensitiveModel>("Value = 7\n", options);

        Assert.AreEqual(7, model.Value);
    }

    /// <summary>
    /// Verifies that <see cref="PropertyNameAttribute" /> on a member overrides an active naming policy on both
    /// write and read, so the member is keyed by its explicit name while a sibling without the attribute follows the
    /// policy.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenExplicitNameAndNamingPolicy_ShouldPreferExplicitName()
    {
        var options = new TomlSerializerOptions { PropertyNamingPolicy = NamingPolicy.CamelCase };
        var original = new ExplicitNameModel { FirstName = "a", LastName = "b" };

        string text = TomlSerializer.Serialize(original, options);

        // FirstName follows the camel-case policy; LastName keeps its explicit wire name "surname".
        Assert.AreEqual("firstName = \"a\"\nsurname = \"b\"\n", text);

        ExplicitNameModel roundTripped = TomlSerializer.Deserialize<ExplicitNameModel>(text, options);
        Assert.AreEqual("a", roundTripped.FirstName);
        Assert.AreEqual("b", roundTripped.LastName);
    }

    /// <summary>
    /// Verifies that a table key matching the member's CLR name rather than its overriding
    /// <see cref="PropertyNameAttribute" /> wire name is not bound, since reads match on the wire name only.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyMatchesClrNameNotWireName_ShouldNotBindMember()
    {
        // The wire name is "id"; a key of "Identifier" (the CLR name) must not bind.
        RenamedKeyModel model = TomlSerializer.Deserialize<RenamedKeyModel>("Identifier = 5\n");

        Assert.AreEqual(0, model.Identifier);
    }

    /// <summary>
    /// Verifies that a table key matching the overriding <see cref="PropertyNameAttribute" /> wire name is bound on
    /// read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyMatchesWireName_ShouldBindMember()
    {
        RenamedKeyModel model = TomlSerializer.Deserialize<RenamedKeyModel>("id = 5\n");

        Assert.AreEqual(5, model.Identifier);
    }

    /// <summary>
    /// Verifies that, under case-insensitive matching, the same member targeted by two keys of differing casing binds
    /// twice and is rejected with <see cref="TomlSerializationException" />, since a member may be assigned only once.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyBindsSameMemberTwice_ShouldThrowTomlSerializationException()
    {
        var options = new TomlSerializerOptions { PropertyNameCaseInsensitive = true };

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<CaseInsensitiveModel>("Value = 1\nvalue = 2\n", options);
        });

        Assert.IsTrue(ex.Message.Contains("value", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that, under case-insensitive matching, a key that matches its member and whose value cannot be read is
    /// reported with the key as the document spells it rather than as the member's wire name.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCaseInsensitiveKeyMatchesAndItsValueFails_ShouldReportTheKeyAsSpelled()
    {
        var options = new TomlSerializerOptions { PropertyNameCaseInsensitive = true };

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<CaseInsensitiveModel>("vALUE = \"x\"\n", options);
        });

        Assert.AreEqual("vALUE", ex.Path);
    }

    /// <summary>
    /// Verifies that a member two keys bind under case-insensitive matching is rejected with the second key as the
    /// document spells it, again when the document is read a second time and the lookup expects the member to follow
    /// itself.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyBindsSameMemberTwiceInASecondRead_ShouldReportTheSecondKeyAsSpelled()
    {
        var options = new TomlSerializerOptions { PropertyNameCaseInsensitive = true };
        const string Toml = "VALUE = 1\nvalue = 2\n";

        TomlSerializationException first = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<CaseInsensitiveModel>(Toml, options);
        });
        TomlSerializationException second = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<CaseInsensitiveModel>(Toml, options);
        });

        Assert.AreEqual("The property 'value' appears more than once.", first.Message);
        Assert.AreEqual(first.Message, second.Message);
    }

    /// <summary>
    /// Verifies that constructing <see cref="PropertyNameAttribute" /> with a null name throws
    /// <see cref="ArgumentNullException" />, naming the <c>name</c> parameter.
    /// </summary>
    [TestMethod]
    public void PropertyNameAttribute_WhenNameNull_ShouldThrowArgumentNullException()
    {
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentNullException>(() =>
        {
            _ = new PropertyNameAttribute(null!);
        }, "name");
    }

    /// <summary>
    /// A model with a single integer member used to exercise case-sensitive and case-insensitive key matching.
    /// </summary>
    private sealed class CaseInsensitiveModel
    {
        /// <summary>
        /// Gets or sets the integer value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }
    }

    /// <summary>
    /// A model whose two members are named by a camel-case policy except for one that overrides it with an explicit
    /// wire name.
    /// </summary>
    private sealed class ExplicitNameModel
    {
        /// <summary>
        /// Gets or sets the first name, named by the active naming policy.
        /// </summary>
        /// <value>The first name.</value>
        public string FirstName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the last name, named explicitly so the policy does not apply.
        /// </summary>
        /// <value>The last name.</value>
        [PropertyName("surname")]
        public string LastName { get; set; } = string.Empty;
    }

    /// <summary>
    /// A model whose member carries an explicit wire name that differs from its CLR name.
    /// </summary>
    private sealed class RenamedKeyModel
    {
        /// <summary>
        /// Gets or sets the identifier, keyed under the wire name <c>id</c>.
        /// </summary>
        /// <value>The identifier.</value>
        [PropertyName("id")]
        public int Identifier { get; set; }
    }

    /// <summary>
    /// Verifies that a member renamed to the empty key is written under it, quoted, and read back.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenMemberIsRenamedToTheEmptyKey_ShouldRoundTrip()
    {
        string toml = TomlSerializer.Serialize(new EmptyKeyModel { Value = "x" });

        Assert.AreEqual("\"\" = \"x\"\n", toml);
        Assert.AreEqual("x", TomlSerializer.Deserialize<EmptyKeyModel>(toml)!.Value);
    }

    /// <summary>
    /// A model whose member has the empty key.
    /// </summary>
    private sealed class EmptyKeyModel
    {
        /// <summary>Gets or sets the member.</summary>
        /// <value>The string; <see langword="null" /> by default.</value>
        [PropertyName("")]
        public string? Value { get; set; }
    }
}
