// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeObjectTests.ParsedDictionaries.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Bencode.Document;

namespace Bodu.Text.Bencode.Nodes;

/// <summary>
/// Verifies that a dictionary read from bytes, whose key lookup is built only when something needs it, behaves as one
/// assembled in code from the same entries, whatever it is asked first.
/// </summary>
public partial class BencodeObjectTests
{
    /// <summary>The numbers of entries the parsed dictionaries hold: none, a few, which are searched in order, and enough to need a lookup.</summary>
    private static readonly int[] s_parsedEntryCounts = [0, 1, 2, 3, 4, 5, 8, 9, 16, 40];

    /// <summary>
    /// Verifies that every member answers a present key, an absent key and a key that differs only in case as it does for
    /// a dictionary assembled in code, when it is the first thing the parsed dictionary is asked.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenDictionaryWasParsed_ShouldAnswerAsADictionaryBuiltInCode()
    {
        foreach (int count in s_parsedEntryCounts)
        {
            for (int i = 0; i < count; i++)
            {
                string key = Key(i);

                Assert.AreEqual(i, (long)ParseEntries(count)[key]!, $"The indexer, {key} of {count}.");
                Assert.IsTrue(ParseEntries(count).ContainsKey(key), $"ContainsKey, {key} of {count}.");
                Assert.IsTrue(ParseEntries(count).TryGetValue(key, out BencodeNode? value), $"TryGetValue, {key} of {count}.");
                Assert.AreEqual(i, (long)value!, $"TryGetValue's value, {key} of {count}.");
                Assert.IsTrue(ParseEntries(count).TryGetPropertyValue(key, out value), $"TryGetPropertyValue, {key} of {count}.");
                Assert.AreEqual(i, (long)value!, $"TryGetPropertyValue's value, {key} of {count}.");

                BencodeObject sut = ParseEntries(count);
                Assert.IsFalse(sut.Contains(new KeyValuePair<string, BencodeNode?>(key, BencodeValue.Create((long)i))), $"Contains with another node, {key} of {count}.");
                Assert.IsTrue(sut.Contains(new KeyValuePair<string, BencodeNode?>(key, sut[key])), $"Contains with its own node, {key} of {count}.");
            }

            foreach (string absent in (string[])["K00", "k", "k99", string.Empty])
            {
                _ = Assert.ThrowsExactly<KeyNotFoundException>(() =>
                {
                    _ = ParseEntries(count)[absent];
                });
                Assert.IsFalse(ParseEntries(count).ContainsKey(absent), $"ContainsKey, '{absent}' of {count}.");
                Assert.IsFalse(ParseEntries(count).TryGetValue(absent, out BencodeNode? value), $"TryGetValue, '{absent}' of {count}.");
                Assert.IsNull(value, $"TryGetValue's value, '{absent}' of {count}.");
                Assert.IsFalse(ParseEntries(count).Remove(absent), $"Remove, '{absent}' of {count}.");
            }
        }
    }

    /// <summary>
    /// Verifies that a parsed dictionary goes on answering as one assembled in code when it is asked again and again,
    /// over which a short one goes from searching its entries to looking a key up, and that it can still be changed then.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenParsedDictionaryIsAskedManyTimes_ShouldGoOnAnsweringTheSame()
    {
        foreach (int count in s_parsedEntryCounts)
        {
            BencodeObject sut = ParseEntries(count);
            for (int asked = 0; asked < 60; asked++)
            {
                int number = asked % (count + 2);
                string name = $"{Key(number)} of {count}, asked {asked} times before";

                Assert.AreEqual(number < count, sut.TryGetValue(Key(number), out BencodeNode? value), name);
                Assert.AreEqual(number < count ? number : null, value?.GetValue<long>(), name);
                Assert.AreEqual(number < count, sut.ContainsKey(Key(number)), name);
            }

            sut[Key(0)] = BencodeValue.Create("new");
            sut["last"] = BencodeValue.Create("added");

            Assert.AreEqual("added", (string)sut["last"]!, $"The value added to {count}.");
            Assert.AreEqual("new", (string)sut[Key(0)]!, $"The value replaced in {count}.");
            Assert.HasCount(Math.Max(count, 1) + 1, sut);
        }
    }

