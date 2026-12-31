// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.ExtensionData.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies how <see cref="TomlSerializer" /> captures and re-emits unmatched table entries through a member annotated
/// with <see cref="ExtensionDataAttribute" />: overflow capture on read, write-back in document order after the
/// declared members, both the <see cref="TomlObject" /> and <c>IDictionary&lt;string, TomlNode?&gt;</c> target shapes,
/// the get-only dictionary populated in place, and the rejection of unsupported or duplicate extension-data members.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that table entries with no matching member are captured into a settable <see cref="TomlObject" />
    /// extension-data member on read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenUnmatchedKeysAndTomlObjectExtensionData_ShouldCaptureOverflow()
    {
        ObjectExtensionDataModel model = TomlSerializer.Deserialize<ObjectExtensionDataModel>("Name = \"n\"\nalpha = 1\nbeta = 2\n");

        Assert.AreEqual("n", model.Name);
        Assert.IsNotNull(model.Extra);
        Assert.AreEqual(2, model.Extra.Count);
        Assert.IsTrue(model.Extra.ContainsKey("alpha"));
        Assert.IsTrue(model.Extra.ContainsKey("beta"));
    }

    /// <summary>
    /// Verifies that a captured <see cref="TomlObject" /> extension-data member is written back after the type's
    /// declared members in the order the entries were read, since TOML output preserves document order rather than
    /// sorting keys.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenTomlObjectExtensionData_ShouldWriteBackAfterDeclaredMembers()
    {
        ObjectExtensionDataModel model = TomlSerializer.Deserialize<ObjectExtensionDataModel>("Name = \"n\"\nzzz = 9\nalpha = 1\n");

        string rewritten = TomlSerializer.Serialize(model);

        // The declared member Name comes first, then the extension entries in their captured order.
        Assert.AreEqual("Name = \"n\"\nzzz = 9\nalpha = 1\n", rewritten);
    }

    /// <summary>
    /// Verifies that unmatched table entries are captured into a settable
    /// <c>Dictionary&lt;string, TomlNode?&gt;</c> extension-data member on read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDictionaryExtensionData_ShouldCaptureOverflow()
    {
        DictionaryExtensionDataModel model = TomlSerializer.Deserialize<DictionaryExtensionDataModel>("Name = \"n\"\nextra = 7\n");

        Assert.AreEqual("n", model.Name);
        Assert.IsNotNull(model.Extra);
        Assert.HasCount(1, model.Extra);
        Assert.IsTrue(model.Extra.ContainsKey("extra"));
    }

    /// <summary>
    /// Verifies that a get-only <c>IDictionary&lt;string, TomlNode?&gt;</c> extension-data member, initialized by the
    /// type, is populated in place with the captured entries rather than being replaced.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenGetOnlyDictionaryExtensionData_ShouldPopulateExistingInstance()
    {
        GetOnlyDictionaryExtensionDataModel model = TomlSerializer.Deserialize<GetOnlyDictionaryExtensionDataModel>("Name = \"n\"\nextra = 7\n");

        Assert.AreEqual("n", model.Name);
        Assert.HasCount(1, model.Extra);
        Assert.IsTrue(model.Extra.ContainsKey("extra"));
    }

    /// <summary>
    /// Verifies that a key matching a declared member is bound to that member and not captured by the extension-data
    /// member, so only genuinely unmatched keys overflow.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyMatchesDeclaredMember_ShouldNotCaptureIntoExtensionData()
    {
        ObjectExtensionDataModel model = TomlSerializer.Deserialize<ObjectExtensionDataModel>("Name = \"n\"\nextra = 7\n");

        Assert.AreEqual("n", model.Name);
        Assert.IsNotNull(model.Extra);
        Assert.IsFalse(model.Extra.ContainsKey("Name"));
        Assert.AreEqual(1, model.Extra.Count);
    }

    /// <summary>
    /// Verifies that a type with an extension-data member but no overflow entries leaves the member unset, so a
    /// document with only matched keys does not allocate extension data.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNoUnmatchedKeys_ShouldLeaveExtensionDataUnset()
    {
        ObjectExtensionDataModel model = TomlSerializer.Deserialize<ObjectExtensionDataModel>("Name = \"n\"\n");

        Assert.AreEqual("n", model.Name);
        Assert.IsNull(model.Extra);
    }

    /// <summary>
    /// Verifies that an unmatched key is captured into extension data even when the serializer-wide unmapped-member
    /// handling is <see cref="UnmappedMemberHandling.Disallow" />, because extension data takes precedence.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDisallowAndExtensionDataPresent_ShouldCaptureAndNotThrow()
    {
        var options = new TomlSerializerOptions { UnmappedMemberHandling = UnmappedMemberHandling.Disallow };

        ObjectExtensionDataModel model = TomlSerializer.Deserialize<ObjectExtensionDataModel>("Name = \"n\"\nunknown = 1\n", options);

        Assert.AreEqual("n", model.Name);
        Assert.IsNotNull(model.Extra);
        Assert.IsTrue(model.Extra.ContainsKey("unknown"));
    }

    /// <summary>
    /// Verifies that serializing a model whose extension-data member holds entries emits those entries after the
    /// declared members in the order they were added, exercising the write path directly from a constructed instance.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenExtensionDataPopulated_ShouldEmitEntriesInInsertionOrder()
    {
        var extra = new TomlObject { ["zeta"] = TomlValue.Create(1L), ["alpha"] = TomlValue.Create("a") };
        var model = new ObjectExtensionDataModel { Name = "n", Extra = extra };

        string text = TomlSerializer.Serialize(model);

        // Unlike Bencode's canonical key sort, the entries keep their insertion order: zeta before alpha.
        Assert.AreEqual("Name = \"n\"\nzeta = 1\nalpha = \"a\"\n", text);
    }

    /// <summary>
    /// Verifies that resolving a type that declares more than one extension-data member throws
    /// <see cref="InvalidOperationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenMultipleExtensionDataMembers_ShouldThrowInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = TomlSerializer.Deserialize<MultipleExtensionDataModel>(string.Empty);
        });
    }

    /// <summary>
    /// Verifies that resolving a type whose extension-data member is of an unsupported type throws
    /// <see cref="InvalidOperationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenExtensionDataMemberTypeUnsupported_ShouldThrowInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = TomlSerializer.Deserialize<UnsupportedExtensionDataModel>(string.Empty);
        });
    }

    /// <summary>
    /// A model whose overflow keys are captured into a settable <see cref="TomlObject" />.
    /// </summary>
    private sealed class ObjectExtensionDataModel
    {
        /// <summary>
        /// Gets or sets the declared name member.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the extension-data member that captures unmatched keys.
        /// </summary>
        /// <value>The captured entries, or <see langword="null" /> when none were read.</value>
        [ExtensionData]
        public TomlObject? Extra { get; set; }
    }

    /// <summary>
    /// A model whose overflow keys are captured into a settable dictionary.
    /// </summary>
    private sealed class DictionaryExtensionDataModel
    {
        /// <summary>
        /// Gets or sets the declared name member.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the extension-data member that captures unmatched keys.
        /// </summary>
        /// <value>The captured entries, or <see langword="null" /> when none were read.</value>
        [ExtensionData]
        public Dictionary<string, TomlNode?>? Extra { get; set; }
    }

    /// <summary>
    /// A model whose extension-data member is get-only and pre-initialized, populated in place on read.
    /// </summary>
    private sealed class GetOnlyDictionaryExtensionDataModel
    {
        /// <summary>
        /// Gets or sets the declared name member.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets the get-only extension-data member, populated in place with unmatched keys.
        /// </summary>
        /// <value>The captured entries.</value>
        [ExtensionData]
        public IDictionary<string, TomlNode?> Extra { get; } = new Dictionary<string, TomlNode?>(StringComparer.Ordinal);
    }

    /// <summary>
    /// A model that declares two extension-data members, which is invalid.
    /// </summary>
    private sealed class MultipleExtensionDataModel
    {
        /// <summary>
        /// Gets or sets the first extension-data member.
        /// </summary>
        /// <value>The first captured entries.</value>
        [ExtensionData]
        public TomlObject? First { get; set; }

        /// <summary>
        /// Gets or sets the second extension-data member, which makes the type invalid.
        /// </summary>
        /// <value>The second captured entries.</value>
        [ExtensionData]
        public TomlObject? Second { get; set; }
    }

    /// <summary>
    /// A model whose extension-data member is of an unsupported type.
    /// </summary>
    private sealed class UnsupportedExtensionDataModel
    {
        /// <summary>
        /// Gets or sets the extension-data member declared with an unsupported value type.
        /// </summary>
        /// <value>The captured entries.</value>
        [ExtensionData]
        public Dictionary<string, int>? Extra { get; set; }
    }

    /// <summary>
    /// Verifies that a public field opted in with <see cref="IncludeAttribute" /> and marked
    /// <see cref="ExtensionDataAttribute" /> captures the unmatched table entries on read and writes them back after
    /// the declared members.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenExtensionDataIsAField_ShouldCaptureOverflowAndWriteBack()
    {
        FieldExtensionDataModel model = TomlSerializer.Deserialize<FieldExtensionDataModel>("Name = \"n\"\nalpha = 1\n");

        Assert.AreEqual("n", model.Name);
        Assert.IsNotNull(model.Extra);
        Assert.AreEqual(1, model.Extra.Count);
        Assert.IsTrue(model.Extra.ContainsKey("alpha"));

        Assert.AreEqual("Name = \"n\"\nalpha = 1\n", TomlSerializer.Serialize(model));
    }

    /// <summary>
    /// Verifies that resolving a type whose extension-data field duplicates an extension-data property throws
    /// <see cref="InvalidOperationException" />, as a second extension-data property does.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenExtensionDataFieldDuplicatesProperty_ShouldThrowInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = TomlSerializer.Deserialize<DuplicateFieldExtensionDataModel>(string.Empty);
        });
    }

    /// <summary>
    /// Verifies that resolving a type whose extension-data field is of an unsupported type throws
    /// <see cref="InvalidOperationException" />, as an unsupported extension-data property does.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenExtensionDataFieldTypeUnsupported_ShouldThrowInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = TomlSerializer.Deserialize<UnsupportedFieldExtensionDataModel>(string.Empty);
        });
    }

    /// <summary>
    /// A model whose overflow keys are captured into an included <see cref="TomlObject" /> field.
    /// </summary>
    private sealed class FieldExtensionDataModel
    {
        /// <summary>The captured entries, an empty table until the read fills it.</summary>
        [Include]
        [ExtensionData]
        public TomlObject? Extra = [];

        /// <summary>
        /// Gets or sets the declared member.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }
    }

    /// <summary>
    /// A model that declares an extension-data property and an extension-data field, which is invalid.
    /// </summary>
    private sealed class DuplicateFieldExtensionDataModel
    {
        /// <summary>The second extension-data member, which makes the type invalid.</summary>
        [Include]
        [ExtensionData]
        public TomlObject? Second = [];

        /// <summary>
        /// Gets or sets the first extension-data member.
        /// </summary>
        /// <value>The first captured entries.</value>
        [ExtensionData]
        public TomlObject? First { get; set; }
    }

    /// <summary>
    /// A model whose extension-data field is of an unsupported type.
    /// </summary>
    private sealed class UnsupportedFieldExtensionDataModel
    {
        /// <summary>The extension-data field declared with an unsupported value type.</summary>
        [Include]
        [ExtensionData]
        public Dictionary<string, int>? Extra = [];
    }

    /// <summary>
    /// Verifies that unmatched arrays of tables whose headers are apart are captured whole, each table with its
    /// sub-tables, into both supported shapes and on a type with a constructor.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenExtensionDataTableIsReopened_ShouldMergeIt()
    {
        const string Toml = "Known = 1\n[[file]]\nn = 1\n[[dir]]\nn = 2\n[[file]]\nn = 3\n[file.meta]\nm = 7\n";
        TomlNode expected = TomlNode.Parse("file = [{ n = 1 }, { n = 3, meta = { m = 7 } }]\ndir = [{ n = 2 }]\n"u8)!;

        ReopenedDictionaryExtensionDataModel dictionary = TomlSerializer.Deserialize<ReopenedDictionaryExtensionDataModel>(Toml)!;
        ConstructorExtensionDataModel constructed = TomlSerializer.Deserialize<ConstructorExtensionDataModel>(Toml)!;

        Assert.AreEqual(1, dictionary.Known);
        CollectionAssert.AreEqual(new[] { "file", "dir" }, dictionary.Extra!.Keys.ToArray());
        Assert.IsTrue(TomlNode.DeepEquals(expected["file"], dictionary.Extra["file"]));
        Assert.IsTrue(TomlNode.DeepEquals(expected["dir"], dictionary.Extra["dir"]));
        Assert.AreEqual(1, constructed.Known);
        Assert.IsTrue(TomlNode.DeepEquals(expected, constructed.Extra), $"{constructed.Extra}");
    }

    /// <summary>
    /// Verifies that a type built through a constructor still captures the keys that match neither a parameter nor a
    /// member.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTypeHasConstructorAndExtensionData_ShouldCaptureOverflow()
    {
        ConstructorExtensionDataModel model = TomlSerializer.Deserialize<ConstructorExtensionDataModel>("Known = 1\nextra = 2\n")!;

        Assert.AreEqual(1, model.Known);
        Assert.AreEqual("extra = 2\n", model.Extra!.ToString());
    }

    /// <summary>
    /// A model whose overflow keys are captured into a dictionary beside a number.
    /// </summary>
    private sealed class ReopenedDictionaryExtensionDataModel
    {
        /// <summary>Gets or sets the declared member.</summary>
        /// <value>The number.</value>
        public int Known { get; set; }

        /// <summary>Gets or sets the captured entries.</summary>
        /// <value>The entries; <see langword="null" /> until a read captures one.</value>
        [ExtensionData]
        public Dictionary<string, TomlNode?>? Extra { get; set; }
    }

    /// <summary>
    /// A model built through a constructor, whose overflow keys are captured into a table.
    /// </summary>
    private sealed class ConstructorExtensionDataModel
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ConstructorExtensionDataModel" /> class.
        /// </summary>
        /// <param name="known">The declared number.</param>
        public ConstructorExtensionDataModel(int known) =>
            Known = known;

        /// <summary>Gets the declared member.</summary>
        /// <value>The number the constructor was given.</value>
        public int Known { get; }

        /// <summary>Gets or sets the captured entries.</summary>
        /// <value>The entries; <see langword="null" /> until a read captures one.</value>
        [ExtensionData]
        public TomlObject? Extra { get; set; }
    }
}
