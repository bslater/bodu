// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlObjectTests.ParsedMappings.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Yaml.Nodes;

/// <summary>
/// Verifies that a mapping read from text, whose key lookup is built only when something needs it, behaves as one
/// assembled in code from the same entries, whatever it is asked first.
/// </summary>
public sealed partial class YamlObjectTests
{
    /// <summary>The numbers of entries the parsed mappings hold: none, a few, which are searched in order, and, from nine, enough to be given a lookup as they are parsed.</summary>
    private static readonly int[] s_parsedEntryCounts = [0, 1, 2, 3, 4, 5, 8, 9, 16, 40];

    /// <summary>
    /// Verifies that every member answers a present key, an absent key and a key that differs only in case as it does for
    /// a mapping assembled in code, when it is the first thing the parsed mapping is asked.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenMappingWasParsed_ShouldAnswerAsAMappingBuiltInCode()
    {
        foreach (int count in s_parsedEntryCounts)
        {
            for (int i = 0; i < count; i++)
            {
                string key = "k" + i;
                string expected = i.ToString(System.Globalization.CultureInfo.InvariantCulture);

                Assert.AreEqual(expected, ParseEntries(count)[key]!.ToYamlString().TrimEnd(), $"The indexer, {key} of {count}.");
                Assert.IsTrue(ParseEntries(count).ContainsKey(key), $"ContainsKey, {key} of {count}.");
                Assert.IsTrue(ParseEntries(count).TryGetValue(key, out YamlNode? value), $"TryGetValue, {key} of {count}.");
                Assert.AreEqual(expected, value!.ToYamlString().TrimEnd(), $"TryGetValue's value, {key} of {count}.");
            }

            foreach (string absent in (string[])["K0", "k", "k99", string.Empty])
            {
                Assert.IsNull(ParseEntries(count)[absent], $"The indexer, '{absent}' of {count}.");
                Assert.IsFalse(ParseEntries(count).ContainsKey(absent), $"ContainsKey, '{absent}' of {count}.");
                Assert.IsFalse(ParseEntries(count).TryGetValue(absent, out YamlNode? value), $"TryGetValue, '{absent}' of {count}.");
                Assert.IsNull(value, $"TryGetValue's value, '{absent}' of {count}.");
                Assert.IsFalse(ParseEntries(count).Remove(absent), $"Remove, '{absent}' of {count}.");
            }
        }
    }

    /// <summary>
    /// Verifies that a parsed mapping goes on answering as one assembled in code when it is asked again and again, over
    /// which a short one goes from searching its entries to looking a key up, and that it can still be changed then.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenParsedMappingIsAskedManyTimes_ShouldGoOnAnsweringTheSame()
    {
        foreach (int count in s_parsedEntryCounts)
        {
            YamlObject sut = ParseEntries(count);
            for (int asked = 0; asked < 60; asked++)
            {
                int number = asked % (count + 2);
                string key = "k" + number;
                string name = $"{key} of {count}, asked {asked} times before";

                Assert.AreEqual(number < count, sut.TryGetValue(key, out YamlNode? value), name);
                Assert.AreEqual(number < count ? number : null, value?.AsValue().GetValue<long>(), name);
                Assert.AreSame(value, sut[key], name);
            }

            sut["k0"] = null;
            sut["last"] = null;

            Assert.IsTrue(sut.ContainsKey("last"), $"The key added to {count}.");
            Assert.IsNull(sut["k0"], $"The value replaced in {count}.");
            Assert.AreEqual("last", sut.Keys[^1], $"The last key of {count}.");
        }
    }

    /// <summary>
    /// Verifies that a null key is rejected by every member that takes one, for a parsed mapping of any size as for one
    /// assembled in code.
    /// </summary>
    /// <param name="count">The number of entries in the mapping.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(40)]
    public void Lookup_WhenKeyIsNull_ShouldThrowArgumentNullException(int count)
    {
        Action<YamlObject>[] operations =
        [
            static sut => _ = sut[null!],
            static sut => sut[null!] = null,
            static sut => _ = sut.ContainsKey(null!),
            static sut => _ = sut.TryGetValue(null!, out _),
            static sut => sut.Remove(null!),
            static sut => sut.Add(null!, null),
        ];

        foreach (Action<YamlObject> operation in operations)
        {
            YamlObject sut = ParseEntries(count);

            var ex = Assert.ThrowsExactly<ArgumentNullException>(() =>
            {
                operation(sut);
            });

            Assert.AreEqual("key", ex.ParamName);
        }
    }

