// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlKeyIndexTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the behavior of <see cref="TomlKeyIndex" />, the hashed index through which the keys of a large table are
/// found: every child it holds is found by its table and key, a key of another table or no key at all finds nothing,
/// and the index grows and empties as its store needs.
/// </summary>
/// <remarks>
/// The index reads a child's key back from the child's row, so each test builds a source of keys and a row store whose
/// rows name them, as a parse does.
/// </remarks>
[TestClass]
public sealed partial class TomlKeyIndexTests
{
    /// <summary>
    /// A row store and source in which each row from one onward names a key, as a parse leaves them for the index.
    /// </summary>
    /// <param name="Rows">The rows, row zero standing for the document root, which no key names.</param>
    /// <param name="Source">The keys' bytes, end to end.</param>
    /// <param name="Keys">The key each row names, indexed by row, with an empty key for row zero.</param>
    private sealed record KeyStore(TomlReaderRow[] Rows, byte[] Source, string[] Keys);

    /// <summary>
    /// Builds a row store whose rows from one onward name the supplied keys, in order.
    /// </summary>
    /// <param name="keys">The keys the rows name.</param>
    /// <returns>The store.</returns>
    private static KeyStore Store(params string[] keys)
    {
        var rows = new TomlReaderRow[keys.Length + 1];
        var source = new List<byte>();
        for (int i = 0; i < keys.Length; i++)
        {
            byte[] key = Encoding.UTF8.GetBytes(keys[i]);
            rows[i + 1] = new TomlReaderRow { KeyStart = source.Count, KeyLength = TomlReaderRow.PackKeyLength(key.Length, escaped: false) };
            source.AddRange(key);
        }

        return new KeyStore(rows, [.. source], ["", .. keys]);
    }

    /// <summary>
    /// Creates distinct keys, each ending in its zero-padded index.
    /// </summary>
    /// <param name="count">The number of keys.</param>
    /// <returns>The keys.</returns>
    private static string[] DistinctKeys(int count)
    {
        string[] keys = new string[count];
        for (int i = 0; i < count; i++)
            keys[i] = "key" + i.ToString("D5", CultureInfo.InvariantCulture);

        return keys;
    }

    /// <summary>
    /// Adds the child each row from one onward stands for to the index, under the table it is given.
    /// </summary>
    /// <param name="index">The index to add to.</param>
    /// <param name="store">The store whose rows to add.</param>
    /// <param name="table">The table that holds the row at a position.</param>
    private static void AddAll(ref TomlKeyIndex index, KeyStore store, Func<int, int> table)
    {
        for (int row = 1; row < store.Rows.Length; row++)
        {
            ReadOnlySpan<byte> key = store.Rows[row].GetKey(store.Source, default);
            index.Add(table(row), row, TomlKeyIndex.Hash(table(row), key));
        }
    }

    /// <summary>
    /// Finds the child that a key names in a table through the index.
    /// </summary>
    /// <param name="index">The index to search.</param>
    /// <param name="store">The store the index covers.</param>
    /// <param name="table">The table to search.</param>
    /// <param name="key">The key to find.</param>
    /// <returns>The row of the child, or <c>-1</c>.</returns>
    private static int Find(in TomlKeyIndex index, KeyStore store, int table, string key)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(key);
        return index.Find(table, bytes, TomlKeyIndex.Hash(table, bytes), store.Rows, store.Source, default);
    }
}
