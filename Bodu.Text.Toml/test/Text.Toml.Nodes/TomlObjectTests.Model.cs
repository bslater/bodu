// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.Model.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies that a <see cref="TomlObject" /> behaves, over long seeded sequences of additions, replacements, removals,
/// clears and lookups, as a reference model of a map of names to values beside a list of the names in insertion order:
/// the same members in the same order, the same results, and the same exceptions with the same messages.
/// </summary>
public partial class TomlObjectTests
{
    /// <summary>The names the seeded sequences draw from, among them names that differ only in case.</summary>
    private static readonly string[] ModelNames = ["a", "b", "c", "d", "e", "f", "g", "h", "A", "B", "key", "KEY"];

    /// <summary>
    /// Verifies that every operation of a seeded sequence gives the result and the members the reference model gives,
    /// with ordinal and with case-insensitive names, through tables that grow, shrink, empty and grow again.
    /// </summary>
    /// <param name="seed">The seed of the operation sequence.</param>
    /// <param name="caseInsensitive">Whether the table compares names ignoring case.</param>
    [TestMethod]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    [DataRow(4, true)]
    public void Operations_WhenASeededSequenceRuns_ShouldMatchTheReferenceModel(int seed, bool caseInsensitive)
    {
        var random = new Random(seed);
        var table = new TomlObject(new TomlNodeOptions { PropertyNameCaseInsensitive = caseInsensitive });
        StringComparer comparer = caseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var map = new Dictionary<string, TomlNode?>(comparer);
        var order = new List<string>();

        for (int step = 0; step < 4000; step++)
        {
            string name = ModelNames[random.Next(ModelNames.Length)];
            string label = string.Create(CultureInfo.InvariantCulture, $"seed {seed}, step {step}");
            int operation = random.Next(100);
            if (operation < 30)
            {
                TomlValue value = TomlValue.Create(step);
                string? expected = Outcome(() =>
                {
                    map.Add(name, value);
                    order.Add(name);
                });
                Assert.AreEqual(expected, Outcome(() => table.Add(name, value)), label);
            }
            else if (operation < 50)
            {
                TomlValue value = TomlValue.Create(-step);
                if (!map.ContainsKey(name))
                    order.Add(name);

                map[name] = value;
                table[name] = value;
            }
            else if (operation < 70)
            {
                bool expected = map.Remove(name);
                if (expected)
                    order.RemoveAt(order.FindIndex(entry => comparer.Equals(entry, name)));

                Assert.AreEqual(expected, table.Remove(name), label);
            }
            else if (operation < 78)
            {
                TomlNode? value = map.TryGetValue(name, out TomlNode? held) && random.Next(2) == 0 ? held : TomlValue.Create(step);
                bool expected = ((ICollection<KeyValuePair<string, TomlNode?>>)map).Contains(new(name, value));

                Assert.AreEqual(expected, table.Contains(new KeyValuePair<string, TomlNode?>(name, value)), label);
                if (((ICollection<KeyValuePair<string, TomlNode?>>)map).Remove(new(name, value)))
                    order.RemoveAt(order.FindIndex(entry => comparer.Equals(entry, name)));

                Assert.AreEqual(expected, table.Remove(new KeyValuePair<string, TomlNode?>(name, value)), label);
            }
            else if (operation < 80)
            {
                map.Clear();
                order.Clear();
                table.Clear();
            }
            else
            {
                Assert.AreEqual(Outcome(() => _ = map[name]), Outcome(() => _ = table[name]), label);
                Assert.AreEqual(map.ContainsKey(name), table.ContainsKey(name), label);
                Assert.AreEqual(map.TryGetValue(name, out TomlNode? expected), table.TryGetValue(name, out TomlNode? actual), label);
                Assert.AreSame(expected, actual, label);
            }

            AssertMatchesModel(table, map, order, label);
        }
    }

    /// <summary>
    /// Asserts that a table holds the reference model's members: its count, its names in order through
    /// <see cref="TomlObject.Keys" /> and enumeration, and its values through enumeration, <see cref="TomlObject.Values" />
    /// and lookup.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="map">The model's map of names to values.</param>
    /// <param name="order">The model's names in insertion order.</param>
    /// <param name="label">The description of the step for the assertion messages.</param>
    private static void AssertMatchesModel(TomlObject table, Dictionary<string, TomlNode?> map, List<string> order, string label)
    {
        Assert.AreEqual(map.Count, table.Count, label);
        CollectionAssert.AreEqual(order, table.Keys.ToList(), label);
        CollectionAssert.AreEqual(order.Select(name => map[name]).ToList(), table.Values.ToList(), label);

        int position = 0;
        foreach (KeyValuePair<string, TomlNode?> entry in table)
        {
            Assert.AreEqual(order[position], entry.Key, label);
            Assert.AreSame(map[order[position]], entry.Value, label);
            Assert.AreSame(map[order[position]], table[order[position]], label);
            position++;
        }

        Assert.AreEqual(order.Count, position, label);
    }

    /// <summary>
    /// Runs an operation and describes its outcome: <see langword="null" /> when it completed, or the type and message
    /// of the exception it threw.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The outcome.</returns>
    private static string? Outcome(Action operation)
    {
        try
        {
            operation();
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }
}
