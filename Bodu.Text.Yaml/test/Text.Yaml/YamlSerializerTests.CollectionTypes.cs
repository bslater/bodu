// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.CollectionTypes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Test.Serialization;
using Bodu.Text.Serialization;

namespace Bodu.Text.Yaml;

// The collections the serializer can neither create and fill nor map by members that can be set: sets by interface, and
// the framework's immutable, frozen and read-only collections.
public partial class YamlSerializerTests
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
    public void Deserialize_WhenMemberTypeCannotBeCreated_ShouldThrowYamlSerializationException(CollectionTypeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        byte[] data = kat.WriteReference(Subject.Instance);

        var ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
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

        Assert.AreEqual("Value:\n  - 1\n  - 2\n", Encoding.UTF8.GetString(array));
        Assert.AreEqual("Value:\n  a: 1\n", Encoding.UTF8.GetString(dictionary));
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

        Assert.AreEqual("Value:\n  Name: a\n  People:\n    - b\n    - c\n", Encoding.UTF8.GetString(data));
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

        Assert.AreEqual("Value:\n  Name: a\n  People:\n    - b\n    - c\n", Encoding.UTF8.GetString(data));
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
        var options = new YamlSerializerOptions { PreferredObjectCreationHandling = ObjectCreationHandling.Populate };
        var basket = new MemberOf<EnumerableBasket>();
        basket.Value = new EnumerableBasket();
        basket.Value.Items.Add("b");

        string data = YamlSerializer.Serialize(basket, options);
        EnumerableBasket read = YamlSerializer.Deserialize<MemberOf<EnumerableBasket>>(data, options)!.Value;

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
        var options = new YamlSerializerOptions { IncludeFields = true };
        var model = new MemberOf<(int Number, string Text)> { Value = (1, "a") };

        string data = YamlSerializer.Serialize(model, options);
        (int Number, string Text) read = YamlSerializer.Deserialize<MemberOf<(int Number, string Text)>>(data, options)!.Value;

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
            Encoding.UTF8.GetBytes(YamlSerializer.Serialize(value));

        /// <inheritdoc />
        public T Deserialize<T>(byte[] data) =>
            YamlSerializer.Deserialize<T>(data)!;
    }
}
