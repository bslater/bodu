// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.Dictionary.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;
using System.Collections.ObjectModel;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Serialization;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the dictionary surface of <see cref="YamlSerializer" />: dictionaries whose keys collapse to the same YAML
/// key are rejected, so the serializer never emits a document its own parser would reject as a duplicate key, and a
/// dictionary whose keys are not strings round-trips, its keys parsed back.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>
    /// Verifies that distinct dictionary keys whose string forms collide are rejected with
    /// <see cref="YamlSerializationException" />.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryKeysCollapseToSameYamlKey_ShouldThrowYamlSerializationException()
    {
        var value = new Hashtable
        {
            [1] = "numeric",
            ["1"] = "string",
        };

        Assert.ThrowsExactly<YamlSerializationException>(() => YamlSerializer.Serialize(value));
    }

    /// <summary>
    /// Verifies that a dictionary with distinct, non-colliding keys serializes without error.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryKeysAreDistinct_ShouldSucceed()
    {
        var value = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };

        string yaml = YamlSerializer.Serialize(value);

        Assert.AreEqual("a: 1\nb: 2\n", yaml);
    }

    /// <summary>
    /// Verifies that a dictionary member with <see cref="int" /> keys and struct values round-trips: each key is written
    /// as a mapping key and parsed back to the integer, and each struct value is restored.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenDictionaryHasIntegerKeysAndStructValues_ShouldRoundTrip()
    {
        var original = new NestedDictionaryModel();
        original.Lookups[1] = new NestedDictionaryModel.Payload { I = 1 };

        string yaml = YamlSerializer.Serialize(original);
        NestedDictionaryModel restored = YamlSerializer.Deserialize<NestedDictionaryModel>(yaml)!;

        Assert.AreEqual(1, restored.Lookups[1].I, yaml);
    }

    /// <summary>
    /// Verifies that an enumeration key is written by its wire name, as System.Text.Json writes it: a member renamed with
    /// <see cref="StringEnumMemberNameAttribute" /> by its configured name, in insertion order.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenEnumKeyIsRenamed_ShouldWriteConfiguredName()
    {
        var value = new Dictionary<KeyToggle, int> { [KeyToggle.Enabled] = 1, [KeyToggle.Disabled] = 2 };

        string yaml = YamlSerializer.Serialize(value);

        Assert.AreEqual("active: 1\nDisabled: 2\n", yaml);
    }

    /// <summary>
    /// Verifies that, under a <see cref="YamlStringEnumConverter" /> with a naming policy, an enumeration key and a
    /// combination of flags used as a key are written with the policy's names, as System.Text.Json writes them.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenStringEnumConverterHasNamingPolicy_ShouldWriteKeysWithPolicyNames()
    {
        var value = new Dictionary<KeyAccess, int> { [KeyAccess.CanRead | KeyAccess.CanExecute] = 1, [KeyAccess.CanWrite] = 2 };

        string yaml = YamlSerializer.Serialize(value, SnakeCaseKeyOptions(allowIntegerValues: true));

        CollectionAssert.AreEqual(
            new[] { "can_read, can_execute", "can_write" },
            YamlSerializer.Deserialize<Dictionary<string, int>>(yaml)!.Keys.ToArray(),
            yaml);
    }

    /// <summary>
    /// Verifies that an enumeration key whose value is neither a member nor a combination of defined flags is written
    /// as its decimal text, a string key that reads back to the same value.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenEnumKeyIsUndefinedValue_ShouldWriteDecimalText()
    {
        var value = new Dictionary<KeyToggle, int> { [(KeyToggle)7] = 1 };

        string yaml = YamlSerializer.Serialize(value);

        CollectionAssert.AreEqual(new[] { "7" }, YamlSerializer.Deserialize<Dictionary<string, int>>(yaml)!.Keys.ToArray(), yaml);
        Assert.AreEqual(1, YamlSerializer.Deserialize<Dictionary<KeyToggle, int>>(yaml)![(KeyToggle)7], yaml);
    }

    /// <summary>
    /// Verifies that a mapping key holding a renamed member's configured name binds to that member.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyIsConfiguredName_ShouldBindRenamedMember()
    {
        Dictionary<KeyToggle, int> value = YamlSerializer.Deserialize<Dictionary<KeyToggle, int>>("active: 1\n")!;

        Assert.AreEqual(1, value[KeyToggle.Enabled]);
    }

    /// <summary>
    /// Verifies that a mapping key holding the CLR name of a member renamed with
    /// <see cref="StringEnumMemberNameAttribute" /> throws <see cref="YamlSerializationException" />, as
    /// System.Text.Json rejects it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyIsRenamedMembersClrName_ShouldThrowYamlSerializationException()
    {
        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<Dictionary<KeyToggle, int>>("Enabled: 1\n");
        });
    }

    /// <summary>
    /// Verifies that a mapping key that names no member of the enumeration throws
    /// <see cref="YamlSerializationException" /> naming the key.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyNamesNoMember_ShouldThrowYamlSerializationException()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<Dictionary<KeyToggle, int>>("Purple: 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("'Purple'", StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that a mapping key holding integer text binds to the value it names under the default enumeration
    /// handling, and that an unrenamed member's CLR name binds in any case.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyIsIntegerTextOrClrNameInAnotherCase_ShouldBind()
    {
        Dictionary<KeyToggle, int> value = YamlSerializer.Deserialize<Dictionary<KeyToggle, int>>("1: 1\ndisabled: 2\n")!;

        Assert.AreEqual(1, value[KeyToggle.Enabled]);
        Assert.AreEqual(2, value[KeyToggle.Disabled]);
    }

    /// <summary>
    /// Verifies that, under a <see cref="YamlStringEnumConverter" /> with a naming policy, a mapping key holding the
    /// policy's names of a combination of flags binds to that combination.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenStringEnumConverterHasNamingPolicy_ShouldBindKeyPolicyNames()
    {
        Dictionary<KeyAccess, int> value = YamlSerializer.Deserialize<Dictionary<KeyAccess, int>>(
            "\"can_execute, can_read\": 1\n", SnakeCaseKeyOptions(allowIntegerValues: true))!;

        Assert.AreEqual(1, value[KeyAccess.CanRead | KeyAccess.CanExecute]);
    }

    /// <summary>
    /// Verifies that, under a <see cref="YamlStringEnumConverter" /> that disallows integer values, a mapping key
    /// holding integer text throws <see cref="YamlSerializationException" />, as System.Text.Json rejects it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenStringEnumConverterDisallowsIntegersAndKeyIsIntegerText_ShouldThrowYamlSerializationException()
    {
        var options = new YamlSerializerOptions();
        options.Converters.Add(new YamlStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<Dictionary<KeyToggle, int>>("1: 1\n", options);
        });
    }

    /// <summary>
    /// Verifies that a dictionary whose comparer finds two equal texts different - reference equality over two string
    /// instances of one text - is rejected with <see cref="YamlSerializationException" /> naming the repeated key, as
    /// a dictionary whose keys collapse to one text is.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryComparerSeparatesEqualTexts_ShouldThrowYamlSerializationException()
    {
        string first = new('k', 2);
        string second = new('k', 2);
        var value = new Dictionary<string, int>(ReferenceEqualityComparer.Instance) { [first] = 1, [second] = 2 };
        Assert.HasCount(2, value);

        var ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Serialize(value);
        });

        Assert.Contains("kk", ex.Message);
    }

    /// <summary>
    /// Verifies that a dictionary under each framework comparer, whose distinct keys always have distinct texts and so
    /// skip the repeated-text check, is written as the same entries are written through a dictionary that is checked.
    /// </summary>
    /// <param name="comparerName">The name of the comparer, or an empty string for the default one.</param>
    [TestMethod]
    [DataRow("")]
    [DataRow(nameof(StringComparer.Ordinal))]
    [DataRow(nameof(StringComparer.OrdinalIgnoreCase))]
    [DataRow(nameof(StringComparer.InvariantCulture))]
    [DataRow(nameof(StringComparer.InvariantCultureIgnoreCase))]
    public void Serialize_WhenDictionaryHasFrameworkComparer_ShouldWriteAsCheckedDictionaryDoes(string comparerName)
    {
        IEqualityComparer<string>? comparer = comparerName switch
        {
            nameof(StringComparer.Ordinal) => StringComparer.Ordinal,
            nameof(StringComparer.OrdinalIgnoreCase) => StringComparer.OrdinalIgnoreCase,
            nameof(StringComparer.InvariantCulture) => StringComparer.InvariantCulture,
            nameof(StringComparer.InvariantCultureIgnoreCase) => StringComparer.InvariantCultureIgnoreCase,
            _ => null,
        };
        var value = new Dictionary<string, int>(comparer) { ["b"] = 1, ["A"] = 2, ["yes"] = 3, ["a: b"] = 4, [string.Empty] = 5 };

        string written = YamlSerializer.Serialize(value);

        Assert.AreEqual(YamlSerializer.Serialize<IReadOnlyDictionary<string, int>>(new ReadOnlyDictionary<string, int>(value)), written);
        Assert.AreEqual("b: 1\nA: 2\n\"yes\": 3\n\"a: b\": 4\n\"\": 5\n", written);
    }

    /// <summary>
    /// Verifies that dictionaries keyed by each non-string kind of key - integers, a Boolean, a character and a GUID -
    /// under their default comparers are written as the same entries are written through a dictionary that is
    /// checked for repeated key texts.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryHasNonStringKeys_ShouldWriteAsCheckedDictionaryDoes()
    {
        AssertWritesAsCheckedDictionary(new Dictionary<int, int> { [int.MinValue] = 1, [0] = 2, [int.MaxValue] = 3 });
        AssertWritesAsCheckedDictionary(new Dictionary<ulong, int> { [ulong.MaxValue] = 1, [0] = 2 });
        AssertWritesAsCheckedDictionary(new Dictionary<sbyte, int> { [sbyte.MinValue] = 1, [-1] = 2 });
        AssertWritesAsCheckedDictionary(new Dictionary<bool, int> { [true] = 1, [false] = 2 });
        AssertWritesAsCheckedDictionary(new Dictionary<char, int> { ['a'] = 1, ['A'] = 2, [':'] = 3 });
        AssertWritesAsCheckedDictionary(new Dictionary<Guid, int> { [Guid.Empty] = 1, [new Guid("6f9619ff-8b86-d011-b42d-00cf4fc964ff")] = 2 });
    }

    /// <summary>
    /// Verifies that a dictionary whose type derives from <see cref="Dictionary{TKey, TValue}" /> - which may change
    /// how it is compared - is still checked for repeated key texts.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDerivedDictionaryComparerSeparatesEqualTexts_ShouldThrowYamlSerializationException()
    {
        var value = new ReferenceKeyedDictionary { [new string('k', 2)] = 1, [new string('k', 2)] = 2 };

        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Serialize(value);
        });
    }

    /// <summary>
    /// Asserts that a dictionary is written as the same entries are written through a read-only wrapper, which is
    /// always checked for repeated key texts.
    /// </summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <param name="value">The dictionary.</param>
    private static void AssertWritesAsCheckedDictionary<TKey>(Dictionary<TKey, int> value)
        where TKey : notnull =>
        Assert.AreEqual(
            YamlSerializer.Serialize<IReadOnlyDictionary<TKey, int>>(new ReadOnlyDictionary<TKey, int>(value)),
            YamlSerializer.Serialize(value),
            typeof(TKey).Name);

    /// <summary>
    /// Creates options that convert enumerations by name with the lower snake-case naming policy.
    /// </summary>
    /// <param name="allowIntegerValues">Whether integer values are allowed.</param>
    /// <returns>The options.</returns>
    private static YamlSerializerOptions SnakeCaseKeyOptions(bool allowIntegerValues)
    {
        var options = new YamlSerializerOptions();
        options.Converters.Add(new YamlStringEnumConverter(NamingPolicy.SnakeCaseLower, allowIntegerValues));
        return options;
    }

    /// <summary>
    /// An enumeration used as a dictionary key, one of whose members carries a configured name.
    /// </summary>
    private enum KeyToggle
    {
        /// <summary>
        /// The disabled state.
        /// </summary>
        Disabled = 0,

        /// <summary>
        /// The enabled state, written under the name <c>active</c>.
        /// </summary>
        [StringEnumMemberName("active")]
        Enabled = 1,
    }

    /// <summary>
    /// A flags enumeration used as a dictionary key, whose members' names change under a naming policy.
    /// </summary>
    [Flags]
    private enum KeyAccess
    {
        /// <summary>
        /// No access.
        /// </summary>
        None = 0,

        /// <summary>
        /// Read access.
        /// </summary>
        CanRead = 1,

        /// <summary>
        /// Write access.
        /// </summary>
        CanWrite = 2,

        /// <summary>
        /// Execute access.
        /// </summary>
        CanExecute = 4,
    }

    /// <summary>A dictionary derived from <see cref="Dictionary{TKey, TValue}" /> that compares its keys by reference.</summary>
    private sealed class ReferenceKeyedDictionary
        : Dictionary<string, int>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ReferenceKeyedDictionary" /> class.
        /// </summary>
        public ReferenceKeyedDictionary()
            : base(ReferenceEqualityComparer.Instance)
        {
        }
    }

    /// <summary>A model holding a dictionary with integer keys and struct values.</summary>
    private sealed class NestedDictionaryModel
    {
        /// <summary>Gets or sets the payloads, keyed by an integer.</summary>
        /// <value>The payloads.</value>
        public Dictionary<int, Payload> Lookups { get; set; } = new();

        /// <summary>A struct value the dictionary holds.</summary>
        public struct Payload
        {
            /// <summary>Gets or sets the payload value.</summary>
            /// <value>The payload value.</value>
            public int I { get; set; }
        }
    }
}
