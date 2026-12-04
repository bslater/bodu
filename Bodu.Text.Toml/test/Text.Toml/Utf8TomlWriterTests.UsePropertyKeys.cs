// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.UsePropertyKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="Utf8TomlWriter.UsePropertyKeys" /> lets a rendering writer write the keys an object
/// converter hands it from their encoding, while it still rejects a duplicate and an unpaired surrogate as a writer
/// that checks every key does.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// The 70 keys the threshold tests hand a table: more than the 16 at which a table keeps a key set, and more than
    /// the 64 the writer records as bits.
    /// </summary>
    private static readonly TomlPropertyKeys s_wideKeys =
        new([.. Enumerable.Range(0, 70).Select(i => "k" + i.ToString(CultureInfo.InvariantCulture))]);

    /// <summary>
    /// Verifies that keys taken from the table's keys, bare, quoted and non-ASCII among them, are written as a
    /// buffering writer writes them.
    /// </summary>
    [TestMethod]
    public void UsePropertyKeys_WhenEveryKeyComesFromTheTable_ShouldWriteWhatTheBufferedWriterWrites()
    {
        var keys = new TomlPropertyKeys(["plain", "with space", "é", "q\"uote", "\U0001F600", string.Empty, "k-1"]);
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.UsePropertyKeys(keys);
            for (int i = 0; i < keys.Names.Length; i++)
                w.WriteInteger(keys.Names[i], i);

            w.WriteEndTable();
        };

        string expected = WriteDocument((ref Utf8TomlWriter w) => build(ref w));

        Assert.AreEqual("plain = 0\n\"with space\" = 1\n\"é\" = 2\n\"q\\\"uote\" = 3\n\"\U0001F600\" = 4\n\"\" = 5\nk-1 = 6\n", expected);
        Assert.AreEqual(expected, WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that a key written twice from the table's keys throws <see cref="InvalidOperationException" /> with the
    /// buffered writer's message, since only the first is taken from them.
    /// </summary>
    [TestMethod]
    public void UsePropertyKeys_WhenATableKeyIsWrittenTwice_ShouldThrowInvalidOperationException()
    {
        var keys = new TomlPropertyKeys(["a", "b"]);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = WriteRenderedDocument((ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.UsePropertyKeys(keys);
                w.WriteInteger(keys.Names[0], 1);
                w.WritePropertyName(keys.Names[0]);
            });
        });

        Assert.AreEqual(DuplicateKeyMessage("a"), ex.Message);
    }

    /// <summary>
    /// Verifies that a key whose text repeats one taken from the table's keys, held in another instance, is rejected as
    /// a duplicate in either order.
    /// </summary>
    /// <param name="tableKeyFirst">Whether the key from the table's keys is written first.</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UsePropertyKeys_WhenAnotherInstanceRepeatsATableKey_ShouldThrowInvalidOperationException(bool tableKeyFirst)
    {
        var keys = new TomlPropertyKeys(["a", "b"]);
        string copy = new(keys.Names[1]);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = WriteRenderedDocument((ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.UsePropertyKeys(keys);
                w.WriteInteger(tableKeyFirst ? keys.Names[1] : copy, 1);
                w.WriteInteger(tableKeyFirst ? copy : keys.Names[1], 2);
            });
        });

        Assert.AreEqual(DuplicateKeyMessage("b"), ex.Message);
    }

    /// <summary>
    /// Verifies that keys written out of the table's order, as when members are omitted, are all written and give the
    /// buffered writer's document.
    /// </summary>
    [TestMethod]
    public void UsePropertyKeys_WhenKeysAreWrittenOutOfOrder_ShouldWriteWhatTheBufferedWriterWrites()
    {
        var keys = new TomlPropertyKeys(["a", "b", "c", "d"]);
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.UsePropertyKeys(keys);
            w.WriteInteger(keys.Names[2], 1);
            w.WriteInteger(keys.Names[0], 2);
            w.WriteInteger(keys.Names[3], 3);
            w.WriteInteger(keys.Names[1], 4);
            w.WriteEndTable();
        };

        string expected = WriteDocument((ref Utf8TomlWriter w) => build(ref w));

        Assert.AreEqual("c = 1\na = 2\nd = 3\nb = 4\n", expected);
        Assert.AreEqual(expected, WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that a table key holding an unpaired surrogate, which has no encoding, is rejected with the buffered
    /// writer's <see cref="ArgumentException" />.
    /// </summary>
    [TestMethod]
    public void UsePropertyKeys_WhenATableKeyHoldsAnUnpairedSurrogate_ShouldThrowArgumentException()
    {
        var keys = new TomlPropertyKeys(["ok", "bad\ud800"]);

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = WriteRenderedDocument((ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.UsePropertyKeys(keys);
                w.WriteInteger(keys.Names[0], 1);
                w.WritePropertyName(keys.Names[1]);
            });
        });

        Assert.AreEqual("name", ex.ParamName);
        Assert.IsNull(keys.Encoded[1]);
    }

    /// <summary>
    /// Verifies that, for tables holding as many keys from their keys as either side of the key-set threshold and of
    /// the 64 keys recorded as bits, a key from elsewhere that repeats any of them is rejected, and one that repeats
    /// none is written, as the buffered writer does.
    /// </summary>
    /// <param name="count">The number of keys written from the table's keys first.</param>
    [TestMethod]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(70)]
    public void UsePropertyKeys_WhenTheTableHoldsKeysEitherSideOfTheThresholds_ShouldRejectEveryDuplicate(int count)
    {
        for (int repeated = 0; repeated < count; repeated++)
        {
            string duplicate = new(s_wideKeys.Names[repeated]);
            InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                _ = WriteRenderedDocument((ref Utf8TomlWriter w) =>
                {
                    WriteWideTableKeys(ref w, count);
                    w.WritePropertyName(duplicate);
                });
            });

            Assert.AreEqual(DuplicateKeyMessage(duplicate), ex.Message);
        }

        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            WriteWideTableKeys(ref w, count);
            w.WriteInteger("other", -1);

            // A key from the table after one from elsewhere is checked against all of them.
            if (count < s_wideKeys.Names.Length)
                w.WriteInteger(s_wideKeys.Names[count], count);

            w.WriteEndTable();
        };

        Assert.AreEqual(WriteDocument((ref Utf8TomlWriter w) => build(ref w)), WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that keys handed to a table that already holds a key are not taken as its keys, so a repeat of the key
    /// already written is still rejected.
    /// </summary>
    [TestMethod]
    public void UsePropertyKeys_WhenTheTableAlreadyHoldsAKey_ShouldStillRejectADuplicate()
    {
        var keys = new TomlPropertyKeys(["a", "b"]);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = WriteRenderedDocument((ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("b", 0);
                w.UsePropertyKeys(keys);
                w.WriteInteger(keys.Names[0], 1);
                w.WritePropertyName(keys.Names[1]);
            });
        });

        Assert.AreEqual(DuplicateKeyMessage("b"), ex.Message);
    }

    /// <summary>
    /// Verifies that a writer that buffers its document ignores the keys, writing the document it writes without them.
    /// </summary>
    [TestMethod]
    public void UsePropertyKeys_WhenTheWriterBuffers_ShouldChangeNothing()
    {
        var keys = new TomlPropertyKeys(["a", "b"]);

        string written = WriteDocument((ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.UsePropertyKeys(keys);
            w.WriteInteger(keys.Names[1], 1);
            w.WriteInteger(keys.Names[0], 2);
            w.WriteEndTable();
        });

        Assert.AreEqual("b = 1\na = 2\n", written);
    }

    /// <summary>
    /// Opens a root table, hands it the 70 wide keys and writes the first <paramref name="count" /> of them.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="count">The number of keys to write.</param>
    private static void WriteWideTableKeys(ref Utf8TomlWriter writer, int count)
    {
        writer.WriteStartTable();
        writer.UsePropertyKeys(s_wideKeys);
        for (int i = 0; i < count; i++)
            writer.WriteInteger(s_wideKeys.Names[i], i);
    }

    /// <summary>
    /// Formats the message the writer gives a key written twice to a table.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The message.</returns>
    private static string DuplicateKeyMessage(string key) =>
        string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterDuplicateKey, key);
}
