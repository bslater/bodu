// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.DictionaryKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies how a dictionary's keys are written and checked for a key repeated in its table: dictionaries whose keys
/// cannot share a text, of every key kind and either side of the number of keys from which a table keeps its keys in a
/// set, dictionaries whose comparer lets two keys share a text, and keys a converter of the caller's writes into the
/// dictionary's table beside the dictionary's own, before or after a key they repeat.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>The digest of the documents of the dictionaries whose keys cannot share a text.</summary>
    private const string DictionaryKeyPinnedDigest = "93B6181CD07823BC7D2C1A042BDE2551";

    /// <summary>
    /// Verifies that dictionaries of every key kind, under every framework comparer, with fewer and more keys than a
    /// table keeps in a set, are written as they always have been.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryKeysCannotShareAText_ShouldWriteThePinnedText()
    {
        var text = new StringBuilder();
        foreach (int count in (int[])[0, 1, 2, 15, 16, 17, 40])
        {
            foreach (IEqualityComparer<string>? comparer in (IEqualityComparer<string>?[])[null, StringComparer.Ordinal, StringComparer.OrdinalIgnoreCase, StringComparer.InvariantCulture, StringComparer.InvariantCultureIgnoreCase])
            {
                var strings = new Dictionary<string, int>(comparer);
                for (int i = 0; i < count; i++)
                    strings["key" + i.ToString(CultureInfo.InvariantCulture)] = i;

                text.Append(TomlSerializer.Serialize(new DictionaryKeyHolder { Strings = strings })).Append('|');
            }

            var integers = new Dictionary<long, int>();
            var guids = new Dictionary<Guid, int>();
            var chars = new Dictionary<char, int>();
            for (int i = 0; i < count; i++)
            {
                integers[(i * 7919L) - 50] = i;
                guids[new Guid(i, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10)] = i;
                chars[(char)('a' + i)] = i;
            }

            var booleans = new Dictionary<bool, int>();
            for (int i = 0; i < Math.Min(count, 2); i++)
                booleans[i == 0] = i;

            text.Append(TomlSerializer.Serialize(new DictionaryKeyHolder { Integers = integers, Guids = guids, Chars = chars, Booleans = booleans })).Append('|');
        }

        Assert.AreEqual(DictionaryKeyPinnedDigest, Digest(text.ToString()));
    }

    /// <summary>
    /// Verifies that a dictionary whose comparer lets two of its keys share a text reports the repeated key as it
    /// always has.
    /// </summary>
    /// <param name="count">The number of keys before the repeated one.</param>
    /// <param name="expected">The exception the write throws, as <see cref="Describe" /> describes it.</param>
    [TestMethod]
    [DataRow(1, "InvalidOperationException: The key 'key0' has already been written to the current table.")]
    [DataRow(15, "InvalidOperationException: The key 'key0' has already been written to the current table.")]
    [DataRow(16, "InvalidOperationException: The key 'key0' has already been written to the current table.")]
    [DataRow(30, "InvalidOperationException: The key 'key0' has already been written to the current table.")]
    public void Serialize_WhenDictionaryKeysShareATextUnderItsComparer_ShouldThrowThePinnedException(int count, string expected)
    {
        var strings = new Dictionary<string, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < count; i++)
            strings["key" + i.ToString(CultureInfo.InvariantCulture)] = i;

        strings[new string("key0".AsSpan())] = -1;

        Assert.AreEqual(expected, Describe(() => TomlSerializer.Serialize(new DictionaryKeyHolder { Strings = strings })));
    }

    /// <summary>
    /// Verifies that keys a converter of the caller's writes into a dictionary's table, beside the dictionary's own,
    /// are checked against the dictionary's keys and the dictionary's keys against them, before and after the key they
    /// repeat, either side of the number of keys from which a table keeps its keys in a set.
    /// </summary>
    /// <param name="count">The number of keys in the dictionary.</param>
    /// <param name="extra">The key the converter writes after the dictionary's first value.</param>
    /// <param name="expected">The text written or the exception thrown, as <see cref="Describe" /> describes it.</param>
    [TestMethod]
    [DataRow(3, "key0", "InvalidOperationException: The key 'key0' has already been written to the current table.")]
    [DataRow(3, "key2", "InvalidOperationException: The key 'key2' has already been written to the current table.")]
    [DataRow(3, "other", "[Values]\nkey0 = 0\nother = 0\nkey1 = 1\nkey2 = 2\n")]
    [DataRow(20, "key0", "InvalidOperationException: The key 'key0' has already been written to the current table.")]
    [DataRow(20, "key17", "InvalidOperationException: The key 'key17' has already been written to the current table.")]
    [DataRow(20, "other", "[Values]\nkey0 = 0\nother = 0\nkey1 = 1\nkey2 = 2\nkey3 = 3\nkey4 = 4\nkey5 = 5\nkey6 = 6\nkey7 = 7\nkey8 = 8\nkey9 = 9\nkey10 = 10\nkey11 = 11\nkey12 = 12\nkey13 = 13\nkey14 = 14\nkey15 = 15\nkey16 = 16\nkey17 = 17\nkey18 = 18\nkey19 = 19\n")]
    public void Serialize_WhenACallerConverterWritesBesideTheDictionarysKeys_ShouldCheckEveryKeyAsItAlwaysHas(int count, string extra, string expected)
    {
        var values = new Dictionary<string, ExtraKeyValue>();
        for (int i = 0; i < count; i++)
            values["key" + i.ToString(CultureInfo.InvariantCulture)] = new ExtraKeyValue(i == 0 ? extra : null, i);

        var options = new TomlSerializerOptions { Converters = { new ExtraKeyConverter() } };

        Assert.AreEqual(expected, Describe(() => TomlSerializer.Serialize(new ExtraKeyHolder { Values = values }, options)));
    }

    /// <summary>
    /// Serializes a value, and describes the text written or the exception thrown.
    /// </summary>
    /// <param name="serialize">The serialization.</param>
    /// <returns>The text, or the exception's type, message and path.</returns>
    private static string Describe(Func<string> serialize)
    {
        try
        {
            return serialize();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return exception.GetType().Name + ": " + exception.Message + (exception is TomlSerializationException serialization ? " at " + serialization.Path : string.Empty);
        }
    }

    /// <summary>
    /// Digests a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The first 32 hexadecimal digits of the SHA-256 digest of the text's UTF-8 bytes.</returns>
    private static string Digest(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];

    /// <summary>
    /// A holder of dictionaries of every key kind.
    /// </summary>
    private sealed class DictionaryKeyHolder
    {
        /// <summary>Gets or sets a dictionary keyed by strings.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, int>? Strings { get; set; }

        /// <summary>Gets or sets a dictionary keyed by integers.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<long, int>? Integers { get; set; }

        /// <summary>Gets or sets a dictionary keyed by identifiers.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<Guid, int>? Guids { get; set; }

        /// <summary>Gets or sets a dictionary keyed by characters.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<char, int>? Chars { get; set; }

        /// <summary>Gets or sets a dictionary keyed by Booleans.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<bool, int>? Booleans { get; set; }
    }

    /// <summary>
    /// A holder of a dictionary whose values a converter of the caller's writes.
    /// </summary>
    private sealed class ExtraKeyHolder
    {
        /// <summary>Gets or sets the dictionary.</summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, ExtraKeyValue>? Values { get; set; }
    }

    /// <summary>
    /// A value whose converter writes its number and, when it has one, another key and value into the table holding it.
    /// </summary>
    /// <param name="Extra">The key written after the value, or <see langword="null" />.</param>
    /// <param name="Number">The number written.</param>
    private sealed record ExtraKeyValue(string? Extra, int Number);

    /// <summary>
    /// Writes an <see cref="ExtraKeyValue" /> as its number, then, when it has one, its extra key with the value zero,
    /// into the table that holds the value.
    /// </summary>
    private sealed class ExtraKeyConverter
        : TomlConverter<ExtraKeyValue>
    {
        /// <inheritdoc />
        public override ExtraKeyValue Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, ExtraKeyValue value, TomlSerializerOptions options)
        {
            writer.WriteInteger(value.Number);
            if (value.Extra is null)
                return;

            writer.WritePropertyName(value.Extra);
            writer.WriteInteger(0);
        }
    }
}
