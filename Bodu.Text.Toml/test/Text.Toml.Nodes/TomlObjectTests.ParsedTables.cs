// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.ParsedTables.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies that a table a parse builds behaves as a table built member by member, whichever member touches it first:
/// the same results, the same exceptions with the same messages, and the same members afterwards, including when many
/// threads read it at once.
/// </summary>
public partial class TomlObjectTests
{
    /// <summary>The document whose root table the first-touch tests parse: scalars, an array, a nested table, and with case-insensitive names a name that differs from another only in case is absent.</summary>
    private const string ParsedTableToml = "a = 1\nb = 'two'\nC = 3.5\nd = [1, 2]\n[e]\nf = true\n";

    /// <summary>
    /// Verifies that the first operation on a parsed table gives the result, the exception and the members afterwards
    /// that it gives on a table built member by member with the same members, whichever member it is.
    /// </summary>
    /// <param name="operation">The operation applied first.</param>
    /// <param name="caseInsensitive">Whether the tables compare names ignoring case.</param>
    [TestMethod]
    [DynamicData(nameof(FirstOperations))]
    public void FirstOperation_WhenAParsedTableIsFirstTouchedByAnyMember_ShouldBehaveAsABuiltTable(string operation, bool caseInsensitive)
    {
        var options = new TomlNodeOptions { PropertyNameCaseInsensitive = caseInsensitive };
        var parsed = (TomlObject)TomlNode.Parse(Encoding.UTF8.GetBytes(ParsedTableToml), options)!;

        // A deep clone sets each member of a new table through the indexer, so it is a table built member by member.
        var built = (TomlObject)TomlNode.Parse(Encoding.UTF8.GetBytes(ParsedTableToml), options)!.DeepClone();

        string expected = ApplyFirstOperation(built, operation);
        string actual = ApplyFirstOperation(parsed, operation);

        Assert.AreEqual(expected, actual, operation);
        Assert.AreEqual(DescribeTable(built), DescribeTable(parsed), operation);
    }

