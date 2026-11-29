// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.Rent.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentBuilder.Rent" /> and <see cref="TomlDocumentBuilder.Return" />, through which a
/// thread reuses one builder for its parses.
/// </summary>
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// Verifies that the builder a thread returned is the one it rents next.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTheThreadReturnedABuilder_ShouldReuseIt()
    {
        TomlDocumentBuilder first = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        first.Return();

        TomlDocumentBuilder second = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        second.Return();

        Assert.AreSame(first, second);
    }

    /// <summary>
    /// Verifies that a parse that starts while the thread holds its builder, as one a converter starts within a read
    /// does, rents a builder of its own, and that both build independent stores.
    /// </summary>
    [TestMethod]
    public void Rent_WhileTheThreadHoldsItsBuilder_ShouldCreateAnother()
    {
        TomlDocumentBuilder outer = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        outer.Build("a = 1\nb = 2\n"u8, decodeKeys: true, recordKeyOffsets: false);

        TomlDocumentBuilder inner = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        inner.Build("c = 3\n"u8, decodeKeys: true, recordKeyOffsets: false);

        Assert.AreNotSame(outer, inner);
        Assert.AreEqual(2, inner.RowCount);
        Assert.AreEqual("c", inner.KeyStrings![1]);
        inner.Return();

        Assert.AreEqual(3, outer.RowCount);
        Assert.AreEqual("a", outer.KeyStrings![1]);
        Assert.AreEqual("b", outer.KeyStrings![2]);
        outer.Return();
    }

    /// <summary>
    /// Verifies that threads renting and returning builders at once each hold a builder no other thread holds, since a
    /// thread reuses only the builder it returned itself.
    /// </summary>
    [TestMethod]
    public void Rent_WhenManyThreadsRentAtOnce_ShouldGiveEachThreadItsOwnBuilder()
    {
        const int Threads = 8;
        var holders = new System.Collections.Concurrent.ConcurrentDictionary<TomlDocumentBuilder, int>(ReferenceEqualityComparer.Instance);
        int shared = 0;
        using var start = new Barrier(Threads);

        Thread[] threads = Enumerable.Range(0, Threads).Select(t => new Thread(() =>
        {
            start.SignalAndWait();
            for (int i = 0; i < 50_000; i++)
            {
                TomlDocumentBuilder builder = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
                if (!holders.TryAdd(builder, t))
                {
                    Interlocked.Increment(ref shared);
                    continue;
                }

                _ = holders.TryRemove(builder, out _);
                builder.Return();
            }
        })).ToArray();

        foreach (Thread thread in threads)
            thread.Start();

        foreach (Thread thread in threads)
            thread.Join();

        Assert.AreEqual(0, shared, "A builder was held by two threads at once.");
    }

    /// <summary>
    /// Verifies that a reused builder enforces the specification version and depth it was rented with, not those of its
    /// earlier parse.
    /// </summary>
    [TestMethod]
    public void Rent_WhenReusedWithOtherOptions_ShouldEnforceTheNewOptions()
    {
        byte[] escape = Encoding.UTF8.GetBytes("s = \"\\e\"\n");
        TomlDocumentBuilder builder = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_1, TomlLimits.AbsoluteMaxDepth);
        builder.Build(escape, decodeKeys: false, recordKeyOffsets: false);
        builder.Return();

        TomlDocumentBuilder strict = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, 2);
        TomlFormatException escapeError = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            strict.Build(escape, decodeKeys: false, recordKeyOffsets: false);
        });
        TomlFormatException depthError = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            strict.Build("a = [[[1]]]\n"u8, decodeKeys: false, recordKeyOffsets: false);
        });
        strict.Return();

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlInvalidEscape, escapeError.Message);
        Assert.IsTrue(depthError.Message.Contains('2', StringComparison.Ordinal), depthError.Message);
    }

    /// <summary>
    /// Verifies that a builder whose path stack grew past the size a builder keeps, through a key of more segments than
    /// any document can nest, drops it on return and parses the next document as usual.
    /// </summary>
    [TestMethod]
    public void Return_WhenThePathStackOutgrewWhatABuilderKeeps_ShouldParseTheNextDocument()
    {
        string key = string.Join('.', Enumerable.Repeat("k", 2_000));
        TomlDocumentBuilder builder = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            builder.Build(Encoding.UTF8.GetBytes(key + " = 1\n"), decodeKeys: true, recordKeyOffsets: false);
        });
        builder.Return();

        TomlDocumentBuilder next = TomlDocumentBuilder.Rent(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        next.Build("a.b.c = 1\n"u8, decodeKeys: true, recordKeyOffsets: false);

        Assert.AreSame(builder, next);
        Assert.AreEqual(4, next.RowCount);
        Assert.AreEqual("c", next.KeyStrings![1]);
        next.Return();
    }
}