    /// <summary>
    /// Verifies that the message of the exception an absent key throws names the key, for a parsed dictionary of any size
    /// as for one assembled in code.
    /// </summary>
    /// <param name="count">The number of entries in the dictionary.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(40)]
    public void Indexer_WhenKeyIsAbsentFromAParsedDictionary_ShouldThrowTheDictionarysException(int count)
    {
        var expected = Assert.ThrowsExactly<KeyNotFoundException>(() =>
        {
            _ = new BencodeObject()["absent"];
        });

        var ex = Assert.ThrowsExactly<KeyNotFoundException>(() =>
        {
            _ = ParseEntries(count)["absent"];
        });

        Assert.AreEqual(expected.Message, ex.Message);
    }

    /// <summary>
    /// Verifies that a null key is rejected by every member that takes one, for a parsed dictionary of any size as for
    /// one assembled in code.
    /// </summary>
    /// <param name="count">The number of entries in the dictionary.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(40)]
    public void Lookup_WhenKeyIsNull_ShouldThrowArgumentNullException(int count)
    {
        Action<BencodeObject>[] operations =
        [
            static sut => _ = sut[null!],
            static sut => sut[null!] = null,
            static sut => _ = sut.ContainsKey(null!),
            static sut => _ = sut.TryGetValue(null!, out _),
            static sut => _ = sut.TryGetPropertyValue(null!, out _),
            static sut => sut.Remove(null!),
            static sut => sut.Add(null!, null),
        ];

        foreach (Action<BencodeObject> operation in operations)
        {
            BencodeObject sut = ParseEntries(count);

            var ex = Assert.ThrowsExactly<ArgumentNullException>(() =>
            {
                operation(sut);
            });

            Assert.AreEqual("key", ex.ParamName);
        }
    }

    /// <summary>
    /// Verifies that seeded sequences of lookups, additions, assignments, removals, clears, enumerations, clones and
    /// writes leave a parsed dictionary with the entries, the order and the bytes of a dictionary assembled in code and
    /// changed the same way.
    /// </summary>
    [TestMethod]
    public void Mutate_WhenDictionaryWasParsed_ShouldStayEqualToADictionaryBuiltInCode()
    {
        for (int seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            int count = s_parsedEntryCounts[seed % s_parsedEntryCounts.Length];
            BencodeObject sut = ParseEntries(count);
            var expected = new BencodeObject();
            for (int i = 0; i < count; i++)
                expected.Add(Key(i), BencodeValue.Create((long)i));

            for (int step = 0; step < 12; step++)
            {
                string key = Key(random.Next(0, count + 4));
                int operation = random.Next(11);
                string name = $"seed {seed}, step {step}, operation {operation} on {key}";
                switch (operation)
                {
                    case 0:
                        Assert.AreEqual(expected.ContainsKey(key), sut.ContainsKey(key), name);
                        break;

                    case 1:
                        Assert.AreEqual(expected.TryGetValue(key, out BencodeNode? expectedValue), sut.TryGetValue(key, out BencodeNode? value), name);
                        Assert.IsTrue(BencodeNode.DeepEquals(expectedValue, value), name);
                        break;

                    case 2:
                        expected[key] = BencodeValue.Create("s" + step);
                        sut[key] = BencodeValue.Create("s" + step);
                        break;

                    case 3:
                        Assert.AreEqual(expected.Remove(key), sut.Remove(key), name);
                        break;

                    case 4 when !expected.ContainsKey(key):
                        expected.Add(key, BencodeValue.Create((long)step));
                        sut.Add(key, BencodeValue.Create((long)step));
                        break;

                    case 5:
                        CollectionAssert.AreEqual(Entries(expected), Entries(sut), name);
                        break;

                    case 6:
                        CollectionAssert.AreEqual(expected.ToByteArray(), sut.ToByteArray(), name);
                        break;

                    case 7:
                        expected = expected.DeepClone().AsObject();
                        sut = sut.DeepClone().AsObject();
                        break;

                    case 8 when random.Next(4) == 0:
                        expected.Clear();
                        sut.Clear();
                        break;

                    case 9:
                        CollectionAssert.AreEqual(expected.Keys.ToArray(), sut.Keys.ToArray(), name);
                        CollectionAssert.AreEqual(expected.Values.Select(v => v!.ToString()).ToArray(), sut.Values.Select(v => v!.ToString()).ToArray(), name);
                        break;

                    default:
                        Assert.AreEqual(expected.Count, sut.Count, name);
                        Assert.IsTrue(BencodeNode.DeepEquals(expected, sut), name);
                        Assert.IsTrue(BencodeNode.DeepEquals(sut, expected), name);
                        break;
                }
            }

            CollectionAssert.AreEqual(Entries(expected), Entries(sut), $"The entries of seed {seed}.");
            CollectionAssert.AreEqual(expected.ToByteArray(), sut.ToByteArray(), $"The bytes of seed {seed}.");
        }
    }