    /// <summary>
    /// Verifies that many threads looking members up at once in tables a parse has just built, none of which has been
    /// looked up before, each find every member with its value.
    /// </summary>
    [TestMethod]
    public void Lookups_WhenManyThreadsReadParsedTablesAtOnce_ShouldEachFindEveryMember()
    {
        const int Tables = 64;
        const int Members = 40;
        var document = new StringBuilder();
        for (int table = 0; table < Tables; table++)
        {
            document.Append(CultureInfo.InvariantCulture, $"[t{table}]\n");
            for (int member = 0; member < Members; member++)
                document.Append(CultureInfo.InvariantCulture, $"m{member} = {(table * Members) + member}\n");
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(document.ToString());
        int threads = Math.Max(4, Environment.ProcessorCount);
        var failures = new ConcurrentQueue<string>();
        for (int round = 0; round < 20; round++)
        {
            var root = (TomlObject)TomlNode.Parse(utf8)!;
            TomlObject[] tables = [.. root.Select(entry => (TomlObject)entry.Value!)];
            using var start = new Barrier(threads);
            var workers = new Thread[threads];
            for (int worker = 0; worker < threads; worker++)
            {
                int offset = worker;
                workers[worker] = new Thread(() =>
                {
                    start.SignalAndWait();
                    try
                    {
                        for (int i = 0; i < Tables; i++)
                        {
                            int table = (i + offset) % Tables;
                            for (int member = 0; member < Members; member++)
                            {
                                string key = "m" + member.ToString(CultureInfo.InvariantCulture);
                                long expected = (table * Members) + member;
                                bool found = (offset % 3) switch
                                {
                                    0 => tables[table].TryGetValue(key, out TomlNode? value) && value!.GetValue<long>() == expected,
                                    1 => tables[table].ContainsKey(key) && tables[table][key]!.GetValue<long>() == expected,
                                    _ => tables[table].TryGetPropertyValue(key, out TomlNode? value) && value!.GetValue<long>() == expected,
                                };

                                if (!found)
                                    failures.Enqueue(string.Create(CultureInfo.InvariantCulture, $"round {round}, thread {offset}: t{table}.{key}"));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        // A failure on a worker thread is reported by the test rather than ending the process.
                        failures.Enqueue(string.Create(CultureInfo.InvariantCulture, $"round {round}, thread {offset}: {ex.GetType().Name}: {ex.Message}"));
                    }
                });
                workers[worker].Start();
            }

            foreach (Thread worker in workers)
                worker.Join();
        }

        Assert.IsTrue(failures.IsEmpty, string.Join("; ", failures.Take(10)));
    }

    /// <summary>
    /// Gets the operations of the first-touch test, each with ordinal and with case-insensitive names.
    /// </summary>
    /// <value>Rows of an operation's name and whether names compare ignoring case.</value>
    private static IEnumerable<object[]> FirstOperations =>
        from operation in new[]
        {
            "get", "get missing", "get null", "get other case", "set existing", "set new", "set null", "set other case",
            "Add", "Add existing", "Add other case", "Add null", "Add pair", "Remove", "Remove missing", "Remove null",
            "Remove other case", "Remove pair", "Remove pair of another value", "Contains pair", "Contains pair of another value",
            "ContainsKey", "ContainsKey missing", "ContainsKey null", "ContainsKey other case", "TryGetValue",
            "TryGetValue missing", "TryGetValue null", "TryGetPropertyValue", "Clear", "Count", "Keys", "Values", "CopyTo",
            "enumerate", "DeepClone", "DeepEquals", "ToString", "remove and add past the room",
        }
        from caseInsensitive in new[] { false, true }
        select new object[] { operation, caseInsensitive };

    /// <summary>
    /// Applies an operation of the first-touch test to a table and describes its outcome.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="operation">The operation's name.</param>
    /// <returns>The result, or the type, message and parameter name of the exception thrown.</returns>
    private static string ApplyFirstOperation(TomlObject table, string operation)
    {
        try
        {
            return operation switch
            {
                "get" => Describe(table["b"]),
                "get missing" => Describe(table["zz"]),
                "get null" => Describe(table[null!]),
                "get other case" => Describe(table["c"]),
                "set existing" => SetAndDescribe(table, "a", TomlValue.Create(10L)),
                "set new" => SetAndDescribe(table, "n", TomlValue.Create(10L)),
                "set null" => SetAndDescribe(table, null!, TomlValue.Create(10L)),
                "set other case" => SetAndDescribe(table, "c", TomlValue.Create(10L)),
                "Add" => AddAndDescribe(table, "n"),
                "Add existing" => AddAndDescribe(table, "a"),
                "Add other case" => AddAndDescribe(table, "c"),
                "Add null" => AddAndDescribe(table, null!),
                "Add pair" => AddPairAndDescribe(table, "n"),
                "Remove" => table.Remove("b").ToString(),
                "Remove missing" => table.Remove("zz").ToString(),
                "Remove null" => table.Remove(null!).ToString(),
                "Remove other case" => table.Remove("c").ToString(),
                "Remove pair" => table.Remove(new KeyValuePair<string, TomlNode?>("b", MemberByEnumeration(table, "b"))).ToString(),
                "Remove pair of another value" => table.Remove(new KeyValuePair<string, TomlNode?>("b", TomlValue.Create("two"))).ToString(),
                "Contains pair" => table.Contains(new KeyValuePair<string, TomlNode?>("b", MemberByEnumeration(table, "b"))).ToString(),
                "Contains pair of another value" => table.Contains(new KeyValuePair<string, TomlNode?>("b", TomlValue.Create("two"))).ToString(),
                "ContainsKey" => table.ContainsKey("C").ToString(),
                "ContainsKey missing" => table.ContainsKey("zz").ToString(),
                "ContainsKey null" => table.ContainsKey(null!).ToString(),
                "ContainsKey other case" => table.ContainsKey("c").ToString(),
                "TryGetValue" => table.TryGetValue("d", out TomlNode? d) + Describe(d),
                "TryGetValue missing" => table.TryGetValue("zz", out TomlNode? zz) + Describe(zz),
                "TryGetValue null" => table.TryGetValue(null!, out TomlNode? none) + Describe(none),
                "TryGetPropertyValue" => table.TryGetPropertyValue("a", out TomlNode? a) + Describe(a),
                "Clear" => ClearAndDescribe(table),
                "Count" => table.Count.ToString(CultureInfo.InvariantCulture),
                "Keys" => string.Join(",", table.Keys),
                "Values" => string.Join(",", table.Values.Select(Describe)),
                "CopyTo" => CopyAndDescribe(table),
                "enumerate" => string.Join(",", table.Select(entry => entry.Key + "=" + Describe(entry.Value))),
                "DeepClone" => table.DeepClone().ToString(),
                "DeepEquals" => TomlNode.DeepEquals(table, TomlNode.Parse(Encoding.UTF8.GetBytes(ParsedTableToml))).ToString(),
                "ToString" => table.ToString(),
                "remove and add past the room" => RemoveAndAddPastTheRoom(table),
                _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            return $"!{ex.GetType().Name}: {ex.Message} param={(ex as ArgumentException)?.ParamName}";
        }
    }

    /// <summary>
    /// Describes a table's members: its count, and each member's name, value and parent, in enumeration order and as a
    /// lookup of the name finds it.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The description.</returns>
    private static string DescribeTable(TomlObject table)
    {
        var text = new StringBuilder();
        text.Append(table.Count.ToString(CultureInfo.InvariantCulture)).Append(':');
        foreach (KeyValuePair<string, TomlNode?> entry in table)
        {
            text.Append(entry.Key).Append('=').Append(Describe(entry.Value));
            text.Append(ReferenceEquals(entry.Value?.Parent, table) ? "^" : "?");
            text.Append(table.TryGetValue(entry.Key, out TomlNode? found) && ReferenceEquals(found, entry.Value) ? "@" : "#").Append(';');
        }

        foreach (string probe in (string[])["a", "A", "b", "c", "C", "n", "N", "zz"])
            text.Append(probe).Append(table.ContainsKey(probe) ? '+' : '-');

        return text.ToString();
    }

    /// <summary>
    /// Describes a node: its kind and its text, or <c>null</c>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The description.</returns>
    private static string Describe(TomlNode? node) =>
        node is null ? "null" : node.GetValueKind() + "(" + (node is TomlValue ? node.ToString() : node.GetType().Name) + ")";

    /// <summary>
    /// Sets a member through the indexer and describes the table's count afterwards.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="key">The member's name.</param>
    /// <param name="value">The member's value.</param>
    /// <returns>The description.</returns>
    private static string SetAndDescribe(TomlObject table, string key, TomlNode value)
    {
        table[key] = value;
        return "set " + table.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Adds a member and describes the table's count afterwards.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="key">The member's name.</param>
    /// <returns>The description.</returns>
    private static string AddAndDescribe(TomlObject table, string key)
    {
        table.Add(key, TomlValue.Create(7L));
        return "added " + table.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Adds a member as a pair and describes the table's count afterwards.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="key">The member's name.</param>
    /// <returns>The description.</returns>
    private static string AddPairAndDescribe(TomlObject table, string key)
    {
        table.Add(new KeyValuePair<string, TomlNode?>(key, TomlValue.Create(8L)));
        return "added " + table.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Clears a table and describes its count afterwards.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The description.</returns>
    private static string ClearAndDescribe(TomlObject table)
    {
        table.Clear();
        return "cleared " + table.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Copies a table's members to an array and describes them.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The description.</returns>
    private static string CopyAndDescribe(TomlObject table)
    {
        var pairs = new KeyValuePair<string, TomlNode?>[table.Count + 2];
        table.CopyTo(pairs, 1);
        return string.Join(",", pairs.Select(pair => pair.Key + "=" + Describe(pair.Value)));
    }

    /// <summary>
    /// Removes two members, then adds more members than the parse reserved room for, and describes the names in order.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The description.</returns>
    private static string RemoveAndAddPastTheRoom(TomlObject table)
    {
        _ = table.Remove("a");
        _ = table.Remove("C");
        for (int i = 0; i < 12; i++)
            table["x" + i.ToString(CultureInfo.InvariantCulture)] = TomlValue.Create((long)i);

        _ = table.Remove("x3");
        table["b"] = TomlValue.Create(99L);
        return string.Join(",", table.Keys);
    }

    /// <summary>
    /// Returns the value of a member found by enumerating a table rather than by looking its name up.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="key">The member's name, as the table holds it.</param>
    /// <returns>The member's value.</returns>
    private static TomlNode? MemberByEnumeration(TomlObject table, string key) =>
        table.First(entry => entry.Key == key).Value;
}
