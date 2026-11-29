// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlReaderRowTests.GetKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlReaderRow.GetKey(ReadOnlySpan{byte}, ReadOnlySpan{byte})" /> and the packing of a key's span
/// it reads.
/// </summary>
public sealed partial class TomlReaderRowTests
{
    /// <summary>
    /// Verifies that a key without escapes is read from the source at its offset, whatever the store of escaped keys
    /// holds.
    /// </summary>
    [TestMethod]
    public void GetKey_WhenKeyIsNotEscaped_ShouldReadTheSource()
    {
        var row = new TomlReaderRow { KeyStart = 2, KeyLength = TomlReaderRow.PackKeyLength(4, escaped: false) };

        ReadOnlySpan<byte> key = row.GetKey("a.name = 1"u8, "zzzzzz"u8);

        Assert.IsTrue(key.SequenceEqual("name"u8));
        Assert.AreEqual(4, row.KeyByteCount);
        Assert.IsFalse(row.KeyIsEscaped);
    }

    /// <summary>
    /// Verifies that a key spelled with escapes is read from the store of escaped keys at its offset, whatever the
    /// source holds there.
    /// </summary>
    [TestMethod]
    public void GetKey_WhenKeyIsEscaped_ShouldReadTheStoreOfEscapedKeys()
    {
        var row = new TomlReaderRow { KeyStart = 3, KeyLength = TomlReaderRow.PackKeyLength(2, escaped: true) };

        ReadOnlySpan<byte> key = row.GetKey("abcdefgh"u8, "xyzé!"u8);

        Assert.IsTrue(key.SequenceEqual("é"u8));
        Assert.AreEqual(2, row.KeyByteCount);
        Assert.IsTrue(row.KeyIsEscaped);
    }

    /// <summary>
    /// Verifies that an empty key reads as an empty span from either store.
    /// </summary>
    /// <param name="escaped">Whether the key lies in the store of escaped keys.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GetKey_WhenKeyIsEmpty_ShouldReadAnEmptySpan(bool escaped)
    {
        var row = new TomlReaderRow { KeyStart = 1, KeyLength = TomlReaderRow.PackKeyLength(0, escaped) };

        ReadOnlySpan<byte> key = row.GetKey("ab"u8, "cd"u8);

        Assert.AreEqual(0, key.Length);
        Assert.AreEqual(0, row.KeyByteCount);
        Assert.AreEqual(escaped, row.KeyIsEscaped);
    }

    /// <summary>
    /// Verifies that the packed length of a key keeps its byte count at the largest a key can have, below 2^31.
    /// </summary>
    /// <param name="escaped">Whether the key lies in the store of escaped keys.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PackKeyLength_WhenByteCountIsTheLargest_ShouldKeepIt(bool escaped)
    {
        var row = new TomlReaderRow { KeyLength = TomlReaderRow.PackKeyLength(int.MaxValue, escaped) };

        Assert.AreEqual(int.MaxValue, row.KeyByteCount);
        Assert.AreEqual(escaped, row.KeyIsEscaped);
    }
}