    /// <summary>
    /// Verifies that seeded sequences of lookups, additions, assignments, removals, enumerations and writes leave a parsed
    /// mapping with the entries, the order and the text of a mapping assembled in code and changed the same way.
    /// </summary>
    [TestMethod]
    public void Mutate_WhenMappingWasParsed_ShouldStayEqualToAMappingBuiltInCode()
    {
        for (int seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            int count = s_parsedEntryCounts[seed % s_parsedEntryCounts.Length];
            YamlObject sut = ParseEntries(count);
            var expected = new YamlObject();
            for (int i = 0; i < count; i++)
                expected.Add("k" + i, YamlValue.Create((long)i));

            for (int step = 0; step < 12; step++)
            {
                string key = "k" + random.Next(0, count + 4);
                int operation = random.Next(8);
                string name = $"seed {seed}, step {step}, operation {operation} on {key}";
                switch (operation)
                {
                    case 0:
                        Assert.AreEqual(expected.ContainsKey(key), sut.ContainsKey(key), name);
                        break;

                    case 1:
                        Assert.AreEqual(expected[key]?.ToYamlString(), sut[key]?.ToYamlString(), name);
                        break;

                    case 2:
                        expected[key] = YamlValue.Create("s" + step);
                        sut[key] = YamlValue.Create("s" + step);
                        break;

                    case 3:
                        Assert.AreEqual(expected.Remove(key), sut.Remove(key), name);
                        break;

                    case 4 when !expected.ContainsKey(key):
                        expected.Add(key, null);
                        sut.Add(key, null);
                        break;

                    case 5:
                        CollectionAssert.AreEqual(Entries(expected), Entries(sut), name);
                        break;

                    case 6:
                        Assert.AreEqual(expected.ToYamlString(), sut.ToYamlString(), name);
                        break;

                    default:
                        Assert.AreEqual(expected.Count, sut.Count, name);
                        CollectionAssert.AreEqual(expected.Keys.ToArray(), sut.Keys.ToArray(), name);
                        break;
                }
            }

            CollectionAssert.AreEqual(Entries(expected), Entries(sut), $"The entries of seed {seed}.");
            Assert.AreEqual(expected.ToYamlString(), sut.ToYamlString(), $"The text of seed {seed}.");
        }
    }

