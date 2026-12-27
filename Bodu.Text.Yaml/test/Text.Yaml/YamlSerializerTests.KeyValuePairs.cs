// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.KeyValuePairs.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Test.Serialization;
using Bodu.Text.Serialization;

namespace Bodu.Text.Yaml;

// Pairs of a key and a value, which have no member that can be set, and so are created from the two.
public partial class YamlSerializerTests
{
    /// <summary>
    /// Verifies that a pair is written as its key and its value, and read back as the pair written.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenMemberIsKeyValuePair_ShouldRoundTrip()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<KeyValuePair<string, int>> { Value = new("a", 1) });

        Assert.AreEqual("Value:\n  Key: a\n  Value: 1\n", Encoding.UTF8.GetString(data));
        Assert.AreEqual(new("a", 1), Subject.Instance.Deserialize<MemberOf<KeyValuePair<string, int>>>(data).Value);
    }

    /// <summary>
    /// Verifies that a pair is read whichever of its key and its value comes first.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyValuePairHasItsValueFirst_ShouldReadBoth()
    {
        byte[] data = Encoding.UTF8.GetBytes("Value:\n  Value: 1\n  Key: a\n");

        Assert.AreEqual(new("a", 1), Subject.Instance.Deserialize<MemberOf<KeyValuePair<string, int>>>(data).Value);
    }

    /// <summary>
    /// Verifies that a naming policy names the key and the value of a pair, when it is written and when it is read.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenNamingPolicyIsSet_ForKeyValuePair_ShouldRoundTrip()
    {
        var options = new YamlSerializerOptions { PropertyNamingPolicy = NamingPolicy.CamelCase };

        string written = YamlSerializer.Serialize(new MemberOf<KeyValuePair<string, int>> { Value = new("a", 1) }, options);

        Assert.AreEqual("value:\n  key: a\n  value: 1\n", written);
        Assert.AreEqual(new("a", 1), YamlSerializer.Deserialize<MemberOf<KeyValuePair<string, int>>>(written, options)!.Value);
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
        byte[] data = Encoding.UTF8.GetBytes("Value:\n  Key: a\n");

        Assert.AreEqual(new("a", 0), Subject.Instance.Deserialize<MemberOf<KeyValuePair<string, int>>>(data).Value);
    }

    /// <summary>
    /// Verifies that a dictionary whose keys can be written as text but not read from it is reported, when it is read,
    /// as the package's exception, which names the dictionary.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeyOfDictionaryIsUnsupportedType_ShouldThrowYamlSerializationException()
    {
        byte[] data = Subject.Instance.Serialize(new MemberOf<Dictionary<double, string>> { Value = new() { [1.5] = "a" } });

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = Subject.Instance.Deserialize<MemberOf<Dictionary<double, string>>>(data);
        });

        Assert.AreEqual("Value:\n  \"1.5\": a\n", Encoding.UTF8.GetString(data));
        Assert.IsTrue(ex.Message.Contains(typeof(Dictionary<double, string>).ToString(), StringComparison.Ordinal), ex.Message);
        Assert.IsInstanceOfType<ArgumentException>(ex.InnerException);
    }
}
