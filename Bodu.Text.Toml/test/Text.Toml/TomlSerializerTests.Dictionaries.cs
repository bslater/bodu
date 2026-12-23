// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.Dictionaries.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the dictionary value model of <see cref="TomlSerializer" />: a dictionary maps to a TOML table preserving
/// insertion order and quoting non-bare keys, the dictionary interfaces materialize a concrete dictionary on read
/// while concrete types are preserved, dictionaries nest and may be empty, the supported non-string key types (the
/// integer family, enumerations, <see cref="Guid" />, <see cref="bool" />, and <see cref="char" />) stringify to table
/// keys, and a dictionary keyed by an unsupported type is treated as a sequence of key/value pairs rather than a
/// table.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that a string-keyed dictionary member serializes to a TOML <c>[header]</c> table preserving insertion
    /// order and round-trips.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenStringKeyedDictionaryMember_ShouldEmitTableAndRoundTrip()
    {
        var model = new DictionaryModel { Counts = new() { ["z"] = 1, ["a"] = 2, ["m"] = 3 } };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Counts]\nz = 1\na = 2\nm = 3\n", text);

        DictionaryModel roundTripped = TomlSerializer.Deserialize<DictionaryModel>(text);
        Assert.HasCount(3, roundTripped.Counts);
        Assert.AreEqual(1, roundTripped.Counts["z"]);
        Assert.AreEqual(2, roundTripped.Counts["a"]);
        Assert.AreEqual(3, roundTripped.Counts["m"]);
    }

    /// <summary>
    /// Verifies that a dictionary key that is not a bare key is written as a basic-quoted key.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryKeyNotBare_ShouldQuoteKey()
    {
        var model = new DictionaryModel { Counts = new() { ["a key"] = 1 } };

        string text = TomlSerializer.Serialize(model);

        Assert.AreEqual("[Counts]\n\"a key\" = 1\n", text);
    }

    /// <summary>
    /// Verifies that a string-keyed dictionary maps to a table at the document root and round-trips.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenStringKeyedDictionaryAtRoot_ShouldRoundTrip()
    {
        var model = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("a = 1\nb = 2\n", text);

        Dictionary<string, int> roundTripped = TomlSerializer.Deserialize<Dictionary<string, int>>(text);
        CollectionAssert.AreEquivalent(model, roundTripped);
    }

    /// <summary>
    /// Verifies that an <see cref="System.Collections.Generic.IDictionary{TKey, TValue}" />-typed member materializes a
    /// concrete <see cref="System.Collections.Generic.Dictionary{TKey, TValue}" /> on read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIDictionaryMember_ShouldMaterializeDictionary()
    {
        IDictionaryModel model = TomlSerializer.Deserialize<IDictionaryModel>("[Counts]\na = 1\n");

        Assert.IsInstanceOfType<Dictionary<string, int>>(model.Counts);
        Assert.AreEqual(1, model.Counts["a"]);
    }

    /// <summary>
    /// Verifies that a <see cref="System.Collections.Generic.SortedDictionary{TKey, TValue}" /> member is preserved as
    /// its concrete type on read and that its entries serialize in sorted key order.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenSortedDictionaryMember_ShouldPreserveTypeAndSortKeys()
    {
        var model = new SortedDictionaryModel { Counts = new() { ["b"] = 2, ["a"] = 1 } };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Counts]\na = 1\nb = 2\n", text);

        SortedDictionaryModel roundTripped = TomlSerializer.Deserialize<SortedDictionaryModel>(text);
        Assert.IsInstanceOfType<SortedDictionary<string, int>>(roundTripped.Counts);
        Assert.AreEqual(1, roundTripped.Counts["a"]);
        Assert.AreEqual(2, roundTripped.Counts["b"]);
    }

    /// <summary>
    /// Verifies that an empty dictionary member serializes to an empty <c>[header]</c> table and round-trips to a
    /// non-null empty dictionary.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenEmptyDictionaryMember_ShouldEmitEmptyTableAndRoundTrip()
    {
        var model = new DictionaryModel { Counts = new() };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Counts]\n", text);

        DictionaryModel roundTripped = TomlSerializer.Deserialize<DictionaryModel>(text);
        Assert.IsNotNull(roundTripped.Counts);
        Assert.IsEmpty(roundTripped.Counts);
    }

    /// <summary>
    /// Verifies that a nested string-keyed dictionary member serializes to nested <c>[header]</c> tables and round-trips
    /// preserving the inner entries.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenNestedDictionaryMember_ShouldEmitNestedTablesAndRoundTrip()
    {
        var model = new NestedDictionaryModel { Groups = new() { ["x"] = new() { ["a"] = 1 } } };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Groups]\n\n[Groups.x]\na = 1\n", text);

        NestedDictionaryModel roundTripped = TomlSerializer.Deserialize<NestedDictionaryModel>(text);
        Assert.AreEqual(1, roundTripped.Groups["x"]["a"]);
    }

    /// <summary>
    /// Verifies that a dictionary whose value type is a collection serializes the value as a TOML array on a key/value
    /// line and round-trips.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenDictionaryValueIsCollection_ShouldEmitArrayValueAndRoundTrip()
    {
        var model = new DictionaryOfListModel { Groups = new() { ["a"] = [1, 2] } };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Groups]\na = [1, 2]\n", text);

        DictionaryOfListModel roundTripped = TomlSerializer.Deserialize<DictionaryOfListModel>(text);
        CollectionAssert.AreEqual(new[] { 1, 2 }, roundTripped.Groups["a"]);
    }

    /// <summary>
    /// Verifies that a dictionary whose value is <see langword="null" /> omits that entry from the output, because TOML
    /// has no null token.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryValueIsNull_ShouldOmitEntry()
    {
        var model = new NullableValueDictionaryModel { Names = new() { ["a"] = "x", ["b"] = null } };

        string text = TomlSerializer.Serialize(model);

        Assert.AreEqual("[Names]\na = \"x\"\n", text);
    }

    /// <summary>
    /// Verifies that an <see cref="int" />-keyed dictionary member serializes to a TOML table whose keys are the
    /// invariant decimal text of the integers, written bare, and round-trips to an equivalent dictionary.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenInt32KeyedDictionaryMember_ShouldEmitTableAndRoundTrip()
    {
        var model = new IntKeyedDictionaryModel { Lookup = new() { [1] = "a" } };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Lookup]\n1 = \"a\"\n", text);

        IntKeyedDictionaryModel roundTripped = TomlSerializer.Deserialize<IntKeyedDictionaryModel>(text);
        Assert.AreEqual("a", roundTripped.Lookup[1]);
    }

    /// <summary>
    /// Verifies that stringified integer keys are written in the dictionary's insertion order rather than sorted, so
    /// the key <c>2</c> precedes the key <c>10</c> when inserted first - TOML output preserves document order, in
    /// contrast to the canonical bytewise key sorting of the Bencode serializer.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenInt32KeysStringify_ShouldPreserveInsertionOrder()
    {
        var model = new CountByIdModel { Counts = new() { [2] = 20, [10] = 100 } };

        string text = TomlSerializer.Serialize(model);

        Assert.AreEqual("[Counts]\n2 = 20\n10 = 100\n", text);
    }

    /// <summary>
    /// Verifies that an <see cref="int" />-keyed dictionary maps to a table at the document root and round-trips,
    /// because a dictionary with a supported key type satisfies the root-must-be-a-table rule.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenInt32KeyedDictionaryAtRoot_ShouldRoundTrip()
    {
        var model = new Dictionary<int, string> { [1] = "a" };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("1 = \"a\"\n", text);

        Dictionary<int, string> roundTripped = TomlSerializer.Deserialize<Dictionary<int, string>>(text);
        Assert.AreEqual("a", roundTripped[1]);
    }

    /// <summary>
    /// Verifies that a negative integer key is written as a bare key, because the bare-key grammar permits the
    /// <c>-</c> character, and round-trips.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenNegativeIntegerKey_ShouldEmitBareKey()
    {
        var model = new Dictionary<int, int> { [-5] = 1 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("-5 = 1\n", text);

        Dictionary<int, int> roundTripped = TomlSerializer.Deserialize<Dictionary<int, int>>(text);
        Assert.AreEqual(1, roundTripped[-5]);
    }

    /// <summary>
    /// Verifies that a <see cref="ulong" />-keyed dictionary round-trips <see cref="ulong.MaxValue" /> as a key,
    /// confirming key stringification spans the full unsigned 64-bit range even though TOML integer values are
    /// signed 64-bit.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenUInt64KeyedDictionary_ShouldRoundTripMaxValue()
    {
        var model = new Dictionary<ulong, int> { [ulong.MaxValue] = 1 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("18446744073709551615 = 1\n", text);

        Dictionary<ulong, int> roundTripped = TomlSerializer.Deserialize<Dictionary<ulong, int>>(text);
        Assert.AreEqual(1, roundTripped[ulong.MaxValue]);
    }

    /// <summary>
    /// Verifies that an enumeration-keyed dictionary uses the member names as bare table keys, written in insertion
    /// order, and round-trips by case-insensitive name matching.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenEnumKeyedDictionary_ShouldUseMemberNames()
    {
        var model = new Dictionary<Status, int> { [Status.Archived] = 1, [Status.Active] = 2 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("Archived = 1\nActive = 2\n", text);

        Dictionary<Status, int> roundTripped = TomlSerializer.Deserialize<Dictionary<Status, int>>(text);
        Assert.AreEqual(1, roundTripped[Status.Archived]);
        Assert.AreEqual(2, roundTripped[Status.Active]);
    }

    /// <summary>
    /// Verifies that a combined-flags enumeration key uses the comma-separated member-name form produced by
    /// <see cref="Enum.ToString()" />, which the writer basic-quotes because it is not a bare key, and round-trips
    /// back to the combined value.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenFlagsEnumKeyCombined_ShouldQuoteCommaSeparatedNames()
    {
        var model = new Dictionary<PermissionFlags, int> { [PermissionFlags.Read | PermissionFlags.Write] = 1 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("\"Read, Write\" = 1\n", text);

        Dictionary<PermissionFlags, int> roundTripped = TomlSerializer.Deserialize<Dictionary<PermissionFlags, int>>(text);
        Assert.AreEqual(1, roundTripped[PermissionFlags.Read | PermissionFlags.Write]);
    }

    /// <summary>
    /// Verifies that a <see cref="Guid" />-keyed dictionary uses the 32-digit hyphenated ("D") format as a bare table
    /// key - hexadecimal digits and hyphens all fall within the bare-key grammar - and round-trips exactly.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenGuidKeyedDictionary_ShouldUseBareHyphenatedKey()
    {
        var key = new Guid("08314FA2-B1FE-4792-BCD1-6E62338AC7F3");
        var model = new Dictionary<Guid, int> { [key] = 1 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("08314fa2-b1fe-4792-bcd1-6e62338ac7f3 = 1\n", text);

        Dictionary<Guid, int> roundTripped = TomlSerializer.Deserialize<Dictionary<Guid, int>>(text);
        Assert.AreEqual(1, roundTripped[key]);
    }

    /// <summary>
    /// Verifies that a <see cref="bool" />-keyed dictionary uses <c>True</c> and <c>False</c> as bare table keys and
    /// round-trips case-insensitively.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenBoolKeyedDictionary_ShouldUseTrueFalseText()
    {
        var model = new Dictionary<bool, int> { [true] = 1, [false] = 2 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("True = 1\nFalse = 2\n", text);

        Dictionary<bool, int> roundTripped = TomlSerializer.Deserialize<Dictionary<bool, int>>(text);
        Assert.AreEqual(1, roundTripped[true]);
        Assert.AreEqual(2, roundTripped[false]);
    }

    /// <summary>
    /// Verifies that a <see cref="char" />-keyed dictionary uses single-character keys - bare when the character falls
    /// within the bare-key grammar and basic-quoted otherwise - and round-trips.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenCharKeyedDictionary_ShouldQuoteNonBareKeys()
    {
        var model = new Dictionary<char, int> { ['a'] = 1, ['#'] = 2 };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("a = 1\n\"#\" = 2\n", text);

        Dictionary<char, int> roundTripped = TomlSerializer.Deserialize<Dictionary<char, int>>(text);
        Assert.AreEqual(1, roundTripped['a']);
        Assert.AreEqual(2, roundTripped['#']);
    }

    /// <summary>
    /// Verifies that a nested dictionary keyed by integers serializes its stringified keys as nested table headers and
    /// round-trips.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenNestedInt32KeyedDictionary_ShouldEmitNestedTablesAndRoundTrip()
    {
        var model = new NestedIntKeyedDictionaryModel { Groups = new() { [1] = new() { [2] = 3 } } };

        string text = TomlSerializer.Serialize(model);
        Assert.AreEqual("[Groups]\n\n[Groups.1]\n2 = 3\n", text);

        NestedIntKeyedDictionaryModel roundTripped = TomlSerializer.Deserialize<NestedIntKeyedDictionaryModel>(text);
        Assert.AreEqual(3, roundTripped.Groups[1][2]);
    }

    /// <summary>
    /// Verifies that a non-string-keyed dictionary declared through <see cref="IDictionary{TKey, TValue}" />
    /// materializes to <see cref="Dictionary{TKey, TValue}" /> on read, matching the string-keyed interface behavior.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenInt32KeyedIDictionary_ShouldMaterializeDictionary()
    {
        IDictionary<int, int> roundTripped = TomlSerializer.Deserialize<IDictionary<int, int>>("1 = 2\n");

        Assert.IsInstanceOfType<Dictionary<int, int>>(roundTripped);
        Assert.AreEqual(2, roundTripped[1]);
    }

    /// <summary>
    /// Verifies that deserializing a table key whose text is not a valid integer into an <see cref="int" />-keyed
    /// dictionary throws <see cref="TomlSerializationException" /> naming the offending key, with the parse failure
    /// preserved as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerKeyTextInvalid_ShouldThrowTomlSerializationException()
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<int, int>>("x = 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("'x'", StringComparison.Ordinal));
        Assert.IsNotNull(ex.InnerException);
    }

    /// <summary>
    /// Verifies that deserializing a table key that names no member of the enumeration into an enum-keyed dictionary
    /// throws <see cref="TomlSerializationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyTextUndefined_ShouldThrowTomlSerializationException()
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<Status, int>>("Purple = 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("'Purple'", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that deserializing a <see cref="Guid" /> key written in a non-hyphenated format throws
    /// <see cref="TomlSerializationException" />, because keys round-trip only through the exact "D" format.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenGuidKeyTextNotHyphenatedFormat_ShouldThrowTomlSerializationException()
    {
        Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<Guid, int>>("00000000000000000000000000000000 = 1\n");
        });
    }

    /// <summary>
    /// Verifies that deserializing a table key whose text overflows the key type into an <see cref="int" />-keyed
    /// dictionary throws <see cref="TomlSerializationException" /> naming the offending key.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerKeyTextOverflows_ShouldThrowTomlSerializationException()
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<int, int>>("99999999999999999999 = 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("'99999999999999999999'", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that deserializing a table key that is not a valid boolean into a <see cref="bool" />-keyed dictionary
    /// throws <see cref="TomlSerializationException" /> naming the offending key.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenBoolKeyTextInvalid_ShouldThrowTomlSerializationException()
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<bool, int>>("maybe = 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("'maybe'", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that deserializing a table key that is not a single character into a <see cref="char" />-keyed
    /// dictionary throws <see cref="TomlSerializationException" /> naming the offending key.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCharKeyTextNotSingleCharacter_ShouldThrowTomlSerializationException()
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<char, int>>("\" abc \" = 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("abc", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that a dictionary member keyed by an unsupported type (here <see cref="double" />) is written as a
    /// TOML array of key/value tables rather than a single table, because such a key has no round-trippable table-key
    /// form and the dictionary is treated as a sequence of pairs.
    /// </summary>
    /// <remarks>
    /// Supported key types are <see cref="string" />, the integer family, enumerations, <see cref="Guid" />,
    /// <see cref="bool" />, and <see cref="char" />. Any other key type binds through
    /// <see cref="IEnumerable{T}" /> over <see cref="KeyValuePair{TKey, TValue}" /> instead.
    /// </remarks>
    [TestMethod]
    public void Serialize_WhenDictionaryKeyIsUnsupportedType_ShouldEmitArrayOfPairTables()
    {
        var model = new DoubleKeyedDictionaryModel { Lookup = new() { [1.5] = "a" } };

        string text = TomlSerializer.Serialize(model);

        Assert.AreEqual("[[Lookup]]\nKey = 1.5\nValue = \"a\"\n", text);
    }

    /// <summary>
    /// Verifies that serializing a top-level dictionary keyed by an unsupported type throws
    /// <see cref="TomlSerializationException" />, because the dictionary maps to an array rather than a table and a
    /// TOML document's root must be a table.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenRootDictionaryKeyIsUnsupportedType_ShouldThrowTomlSerializationException()
    {
        Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(new Dictionary<double, string> { [1.5] = "a" });
        });
    }

    /// <summary>
    /// Verifies that deserializing a TOML table into a dictionary keyed by an unsupported type throws
    /// <see cref="TomlSerializationException" />, because such a type is bound through the collection path and a
    /// table is not an array.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDictionaryKeyIsUnsupportedType_ShouldThrowTomlSerializationException()
    {
        Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<double, string>>("a = \"b\"\n");
        });
    }

    /// <summary>
    /// Verifies that an enumeration-keyed dictionary member is written as a table keyed by the enumeration's member
    /// names and read back to the same entries.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenDictionaryKeyIsEnum_ShouldRoundTrip()
    {
        var original = new EnumKeyedMemberModel { Values = new() { [KeyName.Value1] = "a" } };

        string text = TomlSerializer.Serialize(original);
        EnumKeyedMemberModel roundTripped = TomlSerializer.Deserialize<EnumKeyedMemberModel>(text);

        Assert.AreEqual("[Values]\nValue1 = \"a\"\n", text);
        Assert.HasCount(1, roundTripped.Values);
        Assert.AreEqual("a", roundTripped.Values[KeyName.Value1]);
    }

    /// <summary>
    /// Verifies that serializing a model with a dictionary member a second time, through the converter the first call
    /// cached on the options, writes the same table.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryTypeIsSerializedAgain_ShouldUseCachedConverter()
    {
        var options = new TomlSerializerOptions();
        var model = new MapMemberModel { Map = new() { ["a"] = 1 } };

        string first = TomlSerializer.Serialize(model, options);
        string second = TomlSerializer.Serialize(model, options);

        Assert.AreEqual("[Map]\na = 1\n", first);
        Assert.AreEqual(first, second);
    }

    /// <summary>
    /// Verifies that a date-time of each kind given for a dictionary member throws
    /// <see cref="TomlSerializationException" /> rather than failing in another way.
    /// </summary>
    /// <param name="toml">The document, which gives the member a date-time of one kind.</param>
    [TestMethod]
    [DataRow("items = 2023-01-01T10:20:30Z\n", DisplayName = "offset date-time")]
    [DataRow("items = 2023-01-01T10:20:30\n", DisplayName = "local date-time")]
    [DataRow("items = 2023-01-01\n", DisplayName = "local date")]
    [DataRow("items = 10:20:30\n", DisplayName = "local time")]
    public void Deserialize_WhenDateTimeIsReadIntoDictionaryMember_ShouldThrowTomlSerializationException(string toml)
    {
        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<ItemDictionaryModel>(toml);
        });
    }

    /// <summary>
    /// Verifies that an inline table given for a string value of a dictionary throws
    /// <see cref="TomlSerializationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenInlineTableIsReadIntoStringValue_ShouldThrowTomlSerializationException()
    {
        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<string, string>>("foo = {}\n");
        });
    }

    /// <summary>
    /// Verifies that an array of tables given for a dictionary member throws <see cref="TomlSerializationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenArrayTableIsReadIntoDictionaryOfInt32_ShouldThrowTomlSerializationException()
    {
        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<AnswerDictionaryModel>("[[test]]\nanswer = 42\n");
        });
    }

    /// <summary>
    /// Verifies that a dictionary member, and a dictionary interface member, holding a dictionary derived from
    /// <see cref="System.Collections.Generic.Dictionary{TKey, TValue}" /> that reimplements its enumeration are written
    /// in the order that enumeration yields rather than the dictionary's own order.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryMemberHoldsDerivedDictionaryReimplementingEnumeration_ShouldWriteItsEnumeration()
    {
        var dictionary = new ReversingDictionary { ["z"] = 1, ["a"] = 2, ["m"] = 3 };
        var model = new ReversingDictionaryHostModel { Dictionary = dictionary, Interface = dictionary };

        string text = TomlSerializer.Serialize(model);

        Assert.AreEqual("[Dictionary]\nm = 3\na = 2\nz = 1\n\n[Interface]\nm = 3\na = 2\nz = 1\n", text);
    }

    /// <summary>
    /// A model with a string-keyed dictionary member.
    /// </summary>
    private sealed class DictionaryModel
    {
        /// <summary>Gets or sets the string-keyed integer dictionary.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, int> Counts { get; set; } = [];
    }

    /// <summary>
    /// A model with an <see cref="System.Collections.Generic.IDictionary{TKey, TValue}" />-typed member.
    /// </summary>
    private sealed class IDictionaryModel
    {
        /// <summary>Gets or sets the string-keyed integer dictionary, typed as an interface.</summary>
        /// <value>The dictionary.</value>
        public IDictionary<string, int> Counts { get; set; } = new Dictionary<string, int>();
    }

    /// <summary>
    /// A model with a <see cref="System.Collections.Generic.SortedDictionary{TKey, TValue}" /> member.
    /// </summary>
    private sealed class SortedDictionaryModel
    {
        /// <summary>Gets or sets the sorted string-keyed integer dictionary.</summary>
        /// <value>The dictionary.</value>
        public SortedDictionary<string, int> Counts { get; set; } = [];
    }

    /// <summary>
    /// A model with a nested string-keyed dictionary member.
    /// </summary>
    private sealed class NestedDictionaryModel
    {
        /// <summary>Gets or sets the nested dictionary of dictionaries.</summary>
        /// <value>The nested dictionary.</value>
        public Dictionary<string, Dictionary<string, int>> Groups { get; set; } = [];
    }

    /// <summary>
    /// A model with a dictionary whose value is a collection.
    /// </summary>
    private sealed class DictionaryOfListModel
    {
        /// <summary>Gets or sets the dictionary of integer lists.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, List<int>> Groups { get; set; } = [];
    }

    /// <summary>
    /// A model with a dictionary whose values may be <see langword="null" />.
    /// </summary>
    private sealed class NullableValueDictionaryModel
    {
        /// <summary>Gets or sets the dictionary of nullable names.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, string?> Names { get; set; } = [];
    }

    /// <summary>
    /// A model with an integer-keyed dictionary member, used to confirm the stringified-key table mapping.
    /// </summary>
    private sealed class IntKeyedDictionaryModel
    {
        /// <summary>Gets or sets the integer-keyed dictionary.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<int, string> Lookup { get; set; } = [];
    }

    /// <summary>
    /// A model with an integer-keyed count dictionary, used to confirm insertion-order key emission.
    /// </summary>
    private sealed class CountByIdModel
    {
        /// <summary>Gets or sets the integer-keyed counts.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<int, int> Counts { get; set; } = [];
    }

    /// <summary>
    /// A model with a nested integer-keyed dictionary member.
    /// </summary>
    private sealed class NestedIntKeyedDictionaryModel
    {
        /// <summary>Gets or sets the nested integer-keyed dictionary of dictionaries.</summary>
        /// <value>The nested dictionary.</value>
        public Dictionary<int, Dictionary<int, int>> Groups { get; set; } = [];
    }

    /// <summary>
    /// A model with a <see cref="double" />-keyed dictionary member, used to confirm the unsupported-key mapping to a
    /// sequence of pairs.
    /// </summary>
    private sealed class DoubleKeyedDictionaryModel
    {
        /// <summary>Gets or sets the double-keyed dictionary.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<double, string> Lookup { get; set; } = [];
    }

    /// <summary>
    /// The enumeration whose member names key the dictionary of <see cref="EnumKeyedMemberModel" />.
    /// </summary>
    private enum KeyName
    {
        /// <summary>
        /// The first key.
        /// </summary>
        Value1,

        /// <summary>
        /// The second key.
        /// </summary>
        Value2,
    }

    /// <summary>
    /// A model with a dictionary member keyed by <see cref="KeyName" />.
    /// </summary>
    private sealed class EnumKeyedMemberModel
    {
        /// <summary>
        /// Gets or sets the strings, keyed by enumeration member.
        /// </summary>
        /// <value>The dictionary.</value>
        public Dictionary<KeyName, string> Values { get; set; } = [];
    }

    /// <summary>
    /// A model with a string-keyed integer dictionary member.
    /// </summary>
    private sealed class MapMemberModel
    {
        /// <summary>
        /// Gets or sets the integers, keyed by name.
        /// </summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, int> Map { get; set; } = [];
    }

    /// <summary>
    /// A model with a dictionary of tables written under the key <c>items</c>.
    /// </summary>
    private sealed class ItemDictionaryModel
    {
        /// <summary>
        /// Gets or sets the items, keyed by name.
        /// </summary>
        /// <value>The dictionary.</value>
        [PropertyName("items")]
        public Dictionary<string, DictionaryItemModel> Items { get; set; } = [];
    }

    /// <summary>
    /// A dictionary value with a single string member.
    /// </summary>
    private sealed class DictionaryItemModel
    {
        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>
    /// A model with a string-keyed integer dictionary written under the key <c>test</c>.
    /// </summary>
    private sealed class AnswerDictionaryModel
    {
        /// <summary>
        /// Gets or sets the integers, keyed by name.
        /// </summary>
        /// <value>The dictionary.</value>
        [PropertyName("test")]
        public Dictionary<string, int> Test { get; set; } = [];
    }

    /// <summary>
    /// Verifies that an enumeration key is written by its wire name, as System.Text.Json writes it: a member renamed with
    /// <see cref="StringEnumMemberNameAttribute" /> by its configured name, in insertion order.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenEnumKeyIsRenamed_ShouldWriteConfiguredName()
    {
        var value = new Dictionary<KeyToggle, int> { [KeyToggle.Enabled] = 1, [KeyToggle.Disabled] = 2 };

        string text = TomlSerializer.Serialize(value);

        Assert.AreEqual("on = 1\nDisabled = 2\n", text);
    }

    /// <summary>
    /// Verifies that, under a <see cref="TomlStringEnumConverter" /> with a naming policy, an enumeration key and a
    /// combination of flags used as a key are written with the policy's names, as System.Text.Json writes them.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenStringEnumConverterHasNamingPolicy_ShouldWriteKeysWithPolicyNames()
    {
        var value = new Dictionary<KeyAccess, int> { [KeyAccess.CanRead | KeyAccess.CanExecute] = 1, [KeyAccess.CanWrite] = 2 };

        string text = TomlSerializer.Serialize(value, SnakeCaseKeyOptions(allowIntegerValues: true));

        Assert.AreEqual("\"can_read, can_execute\" = 1\ncan_write = 2\n", text);
    }

    /// <summary>
    /// Verifies that a table key holding a renamed member's configured name binds to that member.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyIsConfiguredName_ShouldBindRenamedMember()
    {
        Dictionary<KeyToggle, int> value = TomlSerializer.Deserialize<Dictionary<KeyToggle, int>>("on = 1\n");

        Assert.AreEqual(1, value[KeyToggle.Enabled]);
    }

    /// <summary>
    /// Verifies that a table key holding the CLR name of a member renamed with
    /// <see cref="StringEnumMemberNameAttribute" /> throws <see cref="TomlSerializationException" />, as
    /// System.Text.Json rejects it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyIsRenamedMembersClrName_ShouldThrowTomlSerializationException()
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<KeyToggle, int>>("Enabled = 1\n");
        });

        Assert.IsTrue(ex.Message.Contains("'Enabled'", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that a table key holding integer text binds to the value it names under the default enumeration
    /// handling, and that an unrenamed member's CLR name binds in any case.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEnumKeyIsIntegerTextOrClrNameInAnotherCase_ShouldBind()
    {
        Dictionary<KeyToggle, int> value = TomlSerializer.Deserialize<Dictionary<KeyToggle, int>>("1 = 1\ndisabled = 2\n");

        Assert.AreEqual(1, value[KeyToggle.Enabled]);
        Assert.AreEqual(2, value[KeyToggle.Disabled]);
    }

    /// <summary>
    /// Verifies that, under a <see cref="TomlStringEnumConverter" /> with a naming policy, a table key holding the
    /// policy's names of a combination of flags binds to that combination.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenStringEnumConverterHasNamingPolicy_ShouldBindKeyPolicyNames()
    {
        Dictionary<KeyAccess, int> value = TomlSerializer.Deserialize<Dictionary<KeyAccess, int>>(
            "\"can_execute, can_read\" = 1\n", SnakeCaseKeyOptions(allowIntegerValues: true));

        Assert.AreEqual(1, value[KeyAccess.CanRead | KeyAccess.CanExecute]);
    }

    /// <summary>
    /// Verifies that, under a <see cref="TomlStringEnumConverter" /> that disallows integer values, a table key holding
    /// integer text throws <see cref="TomlSerializationException" />, as System.Text.Json rejects it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenStringEnumConverterDisallowsIntegersAndKeyIsIntegerText_ShouldThrowTomlSerializationException()
    {
        var options = new TomlSerializerOptions();
        options.Converters.Add(new TomlStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<Dictionary<KeyToggle, int>>("1 = 1\n", options);
        });
    }

    /// <summary>
    /// Creates options that convert enumerations by name with the lower snake-case naming policy.
    /// </summary>
    /// <param name="allowIntegerValues">Whether integer values are allowed.</param>
    /// <returns>The options.</returns>
    private static TomlSerializerOptions SnakeCaseKeyOptions(bool allowIntegerValues)
    {
        var options = new TomlSerializerOptions();
        options.Converters.Add(new TomlStringEnumConverter(NamingPolicy.SnakeCaseLower, allowIntegerValues));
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
        /// The enabled state, written under the name <c>on</c>.
        /// </summary>
        [StringEnumMemberName("on")]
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

    /// <summary>
    /// Verifies that the keys of a dictionary keyed by an enumeration are still written and read by the members' names
    /// when the enumeration's registered converter is <see cref="TomlNumberEnumConverter{TEnum}" />, which reads and
    /// writes integers and so cannot carry a table key, as System.Text.Json keys such a dictionary.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenEnumKeyedDictionaryAndNumberEnumConverterRegistered_ShouldUseMemberNamesForKeys()
    {
        var options = new TomlSerializerOptions();
        options.Converters.Add(new TomlNumberEnumConverter<Status>());
        var model = new Dictionary<Status, int> { [Status.Archived] = 1, [Status.Active] = 2 };

        string text = TomlSerializer.Serialize(model, options);

        Assert.AreEqual("Archived = 1\nActive = 2\n", text);

        Dictionary<Status, int> roundTripped = TomlSerializer.Deserialize<Dictionary<Status, int>>(text, options);
        Assert.AreEqual(1, roundTripped[Status.Archived]);
        Assert.AreEqual(2, roundTripped[Status.Active]);
    }

    /// <summary>
    /// Verifies that a member of an abstract dictionary type, which cannot be materialized on read, is rejected with
    /// <see cref="NotSupportedException" /> naming that type, since neither the dictionary nor the object converters
    /// take an abstract type.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryMemberTypeIsAbstract_ShouldThrowNotSupportedException()
    {
        var model = new AbstractMapHostModel();

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = TomlSerializer.Serialize(model);
        });

        Assert.IsTrue(ex.Message.Contains(nameof(AbstractMap), StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// A model with a member of an abstract dictionary type.
    /// </summary>
    private sealed class AbstractMapHostModel
    {
        /// <summary>
        /// Gets or sets the map.
        /// </summary>
        /// <value>The map; <see langword="null" /> by default.</value>
        public AbstractMap? Map { get; set; }
    }

    /// <summary>
    /// An abstract dictionary, which no converter can materialize.
    /// </summary>
    private abstract class AbstractMap
        : Dictionary<string, int>
    {
    }

    /// <summary>
    /// A model with a dictionary member and a dictionary interface member.
    /// </summary>
    private sealed class ReversingDictionaryHostModel
    {
        /// <summary>Gets or sets the dictionary.</summary>
        /// <value>The dictionary; <see langword="null" /> by default.</value>
        public Dictionary<string, int>? Dictionary { get; set; }

        /// <summary>Gets or sets the dictionary, typed as an interface.</summary>
        /// <value>The dictionary; <see langword="null" /> by default.</value>
        public IDictionary<string, int>? Interface { get; set; }
    }

    /// <summary>
    /// A dictionary derived from <see cref="System.Collections.Generic.Dictionary{TKey, TValue}" /> that reimplements
    /// its enumeration, yielding its entries in reverse, which only the interface reaches.
    /// </summary>
    private sealed class ReversingDictionary
        : Dictionary<string, int>, IEnumerable<KeyValuePair<string, int>>
    {
        /// <inheritdoc />
        IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator() =>
            this.ToList().AsEnumerable().Reverse().GetEnumerator();
    }

    /// <summary>
    /// Verifies that dictionary members typed as an interface, read-only or not, are written as tables and read back.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenDictionaryMemberIsAnInterface_ShouldRoundTripAsATable()
    {
        var model = new InterfaceDictionariesModel
        {
            Dict = new Dictionary<string, string> { ["hello"] = "world" },
            ReadOnlyDict = new Dictionary<string, int> { ["answer"] = 42 },
        };

        string toml = TomlSerializer.Serialize(model);
        InterfaceDictionariesModel read = TomlSerializer.Deserialize<InterfaceDictionariesModel>(toml)!;

        Assert.AreEqual("[Dict]\nhello = \"world\"\n\n[ReadOnlyDict]\nanswer = 42\n", toml);
        CollectionAssert.AreEqual(model.Dict.ToArray(), read.Dict!.ToArray());
        CollectionAssert.AreEqual(model.ReadOnlyDict.ToArray(), read.ReadOnlyDict!.ToArray());
    }

    /// <summary>
    /// Verifies that a type derived from a dictionary is read as that type, as the document's root and as a member, so
    /// that the comparer its constructor sets applies to the keys read.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenDictionaryTypeIsDerived_ShouldKeepTypeAndComparer()
    {
        var map = new IgnoreCaseMap<string> { ["First"] = "one", ["second"] = "two" };

        IgnoreCaseMap<string> root = TomlSerializer.Deserialize<IgnoreCaseMap<string>>(TomlSerializer.Serialize(map))!;
        IgnoreCaseMap<string> member = TomlSerializer.Deserialize<DerivedDictionaryHostModel>(
            TomlSerializer.Serialize(new DerivedDictionaryHostModel { Map = map }))!.Map!;

        CollectionAssert.AreEqual(map.ToArray(), root.ToArray());
        CollectionAssert.AreEqual(map.ToArray(), member.ToArray());
        Assert.AreEqual("one", root["FIRST"]);
        Assert.AreEqual("one", member["FIRST"]);
    }

    /// <summary>
    /// A model with a member of each dictionary interface.
    /// </summary>
    private sealed class InterfaceDictionariesModel
    {
        /// <summary>Gets or sets the dictionary.</summary>
        /// <value>The dictionary; <see langword="null" /> by default.</value>
        public IDictionary<string, string>? Dict { get; set; }

        /// <summary>Gets or sets the read-only dictionary.</summary>
        /// <value>The dictionary; <see langword="null" /> by default.</value>
        public IReadOnlyDictionary<string, int>? ReadOnlyDict { get; set; }
    }

    /// <summary>
    /// A model with a member of a type derived from a dictionary.
    /// </summary>
    private sealed class DerivedDictionaryHostModel
    {
        /// <summary>Gets or sets the dictionary.</summary>
        /// <value>The dictionary; <see langword="null" /> by default.</value>
        public IgnoreCaseMap<string>? Map { get; set; }
    }

    /// <summary>
    /// A dictionary whose constructor chooses a comparer that ignores case.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    private sealed class IgnoreCaseMap<T>
        : Dictionary<string, T>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="IgnoreCaseMap{T}" /> class.
        /// </summary>
        public IgnoreCaseMap()
            : base(StringComparer.OrdinalIgnoreCase)
        {
        }
    }

    /// <summary>
    /// Verifies that a member of a type derived from a dictionary is read from an inline table and written as a table.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenMemberDerivesFromDictionary_ShouldRoundTrip()
    {
        ValueModel<FlagMap> model = TomlSerializer.Deserialize<ValueModel<FlagMap>>("Value = { 'X' = false, 'Y' = true }\n")!;

        Assert.AreEqual(2, model.Value.Count);
        Assert.IsFalse(model.Value["X"]);
        Assert.IsTrue(model.Value["Y"]);
        Assert.AreEqual("[Value]\nX = false\nY = true\n", TomlSerializer.Serialize(model));
    }

    /// <summary>
    /// A dictionary type of its own, with no member but those it inherits.
    /// </summary>
    private sealed class FlagMap
        : Dictionary<string, bool>
    {
    }
}
