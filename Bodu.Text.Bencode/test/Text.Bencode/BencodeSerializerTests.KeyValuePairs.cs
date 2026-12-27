// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeSerializerTests.KeyValuePairs.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Test.Serialization;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode;

// Pairs of a key and a value, which have no member that can be set, and so are created from the two.
public partial class BencodeSerializerTests
{
    /// <summary>
    /// Verifies that a pair is written as its key and its value, and read back as the pair written.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenMemberIsKeyValuePair_ShouldRoundTrip()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<KeyValuePair<string, int>> { Value = new("a", 1) });

        Assert.AreEqual("d5:Valued3:Key1:a5:Valuei1eee", Encoding.UTF8.GetString(data));
        Assert.AreEqual(new("a", 1), Subject.Instance.Deserialize<MemberOf<KeyValuePair<string, int>>>(data).Value);
    }

    /// <summary>
    /// Verifies that a naming policy names the key and the value of a pair, when it is written and when it is read.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenNamingPolicyIsSet_ForKeyValuePair_ShouldRoundTrip()
    {
        var options = new BencodeSerializerOptions { PropertyNamingPolicy = NamingPolicy.CamelCase };

        byte[] written = BencodeSerializer.Serialize(new MemberOf<KeyValuePair<string, int>> { Value = new("a", 1) }, options);

        Assert.AreEqual("d5:valued3:key1:a5:valuei1eee", Encoding.UTF8.GetString(written));
        Assert.AreEqual(new("a", 1), BencodeSerializer.Deserialize<MemberOf<KeyValuePair<string, int>>>(written, options).Value);
    }

    /// <summary>
    /// Verifies that a pair whose value is <see langword="null" /> is read back as the pair written.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenValueOfKeyValuePairIsNull_ShouldRoundTrip()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<KeyValuePair<string, string?>> { Value = new("a", null) });

        Assert.AreEqual(new("a", null), Subject.Instance.Deserialize<MemberOf<KeyValuePair<string, string?>>>(data).Value);
    }

    /// <summary>
    /// Verifies that a pair written without its value is read with the default one.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyValuePairHasNoValue_ShouldReadTheDefault()
    {
        byte[] data = Encoding.UTF8.GetBytes("d5:Valued3:Key1:aee");

        Assert.AreEqual(new("a", 0), Subject.Instance.Deserialize<MemberOf<KeyValuePair<string, int>>>(data).Value);
    }

    /// <summary>
    /// Verifies that a dictionary whose keys have no text form is written as its pairs, and read back from them.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenKeyOfDictionaryIsUnsupportedType_ShouldReadBackItsPairs()
    {
        Dictionary<KeyValuePair<int, int>, string> dictionary = new() { [new(1, 2)] = "a", [new(2, 1)] = "b" };

        byte[] data = Subject.Instance.Serialize(new MemberOf<Dictionary<KeyValuePair<int, int>, string>> { Value = dictionary });
        Dictionary<KeyValuePair<int, int>, string> read = Subject.Instance.Deserialize<MemberOf<Dictionary<KeyValuePair<int, int>, string>>>(data).Value;

        Assert.HasCount(2, read);
        Assert.AreEqual("a", read[new(1, 2)]);
        Assert.AreEqual("b", read[new(2, 1)]);
    }

    /// <summary>
    /// Verifies that the pairs of a dictionary that repeat a key are reported as the package's exception, which names
    /// the dictionary.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenPairsOfDictionaryRepeatAKey_ShouldThrowBencodeSerializationException()
    {
        KeyValuePair<KeyValuePair<int, int>, int>[] pairs = [new(new(1, 2), 1), new(new(1, 2), 2)];
        byte[] data = Subject.Instance.Serialize(new MemberOf<KeyValuePair<KeyValuePair<int, int>, int>[]> { Value = pairs });

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = Subject.Instance.Deserialize<MemberOf<Dictionary<KeyValuePair<int, int>, int>>>(data);
        });

        Assert.IsTrue(ex.Message.Contains(typeof(Dictionary<KeyValuePair<int, int>, int>).ToString(), StringComparison.Ordinal), ex.Message);
        Assert.IsInstanceOfType<ArgumentException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a pair of a dictionary without a key is reported as the package's exception, which names the
    /// dictionary.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenPairOfDictionaryHasNoKey_ShouldThrowBencodeSerializationException()
    {
        byte[] data = Encoding.UTF8.GetBytes("d5:Valueld5:Valuei1eeee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = Subject.Instance.Deserialize<MemberOf<Dictionary<CollectionElement, int>>>(data);
        });

        Assert.IsTrue(ex.Message.Contains(typeof(Dictionary<CollectionElement, int>).ToString(), StringComparison.Ordinal), ex.Message);
        Assert.IsInstanceOfType<ArgumentNullException>(ex.InnerException);
    }
}