    /// <summary>
    /// Verifies that removing or replacing an entry of a parsed mapping detaches the value it held, and that a value the
    /// mapping still holds cannot be added elsewhere.
    /// </summary>
    /// <param name="count">The number of entries in the mapping.</param>
    [TestMethod]
    [DataRow(2)]
    [DataRow(40)]
    public void Remove_WhenMappingWasParsed_ShouldDetachTheValue(int count)
    {
        YamlObject sut = ParseEntries(count);
        YamlNode removed = sut["k0"]!;
        YamlNode replaced = sut["k1"]!;
        var other = new YamlObject();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            other.Add("held", removed);
        });
        sut.Remove("k0");
        sut["k1"] = YamlValue.Create("new");
        other.Add("removed", removed);
        other.Add("replaced", replaced);

        Assert.AreEqual("removed: 0\nreplaced: 1\n", other.ToYamlString());
        Assert.AreEqual(count - 1, sut.Count);
    }

    /// <summary>
    /// Verifies that <see cref="YamlObject.Keys" />, taken before anything else is asked of a parsed mapping, goes on
    /// showing the mapping's keys as entries are added and removed.
    /// </summary>
    [TestMethod]
    public void Keys_WhenTakenBeforeTheMappingChanges_ShouldShowTheChanges()
    {
        YamlObject sut = ParseEntries(3);
        IReadOnlyList<string> keys = sut.Keys;

        sut.Remove("k1");
        sut.Add("last", null);

        CollectionAssert.AreEqual(new[] { "k0", "k2", "last" }, keys.ToArray());
        Assert.AreSame(keys, sut.Keys);
    }

    /// <summary>
    /// Verifies that changing a parsed mapping while it is being enumerated throws
    /// <see cref="InvalidOperationException" /> at the next entry, as it does for a mapping assembled in code.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenMappingChangesWhileEnumerated_ShouldThrowInvalidOperationException()
    {
        YamlObject sut = ParseEntries(3);
        using IEnumerator<KeyValuePair<string, YamlNode?>> entries = sut.GetEnumerator();
        Assert.IsTrue(entries.MoveNext());
        sut.Add("last", null);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            entries.MoveNext();
        });
    }

    /// <summary>
    /// Verifies that replacing the value of an entry of a mapping that is being enumerated lets the enumeration go on and
    /// show the new value, whether the mapping was parsed or assembled in code.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenValueIsReplacedWhileEnumerated_ShouldShowTheNewValue()
    {
        var built = new YamlObject { { "k0", YamlValue.Create(0L) }, { "k1", YamlValue.Create(1L) }, { "k2", YamlValue.Create(2L) } };
        foreach (YamlObject sut in (YamlObject[])[built, ParseEntries(3)])
        {
            List<long?> values = [];
            foreach (KeyValuePair<string, YamlNode?> entry in sut)
            {
                values.Add(entry.Value?.AsValue().GetValue<long>());
                sut["k1"] = YamlValue.Create(10L);
            }

            CollectionAssert.AreEqual(new long?[] { 0, 10, 2 }, values);
        }
    }

    /// <summary>
    /// Verifies that threads reading one parsed mapping at the same time, which between them make a short one build its
    /// list of keys and its lookup, each see every entry.
    /// </summary>
    /// <param name="count">The number of entries in the mapping.</param>
    [TestMethod]
    [DataRow(3)]
    [DataRow(8)]
    [DataRow(40)]
    public void Lookup_WhenThreadsReadOneParsedMapping_ShouldShowEachEveryEntry(int count)
    {
        for (int round = 0; round < 200; round++)
        {
            YamlObject sut = ParseEntries(count);
            string text = ParseEntries(count).ToYamlString();

            _ = Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = 4 }, reader =>
            {
                for (int i = 0; i < 40; i++)
                    Assert.IsNotNull(sut["k" + ((i + (reader * 10)) % count)]);

                Assert.HasCount(count, Entries(sut));
                Assert.AreEqual(text, sut.ToYamlString());
            });
        }
    }

    /// <summary>
    /// Verifies that a parsed mapping whose duplicate key is allowed, and one whose merge key supplies entries, hold each
    /// key once, with the value the options select.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenParsedMappingRepeatsOrMergesKeys_ShouldHoldEachKeyOnce()
    {
        YamlObject first = YamlSerializer.Deserialize<YamlObject>("a: 1\nb: 2\na: 3\n", new YamlSerializerOptions { DuplicateKeyBehavior = YamlDuplicateKeyBehavior.UseFirst })!;
        YamlObject last = YamlSerializer.Deserialize<YamlObject>("a: 1\nb: 2\na: 3\n", new YamlSerializerOptions { DuplicateKeyBehavior = YamlDuplicateKeyBehavior.UseLast })!;
        YamlObject merged = YamlNode.Parse("base: &b {a: 1, b: 2}\nc:\n  b: 3\n  <<: *b\n")!["c"]!.AsObject();

        Assert.AreEqual("a: 1\nb: 2\n", first.ToYamlString());
        Assert.AreEqual("1\n", first["a"]!.ToYamlString());
        Assert.AreEqual("b: 2\na: 3\n", last.ToYamlString());
        Assert.AreEqual("3\n", last["a"]!.ToYamlString());
        Assert.AreEqual("b: 3\na: 1\n", merged.ToYamlString());
        Assert.AreEqual("3\n", merged["b"]!.ToYamlString());
    }

    /// <summary>
    /// Parses a mapping of the keys <c>k0</c>, <c>k1</c> and so on, each with its number as its value.
    /// </summary>
    /// <param name="count">The number of entries.</param>
    /// <returns>A mapping nothing has been asked of yet.</returns>
    private static YamlObject ParseEntries(int count)
    {
        var text = new StringBuilder(count == 0 ? "{}" : string.Empty);
        for (int i = 0; i < count; i++)
            text.Append('k').Append(i).Append(": ").Append(i).Append('\n');

        return YamlNode.Parse(text.ToString())!.AsObject();
    }

    /// <summary>
    /// Lists a mapping's entries as its enumerator gives them.
    /// </summary>
    /// <param name="mapping">The mapping.</param>
    /// <returns>Each entry as its key and its value's text.</returns>
    private static List<string> Entries(YamlObject mapping) =>
        mapping.Select(entry => entry.Key + "=" + entry.Value?.ToYamlString()).ToList();
}