    /// <summary>
    /// Verifies that removing, replacing or clearing the entries of a parsed dictionary detaches each value it held, and
    /// that a value the dictionary still holds cannot be added elsewhere.
    /// </summary>
    /// <param name="count">The number of entries in the dictionary.</param>
    [TestMethod]
    [DataRow(3)]
    [DataRow(40)]
    public void Remove_WhenDictionaryWasParsed_ShouldDetachTheValue(int count)
    {
        BencodeObject sut = ParseEntries(count);
        BencodeNode removed = sut[Key(0)]!;
        BencodeNode replaced = sut[Key(1)]!;
        BencodeNode cleared = sut[Key(2)]!;
        Assert.AreSame(sut, removed.Parent);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            new BencodeArray().Add(removed);
        });

        Assert.IsTrue(sut.Remove(new KeyValuePair<string, BencodeNode?>(Key(0), removed)));
        sut[Key(1)] = BencodeValue.Create("new");
        sut.Clear();

        Assert.IsNull(removed.Parent);
        Assert.IsNull(replaced.Parent);
        Assert.IsNull(cleared.Parent);
        Assert.AreEqual(0, sut.Count);
    }

    /// <summary>
    /// Verifies that a dictionary cloned before anything else is asked of it is independent of the one it was cloned
    /// from, and that its values belong to the clone.
    /// </summary>
    /// <param name="count">The number of entries in the dictionary.</param>
    [TestMethod]
    [DataRow(3)]
    [DataRow(40)]
    public void DeepClone_WhenDictionaryWasParsed_ShouldCopyTheEntries(int count)
    {
        BencodeObject sut = ParseEntries(count);

        BencodeObject clone = sut.DeepClone().AsObject();
        sut.Remove(Key(0));

        CollectionAssert.AreEqual(ParseEntries(count).ToByteArray(), clone.ToByteArray());
        Assert.AreSame(clone, clone[Key(1)]!.Parent);
        Assert.AreNotSame(sut[Key(1)], clone[Key(1)]);
    }

    /// <summary>
    /// Verifies that <see cref="BencodeObject.CopyTo" />, asked of a parsed dictionary first, copies its entries in order.
    /// </summary>
    [TestMethod]
    public void CopyTo_WhenDictionaryWasParsed_ShouldCopyTheEntriesInOrder()
    {
        var entries = new KeyValuePair<string, BencodeNode?>[4];

        ParseEntries(3).CopyTo(entries, 1);

        CollectionAssert.AreEqual(new[] { null, Key(0), Key(1), Key(2) }, entries.Select(entry => entry.Key).ToArray());
        CollectionAssert.AreEqual(new long[] { 0, 1, 2 }, entries.Skip(1).Select(entry => (long)entry.Value!).ToArray());
    }

    /// <summary>
    /// Verifies that replacing the value of an entry of a dictionary that is being enumerated lets the enumeration go on
    /// and show the new value, whether the dictionary was parsed or assembled in code.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenValueIsReplacedWhileEnumerated_ShouldShowTheNewValue()
    {
        var built = new BencodeObject { [Key(0)] = BencodeValue.Create(0L), [Key(1)] = BencodeValue.Create(1L), [Key(2)] = BencodeValue.Create(2L) };
        foreach (BencodeObject sut in (BencodeObject[])[built, ParseEntries(3)])
        {
            List<long> values = [];
            foreach (KeyValuePair<string, BencodeNode?> entry in sut)
            {
                values.Add((long)entry.Value!);
                sut[Key(1)] = BencodeValue.Create(10L);
            }

            CollectionAssert.AreEqual(new long[] { 0, 10, 2 }, values);
        }
    }

    /// <summary>
    /// Verifies that threads reading one parsed dictionary at the same time, which between them make it build its
    /// lookup, each see every entry.
    /// </summary>
    /// <param name="count">The number of entries in the dictionary.</param>
    [TestMethod]
    [DataRow(3)]
    [DataRow(8)]
    [DataRow(40)]
    public void Lookup_WhenThreadsReadOneParsedDictionary_ShouldShowEachEveryEntry(int count)
    {
        for (int round = 0; round < 200; round++)
        {
            BencodeObject sut = ParseEntries(count);
            string text = ParseEntries(count).ToString();

            _ = Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = 4 }, reader =>
            {
                for (int i = 0; i < 40; i++)
                {
                    int index = (i + (reader * 10)) % count;
                    Assert.AreEqual(index, (long)sut[Key(index)]!);
                }

                Assert.HasCount(count, Entries(sut));
                Assert.AreEqual(text, sut.ToString());
            });
        }
    }

    /// <summary>
    /// Verifies that the dictionaries of a list, whose keys differ from one to the next in every way they can - absent,
    /// inserted, longer, changed in one character, beyond ASCII, and all different - are each read with their own keys.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenDictionariesOfAListDifferInTheirKeys_ShouldGiveEachItsOwnKeys()
    {
        string[][] shapes =
        [
            ["a", "bb", "ccc"],
            ["a", "bb", "ccc"],
            ["a", "ccc"],
            ["a", "b", "bb", "ccc", "d"],
            ["bb"],
            [],
            ["a", "bb", "ccd"],
            ["A", "Bb", "ccc"],
            ["a", "caf\u00e9", "\u4e2d"],
            ["a", "caf\u00e8", "\u4e2d"],
            ["a", "caf\u00e9", "\u4e2d"],
            ["caf\u00e9"],
            ["x", "y", "z"],
            ["a", "bb", "ccc", "dd", "ee", "ff", "gg", "hh", "ii", "jj"],
        ];
        var random = new Random(20270102);
        for (int round = 0; round < 200; round++)
        {
            List<string[]> list = Enumerable.Range(0, 12).Select(_ => shapes[random.Next(shapes.Length)]).ToList();
            var source = new BencodeArray();
            foreach (string[] keys in list)
            {
                var item = new BencodeObject();
                foreach (string key in keys)
                    item.Add(key, new BencodeObject { [key + "1"] = BencodeValue.Create(key) });

                source.Add(item);
            }

            BencodeArray parsed = BencodeNode.Parse(source.ToByteArray())!.AsArray();

            for (int i = 0; i < list.Count; i++)
            {
                CollectionAssert.AreEqual(list[i], parsed[i]!.AsObject().Keys.ToArray(), $"The keys of dictionary {i} in round {round}.");
                foreach (string key in list[i])
                    Assert.AreEqual(key, (string)parsed[i]!.AsObject()[key]!.AsObject()[key + "1"]!, $"The value of {key} in dictionary {i} of round {round}.");
            }

            CollectionAssert.AreEqual(source.ToByteArray(), parsed.ToByteArray(), $"The bytes of round {round}.");
        }
    }

    /// <summary>
    /// Verifies that a key whose bytes are not valid UTF-8 is refused in the later dictionaries of a list as it is in the
    /// first, at the position of the key.
    /// </summary>
    [TestMethod]
    public void Parse_WhenALaterDictionaryHasAKeyThatIsNotUtf8_ShouldThrowBencodeFormatException()
    {
        byte[] data = [.. "ld2:abi1eed2:"u8, 0xC3, 0x28, .. "i1eee"u8];

        var ex = Assert.ThrowsExactly<BencodeFormatException>(() =>
        {
            _ = BencodeNode.Parse(data);
        });

        Assert.AreEqual(11, ex.Offset);
    }

    /// <summary>
    /// Verifies that the dictionaries of a list whose keys are unsorted and repeated, as the options allow, each hold every
    /// key once, with the last value written for it.
    /// </summary>
    [TestMethod]
    public void Lookup_WhenParsedDictionariesRepeatKeys_ShouldHoldEachKeyOnceWithItsLastValue()
    {
        byte[] data = "ld1:bi1e1:ai2e1:bi3eed1:bi4e1:ai5e1:bi6eee"u8.ToArray();

        BencodeArray parsed = BencodeNode.Parse(data, default, new BencodeDocumentOptions { AllowUnsortedKeys = true, AllowDuplicateKeys = true })!.AsArray();

        Assert.AreEqual("ld1:ai2e1:bi3eed1:ai5e1:bi6eee", parsed.ToString());
        CollectionAssert.AreEqual(new[] { "b", "a" }, parsed[1]!.AsObject().Keys.ToArray());
        Assert.AreEqual(2, parsed[1]!.AsObject().Count);
    }

    /// <summary>
    /// Verifies that seeded trees of dictionaries and lists within each other, whose keys are drawn from a few so that a
    /// dictionary often resembles the one before it in part, are read with the keys and values the document model reads
    /// and are written back byte for byte.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenNestedContainersResembleEachOther_ShouldReadEachWithItsOwnEntries()
    {
        string[] keys = ["a", "aa", "ab", "b", "length", "name", "nam\u00e9", "path", "path.utf-8", "z"];
        for (int seed = 0; seed < 2_000; seed++)
        {
            var random = new Random(seed);
            var text = new StringBuilder();
            Append(text, random, 0);
            byte[] source = Encoding.UTF8.GetBytes(text.ToString());

            BencodeNode node = BencodeNode.Parse(source)!;

            using var document = BencodeDocument.Parse(source);
            AssertSame(document.RootElement, node, $"seed {seed}");
            CollectionAssert.AreEqual(source, node.ToByteArray(), $"The bytes of seed {seed}.");
            CollectionAssert.AreEqual(source, node.DeepClone().ToByteArray(), $"The clone's bytes of seed {seed}.");
        }

        void Append(StringBuilder text, Random random, int depth)
        {
            switch (depth == 5 ? 0 : random.Next(depth == 0 ? 2 : 0, 6))
            {
                case 0:
                    text.Append('i').Append(random.Next(1_000)).Append('e');
                    break;

                case 1:
                    text.Append("3:abc");
                    break;

                case 2 or 3:
                    text.Append('l');
                    for (int count = random.Next(5); count > 0; count--)
                        Append(text, random, depth + 1);

                    text.Append('e');
                    break;

                default:
                    text.Append('d');
                    foreach (string key in keys.OrderBy(Encoding.UTF8.GetBytes, Comparer<byte[]>.Create(static (x, y) => x.AsSpan().SequenceCompareTo(y))))
                    {
                        if (random.Next(3) > 0)
                            continue;

                        text.Append(Encoding.UTF8.GetByteCount(key)).Append(':').Append(key);
                        Append(text, random, depth + 1);
                    }

                    text.Append('e');
                    break;
            }
        }

        static void AssertSame(BencodeElement expected, BencodeNode actual, string name)
        {
            Assert.AreEqual(expected.ValueKind, actual.GetValueKind(), name);
            switch (actual)
            {
                case BencodeObject obj:
                    CollectionAssert.AreEqual(expected.EnumerateObject().Select(property => property.Name).ToArray(), obj.Keys.ToArray(), name);
                    foreach (BencodeProperty property in expected.EnumerateObject())
                        AssertSame(property.Value, obj[property.Name]!, name);

                    break;

                case BencodeArray array:
                    Assert.AreEqual(expected.GetArrayLength(), array.Count, name);
                    for (int i = 0; i < array.Count; i++)
                        AssertSame(expected[i], array[i]!, name);

                    break;
            }
        }
    }

    /// <summary>
    /// Parses a dictionary of the keys <c>k00</c>, <c>k01</c> and so on, each with its number as its value.
    /// </summary>
    /// <param name="count">The number of entries.</param>
    /// <returns>A dictionary nothing has been asked of yet.</returns>
    private static BencodeObject ParseEntries(int count)
    {
        var text = new StringBuilder("d");
        for (int i = 0; i < count; i++)
            text.Append("3:").Append(Key(i)).Append('i').Append(i).Append('e');

        return BencodeNode.Parse(Encoding.ASCII.GetBytes(text.Append('e').ToString()))!.AsObject();
    }

    /// <summary>
    /// Gives the key of an entry, in an order that is the order of the entries.
    /// </summary>
    /// <param name="index">The entry's number, below a hundred.</param>
    /// <returns>The key.</returns>
    private static string Key(int index) =>
        "k" + index.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Lists a dictionary's entries as its enumerator gives them.
    /// </summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <returns>Each entry as its key and its value's bytes as text.</returns>
    private static List<string> Entries(BencodeObject dictionary) =>
        dictionary.Select(entry => entry.Key + "=" + entry.Value).ToList();
}
