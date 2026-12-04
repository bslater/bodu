// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.WriteFailurePaths.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the path a write failure reports: the member names, dictionary keys and array indexes from the document
/// root to the value where a reference cycle closed or the depth limit was reached, whatever was written before it, and
/// whatever a converter of the caller's wrote around it.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that a cycle that closes after sections, arrays of tables and dictionaries have been written in full is
    /// reported at the path where it closes, with none of the members written before it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenACycleClosesAfterEarlierMembersWereWritten_ShouldReportOnlyItsOwnPath()
    {
        var root = new PathNode
        {
            First = new PathNode { S = "first", Items = [new PathNode { S = "a" }, new PathNode { Map = new Dictionary<string, PathNode> { ["x"] = new PathNode() } }] },
            Items = [new PathNode { S = "item" }],
            Map = new Dictionary<string, PathNode> { ["done"] = new PathNode { S = "done" }, ["m"] = new PathNode() },
        };
        root.Map["m"].First = root;

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });

        Assert.AreEqual("Map.m.First", ex.Path);
    }

    /// <summary>
    /// Verifies that the depth limit reached through an array element and a dictionary entry is reported at the path
    /// of the value that would have opened past it, with the index in brackets and the key as written.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenTheDepthLimitIsReachedThroughArraysAndDictionaries_ShouldReportTheIndexedPath()
    {
        var root = new PathNode
        {
            Items =
            [
                new PathNode { S = "zero" },
                new PathNode { Map = new Dictionary<string, PathNode> { ["a"] = new PathNode { S = "a" }, ["key two"] = new PathNode { S = "deep" } } },
            ],
        };

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root, new TomlSerializerOptions { MaxDepth = 4 });
        });

        Assert.AreEqual("Items[1].Map.a", ex.Path);
    }

    /// <summary>
    /// Verifies that a cycle that closes in an array element past the ninth is reported with the element's index in
    /// full.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenACycleClosesInALaterArrayElement_ShouldReportItsFullIndex()
    {
        var root = new PathNode { Items = [.. Enumerable.Range(0, 12).Select(i => new PathNode { S = "item" + i })] };
        root.Items[11].First = root;

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });

        Assert.AreEqual("Items[11].First", ex.Path);
    }

    /// <summary>
    /// Verifies that a cycle that closes under an empty dictionary key joins the empty segment as the path's join rules
    /// do: between dots when a segment follows it, and as nothing when it is the last.
    /// </summary>
    /// <param name="atTheEntry">Whether the cycle closes at the entry's value itself rather than in a member of it.</param>
    /// <param name="expected">The expected path.</param>
    [TestMethod]
    [DataRow(false, "Map..First")]
    [DataRow(true, "Map")]
    public void Serialize_WhenACycleClosesUnderAnEmptyKey_ShouldJoinTheEmptySegment(bool atTheEntry, string expected)
    {
        var root = new PathNode { Map = new Dictionary<string, PathNode> { [string.Empty] = new PathNode() } };
        if (atTheEntry)
            root.Map[string.Empty] = root;
        else
            root.Map[string.Empty].First = root;

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });

        Assert.AreEqual(expected, ex.Path);
    }

    /// <summary>
    /// Verifies that a cycle that closes inside an array nested in another array joins the two indexes without a dot.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenACycleClosesInANestedArray_ShouldJoinTheIndexes()
    {
        var root = new PathNode { S = "root" };
        root.Mixed = ["text", new List<object> { 1L, root }];

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });

        Assert.AreEqual("Mixed[1][1]", ex.Path);
    }

    /// <summary>
    /// Verifies that a cycle that closes inside a value a converter of the caller's hands to the converter the options
    /// resolve is reported at the path of the members written inside it, after the member that holds the value, with
    /// nothing for the caller's converter itself.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenACycleClosesInsideAValueAConverterOfTheCallersDelegates_ShouldReportThePathThroughIt()
    {
        var inner = new PathNode { S = "inner", First = new PathNode { S = "child" } };
        inner.First.First = inner;
        var root = new PathNode { S = "root", Wrapped = new PathWrapper { Inner = inner } };

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });

        Assert.AreEqual("Wrapped.First.First", ex.Path);
    }

    /// <summary>
    /// Verifies that a converter of the caller's that goes on writing around a value whose write recorded a cycle, and
    /// closes a table the failed value left open with a key pending, gets the writer's
    /// <see cref="InvalidOperationException" />, which the write throws in place of the cycle.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAConverterOfTheCallersWritesAroundAValueThatFailed_ShouldThrowTheWritersException()
    {
        var inner = new PathNode { S = "inner", First = new PathNode { S = "child" } };
        inner.First.First = inner;
        var root = new PathNode { S = "root", Wrapped = new PathWrapper { Inner = inner, InTable = true } };

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });
    }

    /// <summary>
    /// Verifies that a write that fails with a cycle, after one on the same thread threw from a getter midway and one
    /// failed at another path, reports its own path, whichever kind of failure came before it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAWriteFailsAfterOthersFailed_ShouldReportItsOwnPath()
    {
        var thrower = new PathNode { First = new PathNode { Mixed = [new PathNode { S = "x" }, new ExplodingValue()] } };
        var deep = new PathNode { Items = [new PathNode { Map = new Dictionary<string, PathNode> { ["k"] = new PathNode { S = "k" } } }] };
        var root = new PathNode { Map = new Dictionary<string, PathNode> { ["m"] = new PathNode() } };
        root.Map["m"].First = root;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = TomlSerializer.Serialize(thrower);
        });

        TomlSerializationException depth = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(deep, new TomlSerializerOptions { MaxDepth = 4 });
        });

        TomlSerializationException cycle = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Serialize(root);
        });

        Assert.AreEqual("Items[0].Map.k", depth.Path);
        Assert.AreEqual("Map.m.First", cycle.Path);
    }

    /// <summary>
    /// A node with every kind of member a path passes through: a sub-table, an array of tables, a dictionary of tables,
    /// an array of runtime-typed values, and a value a converter of the caller's writes.
    /// </summary>
    private sealed class PathNode
    {
        /// <summary>
        /// Gets or sets a string.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? S { get; set; }

        /// <summary>
        /// Gets or sets a sub-table.
        /// </summary>
        /// <value>The sub-table, or <see langword="null" />.</value>
        public PathNode? First { get; set; }

        /// <summary>
        /// Gets or sets an array of tables.
        /// </summary>
        /// <value>The nodes, or <see langword="null" />.</value>
        public List<PathNode>? Items { get; set; }

        /// <summary>
        /// Gets or sets a dictionary of sub-tables.
        /// </summary>
        /// <value>The nodes by key, or <see langword="null" />.</value>
        public Dictionary<string, PathNode>? Map { get; set; }

        /// <summary>
        /// Gets or sets an array of runtime-typed values.
        /// </summary>
        /// <value>The values, or <see langword="null" />.</value>
        public List<object>? Mixed { get; set; }

        /// <summary>
        /// Gets or sets a value written by a converter of the caller's.
        /// </summary>
        /// <value>The value, or <see langword="null" />.</value>
        public PathWrapper? Wrapped { get; set; }
    }

    /// <summary>
    /// A value written by <see cref="PathWrapperConverter" />.
    /// </summary>
    [Converter(typeof(PathWrapperConverter))]
    private sealed class PathWrapper
    {
        /// <summary>
        /// Gets or sets the node the value is written as.
        /// </summary>
        /// <value>The node, or <see langword="null" />.</value>
        public PathNode? Inner { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the node is written inside a table of the converter's, under the key
        /// <c>inner</c>, rather than as the value itself.
        /// </summary>
        /// <value><see langword="true" /> to write the node inside a table.</value>
        public bool InTable { get; set; }
    }

    /// <summary>
    /// Writes a <see cref="PathWrapper" /> as its node, or as a table holding its node under the key <c>inner</c>,
    /// writing the node through the converter the options resolve for it.
    /// </summary>
    private sealed class PathWrapperConverter
        : TomlConverter<PathWrapper>
    {
        /// <inheritdoc />
        public override PathWrapper Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, PathWrapper value, TomlSerializerOptions options)
        {
            var nodes = (TomlConverter<PathNode>)options.GetConverter(typeof(PathNode));
            if (!value.InTable)
            {
                nodes.Write(writer, value.Inner!, options);
                return;
            }

            writer.WriteStartTable();
            writer.WritePropertyName("inner");
            nodes.Write(writer, value.Inner!, options);
            writer.WriteEndTable();
        }
    }
}
