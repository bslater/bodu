// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.CollectionTypes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Test.Serialization;
using Bodu.Text.Serialization;

namespace Bodu.Text.Toml;

// The collections the serializer can neither create and fill nor map by members that can be set: sets by interface, and
// the framework's immutable, frozen and read-only collections.
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that a collection member is written exactly as an array, or a dictionary, of the same entries is.
    /// </summary>
    /// <param name="kat">The collection.</param>
    [TestMethod]
    [DynamicData(nameof(CollectionTypeCatalog.ReadAndWritten), typeof(CollectionTypeCatalog), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    [DynamicData(nameof(CollectionTypeCatalog.WrittenOnly), typeof(CollectionTypeCatalog), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Serialize_WhenMemberIsCollectionType_ShouldWriteItsEntries(CollectionTypeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        CollectionAssert.AreEqual(kat.WriteReference(Subject.Instance), kat.Write(Subject.Instance));
    }

    /// <summary>
    /// Verifies that a collection member written is read back as its declared type, holding the entries written.
    /// </summary>
    /// <param name="kat">The collection.</param>
    [TestMethod]
    [DynamicData(nameof(CollectionTypeCatalog.ReadAndWritten), typeof(CollectionTypeCatalog), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Deserialize_WhenMemberIsCollectionType_ShouldReadTheEntriesWritten(CollectionTypeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        object? read = kat.Read(Subject.Instance, kat.WriteReference(Subject.Instance));

        Assert.IsNotNull(read);
        Assert.IsInstanceOfType(read, kat.DeclaredType);
        CollectionAssert.AreEqual(kat.EntriesRead, ((System.Collections.IEnumerable)read).Cast<object>().ToArray());
    }

    /// <summary>
    /// Verifies that reading a collection type the serializer can write, but cannot create, fails with an error that
    /// names it.
    /// </summary>
    /// <param name="kat">The collection.</param>
    [TestMethod]
    [DynamicData(nameof(CollectionTypeCatalog.WrittenOnly), typeof(CollectionTypeCatalog), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Deserialize_WhenMemberTypeCannotBeCreated_ShouldThrowTomlSerializationException(CollectionTypeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = kat.WriteReference(Subject.Instance);

        var ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = kat.Read(Subject.Instance, data);
        });
        Assert.Contains(kat.DeclaredType.ToString(), ex.Message);
    }

    /// <summary>
    /// Verifies the text of an immutable array and of an immutable dictionary, which the shared rows compare only with
    /// that of an array and of a dictionary.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberIsImmutable_ShouldWriteCanonicalText()
    {
        byte[] array = Subject.Instance.Serialize(new MemberOf<ImmutableArray<int>> { Value = [1, 2] });
        byte[] dictionary = Subject.Instance.Serialize(new MemberOf<ImmutableDictionary<string, int>> { Value = ImmutableDictionary<string, int>.Empty.Add("a", 1) });

        Assert.AreEqual("Value = [1, 2]\n", Encoding.UTF8.GetString(array));
        Assert.AreEqual("[Value]\na = 1\n", Encoding.UTF8.GetString(dictionary));
    }

    /// <summary>
    /// Verifies that an immutable or read-only dictionary is written as the root table of a document, and read back.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenRootIsUnfillableDictionary_ShouldBeTheRootTable()
    {
        string immutable = TomlSerializer.Serialize(ImmutableSortedDictionary<string, int>.Empty.Add("a", 1).Add("b", 2));
        string readOnly = TomlSerializer.Serialize(new ReadOnlyMap([new("a", 1), new("b", 2)]));

        Assert.AreEqual("a = 1\nb = 2\n", immutable);
        Assert.AreEqual("a = 1\nb = 2\n", readOnly);
        Assert.AreEqual(2, TomlSerializer.Deserialize<ImmutableDictionary<string, int>>(immutable)["b"]);
    }

    /// <summary>
    /// Verifies that a collection that is not a dictionary is refused as the root of a document, as an array is.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenRootIsUnfillableCollection_ShouldThrowTomlSerializationException()
    {
        AssertRefused(new[] { 1 });
        AssertRefused(ImmutableArray.Create(1));
        AssertRefused(new ReadOnlyBag([1]));

        static void AssertRefused<T>(T value) =>
            _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
            {
                _ = TomlSerializer.Serialize(value);
            });
    }

    /// <summary>
    /// Verifies that collections of tables are written as arrays of tables, whichever of the collection and its
    /// elements cannot be created and filled.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenElementsAreTables_ForUnfillableTypes_ShouldWriteArraysOfTables()
    {
        const string Expected = "[[Value]]\na = 1\n\n[[Value]]\nb = 2\n";

        Assert.AreEqual(Expected, TomlSerializer.Serialize(new MemberOf<ImmutableArray<Dictionary<string, int>>> { Value = [new() { ["a"] = 1 }, new() { ["b"] = 2 }] }));
        Assert.AreEqual(Expected, TomlSerializer.Serialize(new MemberOf<List<ImmutableDictionary<string, int>>> { Value = [ImmutableDictionary<string, int>.Empty.Add("a", 1), ImmutableDictionary<string, int>.Empty.Add("b", 2)] }));
        Assert.AreEqual(Expected, TomlSerializer.Serialize(new MemberOf<List<ReadOnlyMap>> { Value = [new ReadOnlyMap([new("a", 1)]), new ReadOnlyMap([new("b", 2)])] }));
        Assert.AreEqual(Expected, TomlSerializer.Serialize(new MemberOf<ArraySegment<ReadOnlyMap>> { Value = new([new ReadOnlyMap([new("a", 1)]), new ReadOnlyMap([new("b", 2)])]) }));
    }

    /// <summary>
    /// Verifies that a type that enumerates values of its own type is written as arrays of arrays, its converter being
    /// no part of what is needed to create it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberEnumeratesItsOwnType_ShouldWriteItsElements()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<ReadOnlyTree> { Value = new ReadOnlyTree(new ReadOnlyTree(), new ReadOnlyTree(new ReadOnlyTree())) });

        Assert.AreEqual("Value = [[], [[]]]\n", Encoding.UTF8.GetString(data));
    }

    /// <summary>
    /// Verifies that a type that enumerates itself without end fails at the depth limit.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberEnumeratesItself_ShouldThrowTomlSerializationException()
    {
        var model = new MemberOf<ReadOnlyTree> { Value = ReadOnlyTree.CreateCycle() };

        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = Subject.Instance.Serialize(model);
        });
    }

    /// <summary>
    /// Verifies that a set held by an interface, and created by the model, is added to when members are populated.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSetIsPopulated_ShouldAddToIt()
    {
        var options = new TomlSerializerOptions { PreferredObjectCreationHandling = ObjectCreationHandling.Populate };

        NumberedSet read = TomlSerializer.Deserialize<NumberedSet>(TomlSerializer.Serialize(new MemberOf<int[]> { Value = [2, 3] }), options);

        CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, read.Value.ToArray());
    }

    /// <summary>
    /// Verifies that a nullable immutable array is read back when it has a value, and left out when it has none.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenImmutableArrayIsNullable_ShouldRoundTrip()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<ImmutableArray<int>?> { Value = [1, 2] });
        byte[] none = Subject.Instance.Serialize(new MemberOf<ImmutableArray<int>?>());

        CollectionAssert.AreEqual(new[] { 1, 2 }, Subject.Instance.Deserialize<MemberOf<ImmutableArray<int>?>>(data).Value!.Value.ToArray());
        Assert.IsNull(Subject.Instance.Deserialize<MemberOf<ImmutableArray<int>?>>(none).Value);
    }

    /// <summary>
    /// Verifies that a model that enumerates, and marks a member of its own for the serializer, is mapped by its
    /// members although none can be set.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenEnumerableModelNamesAMember_ShouldMapItsMembers()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<EnumerableLabel> { Value = new EnumerableLabel() });

        CollectionAssert.AreEqual(Subject.Instance.Serialize(new MemberOf<Dictionary<string, string>> { Value = new() { ["text"] = "a" } }), data);
    }

    /// <summary>
    /// Verifies that a model of the caller's own that enumerates, and has members that can be set, is still mapped by
    /// its members, which its elements alone would lose.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenEnumerableModelHasSettableMembers_ShouldMapItsMembers()
    {
        var team = new MemberOf<EnumerableTeam> { Value = new EnumerableTeam { Name = "a", People = ["b", "c"] } };

        byte[] data = Subject.Instance.Serialize(team);
        EnumerableTeam read = Subject.Instance.Deserialize<MemberOf<EnumerableTeam>>(data).Value;

        Assert.AreEqual("[Value]\nName = \"a\"\nPeople = [\"b\", \"c\"]\n", Encoding.UTF8.GetString(data));
        Assert.AreEqual("a", read.Name);
        CollectionAssert.AreEqual(new[] { "b", "c" }, read.People);
    }

    /// <summary>
    /// Verifies that a model of the caller's own that enumerates, and whose constructor sets its members, is still
    /// mapped by its members.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenEnumerableModelIsSetByItsConstructor_ShouldMapItsMembers()
    {
        var crew = new MemberOf<EnumerableCrew> { Value = new EnumerableCrew("a", ["b", "c"]) };

        byte[] data = Subject.Instance.Serialize(crew);
        EnumerableCrew read = Subject.Instance.Deserialize<MemberOf<EnumerableCrew>>(data).Value;

        Assert.AreEqual("[Value]\nName = \"a\"\nPeople = [\"b\", \"c\"]\n", Encoding.UTF8.GetString(data));
        Assert.AreEqual("a", read.Name);
        CollectionAssert.AreEqual(new[] { "b", "c" }, read.People);
    }

    /// <summary>
    /// Verifies that a model of the caller's own that enumerates, and whose only members are lists the serializer adds
    /// to, is still mapped by its members when its members are populated.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenEnumerableModelIsPopulated_ShouldMapItsMembers()
    {
        var options = new TomlSerializerOptions { PreferredObjectCreationHandling = ObjectCreationHandling.Populate };
        var basket = new MemberOf<EnumerableBasket>();
        basket.Value = new EnumerableBasket();
        basket.Value.Items.Add("b");

        string data = TomlSerializer.Serialize(basket, options);
        EnumerableBasket read = TomlSerializer.Deserialize<MemberOf<EnumerableBasket>>(data, options).Value;

        CollectionAssert.AreEqual(new[] { "b" }, read.Items);
    }

    /// <summary>
    /// Verifies that a member the serializer has no form for is refused by a <see cref="NotSupportedException" /> that
    /// names its type, rather than written with nothing of its value.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberIsTupleOrMemory_ShouldThrowNotSupportedException()
    {
        AssertRefused((1, "a"));
        AssertRefused(new Memory<int>([1]));
        AssertRefused(new ReadOnlyMemory<int>([1]));

        static void AssertRefused<T>(T value)
        {
            var ex = Assert.ThrowsExactly<NotSupportedException>(() =>
            {
                _ = Subject.Instance.Serialize(new MemberOf<T> { Value = value });
            });
            Assert.Contains(typeof(T).ToString(), ex.Message);
        }
    }

    /// <summary>
    /// Verifies that a value tuple is mapped by its fields when fields are included.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenMemberIsTuple_ForIncludedFields_ShouldRoundTrip()
    {
        var options = new TomlSerializerOptions { IncludeFields = true };
        var model = new MemberOf<(int Number, string Text)> { Value = (1, "a") };

        string data = TomlSerializer.Serialize(model, options);
        (int Number, string Text) read = TomlSerializer.Deserialize<MemberOf<(int Number, string Text)>>(data, options).Value;

        Assert.AreEqual(model.Value, read);
    }

    /// <summary>
    /// Verifies that an immutable array never given a value is written as an empty one.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenImmutableArrayIsDefault_ShouldWriteAnEmptyArray()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<ImmutableArray<int>>());

        CollectionAssert.AreEqual(Subject.Instance.Serialize(new MemberOf<int[]> { Value = [] }), data);
    }

    /// <summary>
    /// A model that enumerates its only member, a list it creates itself.
    /// </summary>
    private sealed class EnumerableBasket
        : IEnumerable<string>
    {
        /// <summary>
        /// Gets the items of the basket.
        /// </summary>
        /// <value>The items.</value>
        public List<string> Items { get; } = [];

        /// <inheritdoc />
        public IEnumerator<string> GetEnumerator() =>
            Items.GetEnumerator();

        /// <inheritdoc />
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A model that enumerates and names its only member, which cannot be set.
    /// </summary>
    private sealed class EnumerableLabel
        : IEnumerable<char>
    {
        /// <summary>
        /// Gets the text of the label.
        /// </summary>
        /// <value>The text.</value>
        [PropertyName("text")]
        public string Text => "a";

        /// <inheritdoc />
        public IEnumerator<char> GetEnumerator() =>
            Text.GetEnumerator();

        /// <inheritdoc />
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A model that creates its set, which holds one number.
    /// </summary>
    private sealed class NumberedSet
    {
        /// <summary>
        /// Gets the set.
        /// </summary>
        /// <value>The set.</value>
        public ISet<int> Value { get; } = new HashSet<int> { 1 };
    }

    /// <summary>
    /// The serializer, as the shared rows drive it.
    /// </summary>
    private sealed class Subject
        : ISerializerUnderTest
    {
        /// <summary>
        /// Gets the serializer.
        /// </summary>
        /// <value>The one instance.</value>
        public static Subject Instance { get; } = new();

        /// <inheritdoc />
        public byte[] Serialize<T>(T value) =>
            Encoding.UTF8.GetBytes(TomlSerializer.Serialize(value));

        /// <inheritdoc />
        public T Deserialize<T>(byte[] data) =>
            TomlSerializer.Deserialize<T>(data);
    }
}
