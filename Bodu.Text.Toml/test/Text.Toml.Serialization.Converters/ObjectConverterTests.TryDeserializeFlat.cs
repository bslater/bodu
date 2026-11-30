// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverterTests.TryDeserializeFlat.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Verifies <see cref="ObjectConverter{T}.TryDeserializeFlat" />: it reads only a type every member of which a built-in
/// scalar converter reads, only once the options have read the type, only a document of key/value pairs it can
/// establish as valid, and is tried less often while its reads keep being declined.
/// </summary>
public sealed partial class ObjectConverterTests
{
    /// <summary>
    /// Verifies that options that have not read the type are not read with, and are left as they are: not read-only,
    /// and with no converter resolved.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenOptionsHaveNotReadTheType_ShouldReturnFalseAndLeaveTheOptions()
    {
        var options = new TomlSerializerOptions();

        Assert.IsFalse(ObjectConverter<Scalars>.TryDeserializeFlat("Count = 1\n"u8, options, out _));
        Assert.IsFalse(options.IsReadOnly);
        Assert.IsFalse(options.TryGetResolvedConverter(typeof(Scalars), out _));

        options.MakeReadOnly();
        Assert.IsFalse(ObjectConverter<Scalars>.TryDeserializeFlat("Count = 1\n"u8, options, out _));
        Assert.IsFalse(options.TryGetResolvedConverter(typeof(Scalars), out _));
    }

    /// <summary>
    /// Verifies that options whose converter of the type is resolved but have not yet read the type are not read with.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenConverterIsResolvedButTheTypeWasNotRead_ShouldReturnFalse()
    {
        var options = new TomlSerializerOptions();
        _ = options.GetConverter(typeof(Scalars));

        Assert.IsFalse(ObjectConverter<Scalars>.TryDeserializeFlat("Count = 1\n"u8, options, out _));
    }

    /// <summary>
    /// Verifies that options that have read the type read a document of its members, binding each.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenOptionsHaveReadTheType_ShouldReadTheDocument()
    {
        TomlSerializerOptions options = Warm<Scalars>();

        Assert.IsTrue(ObjectConverter<Scalars>.TryDeserializeFlat("Name = \"n\"\nCount = 3\nMaybe = 4\n"u8, options, out Scalars? value));
        Assert.AreEqual("n", value!.Name);
        Assert.AreEqual(3, value.Count);
        Assert.AreEqual(4, value.Maybe);
    }

    /// <summary>
    /// Verifies that a type with a member no scalar converter reads, an extension-data member, a member read by a
    /// converter of the caller's, or a converter of its own is never read.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenTheTypeHasAMemberOrConverterNoScalarConverterIs_ShouldReturnFalse()
    {
        Assert.IsFalse(ObjectConverter<WithList>.TryDeserializeFlat("Count = 1\n"u8, Warm<WithList>(), out _));
        Assert.IsFalse(ObjectConverter<WithObject>.TryDeserializeFlat("Count = 1\n"u8, Warm<WithObject>(), out _));
        Assert.IsFalse(ObjectConverter<WithAnything>.TryDeserializeFlat("Count = 1\n"u8, Warm<WithAnything>(), out _));
        Assert.IsFalse(ObjectConverter<WithExtensionData>.TryDeserializeFlat("Count = 1\n"u8, Warm<WithExtensionData>(), out _));
        Assert.IsFalse(ObjectConverter<WithCustomConverter>.TryDeserializeFlat("Count = 1\n"u8, Warm<WithCustomConverter>(), out _));
        Assert.IsFalse(ObjectConverter<ConvertedPoint>.TryDeserializeFlat("X = 1\n"u8, Warm<ConvertedPoint>(), out _));
        Assert.IsFalse(ObjectConverter<Dictionary<string, int>>.TryDeserializeFlat("x = 1\n"u8, Warm<Dictionary<string, int>>(), out _));
    }

    /// <summary>
    /// Verifies that a nullable member read through a converter of the caller's for its underlying type is not read,
    /// and one read through the built-in converter is.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenANullableMemberReadsThroughTheCallersConverter_ShouldReturnFalse()
    {
        TomlSerializerOptions custom = Warm<NullableOnly>(new TomlSerializerOptions { Converters = { new DoublingConverter() } });
        Assert.AreEqual(4, TomlSerializer.Deserialize<NullableOnly>("Maybe = 2\n", custom).Maybe);
        Assert.IsFalse(ObjectConverter<NullableOnly>.TryDeserializeFlat("Maybe = 2\n"u8, custom, out _));

        TomlSerializerOptions builtIn = Warm<NullableOnly>();
        Assert.IsTrue(ObjectConverter<NullableOnly>.TryDeserializeFlat("Maybe = 2\n"u8, builtIn, out NullableOnly? value));
        Assert.AreEqual(2, value!.Maybe);
    }

    /// <summary>
    /// Verifies that two options instances read alternately each read with their own plan: a key in other case binds
    /// under options that ignore case, and is unmapped under options that do not.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenOptionsAlternate_ShouldReadEachWithItsOwnPlan()
    {
        TomlSerializerOptions exact = Warm<Scalars>();
        TomlSerializerOptions ignoreCase = Warm<Scalars>(new TomlSerializerOptions { PropertyNameCaseInsensitive = true });
        for (int i = 0; i < 4; i++)
        {
            Assert.IsTrue(ObjectConverter<Scalars>.TryDeserializeFlat("count = 5\n"u8, exact, out Scalars? unmapped));
            Assert.AreEqual(0, unmapped!.Count);
            Assert.IsTrue(ObjectConverter<Scalars>.TryDeserializeFlat("count = 5\n"u8, ignoreCase, out Scalars? mapped));
            Assert.AreEqual(5, mapped!.Count);
        }
    }

    /// <summary>
    /// Verifies that up to eight keys no member matches are read past, and a ninth declines the read.
    /// </summary>
    /// <param name="unmappedKeys">The number of keys no member matches.</param>
    /// <param name="expected">Whether the document is read.</param>
    [TestMethod]
    [DataRow(0, true, DisplayName = "none")]
    [DataRow(1, true, DisplayName = "one")]
    [DataRow(8, true, DisplayName = "eight")]
    [DataRow(9, false, DisplayName = "nine")]
    [DataRow(20, false, DisplayName = "twenty")]
    public void TryDeserializeFlat_WhenUnmappedKeysAreEitherSideOfTheLimit_ShouldReadUpToEight(int unmappedKeys, bool expected)
    {
        var toml = new StringBuilder("Count = 1\n");
        for (int i = 0; i < unmappedKeys; i++)
            toml.Append("stray").Append(i).Append(" = ").Append(i).Append('\n');

        Assert.AreEqual(expected, ObjectConverter<Scalars>.TryDeserializeFlat(Encoding.UTF8.GetBytes(toml.ToString()), Warm<Scalars>(), out Scalars? value));
        if (expected)
            Assert.AreEqual(1, value!.Count);
    }

    /// <summary>
    /// Verifies that each kind of document the flat read cannot establish as valid and bound as the row store would
    /// bind it is declined.
    /// </summary>
    /// <param name="toml">The document.</param>
    [TestMethod]
    [DataRow("[table]\n", DisplayName = "header")]
    [DataRow("a.b = 1\n", DisplayName = "dotted key")]
    [DataRow("\"Cou\\u006et\" = 1\n", DisplayName = "key with escapes")]
    [DataRow("a = [1]\n", DisplayName = "array")]
    [DataRow("a = { b = 1 }\n", DisplayName = "inline table")]
    [DataRow("Count = 1\nCount = 2\n", DisplayName = "member read twice")]
    [DataRow("a = 1\na = 2\n", DisplayName = "unmapped key repeated")]
    [DataRow("Count = \"x\"\n", DisplayName = "value the converter refuses")]
    [DataRow("Count = 1\nbad\n", DisplayName = "lexical error")]
    public void TryDeserializeFlat_WhenDocumentCannotBeEstablished_ShouldReturnFalse(string toml)
    {
        Assert.IsFalse(ObjectConverter<Scalars>.TryDeserializeFlat(Encoding.UTF8.GetBytes(toml), Warm<Scalars>(), out _));
    }

    /// <summary>
    /// Verifies that a read declined part of the way through, after values have been read into the member buffer,
    /// leaves the buffer pool as it found it and the next read intact.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenDeclinedMidway_ShouldLeaveTheNextReadIntact()
    {
        TomlSerializerOptions options = Warm<Scalars>();
        int rented = MemberBuffer.RentedCount;

        Assert.IsFalse(ObjectConverter<Scalars>.TryDeserializeFlat("Name = \"first\"\nMaybe = 9\nCount = \"x\"\n"u8, options, out _));
        Assert.AreEqual(rented, MemberBuffer.RentedCount);

        Assert.IsTrue(ObjectConverter<Scalars>.TryDeserializeFlat("Count = 2\n"u8, options, out Scalars? value));
        Assert.IsNull(value!.Name);
        Assert.AreEqual(2, value.Count);
        Assert.IsNull(value.Maybe);
        Assert.AreEqual(rented, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that fifteen declined reads in a row leave the next call tried, that sixteen make the plan skip the
    /// next call, and that it tries again on the call after.
    /// </summary>
    /// <param name="declines">The number of declined reads in a row.</param>
    /// <param name="skipped">Whether the call after them is skipped.</param>
    [TestMethod]
    [DataRow(15, false, DisplayName = "fifteen declines")]
    [DataRow(16, true, DisplayName = "sixteen declines")]
    public void TryDeserializeFlat_WhenReadsKeepBeingDeclined_ShouldSkipACallAndThenTryAgain(int declines, bool skipped)
    {
        TomlSerializerOptions options = Warm<Scalars>();
        for (int i = 0; i < declines; i++)
            Assert.IsFalse(ObjectConverter<Scalars>.TryDeserializeFlat("[t]\n"u8, options, out _));

        Assert.AreEqual(!skipped, ObjectConverter<Scalars>.TryDeserializeFlat("Count = 1\n"u8, options, out _));
        Assert.IsTrue(ObjectConverter<Scalars>.TryDeserializeFlat("Count = 2\n"u8, options, out Scalars? value), "The call after a skip is tried.");
        Assert.AreEqual(2, value!.Count);
    }

    /// <summary>
    /// Verifies that reads on many threads at once through shared options each read their own document, each thread
    /// through its own scalar row.
    /// </summary>
    [TestMethod]
    public void TryDeserializeFlat_WhenCalledOnManyThreads_ShouldReadEachDocument()
    {
        TomlSerializerOptions options = Warm<Scalars>();
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, worker =>
        {
            for (int i = 0; i < 500; i++)
            {
                int expected = (worker * 1000) + i;
                byte[] toml = Encoding.UTF8.GetBytes($"Name = \"w{worker}\"\nCount = {expected}\n");
                if (!ObjectConverter<Scalars>.TryDeserializeFlat(toml, options, out Scalars? value) || value.Count != expected || value.Name != "w" + worker)
                    failures.Add($"{worker}/{i}");
            }
        });

        Assert.IsEmpty(failures);
    }
}
