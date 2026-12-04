// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.FailurePath.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the path a failure recorded while serializing reports: a segment for every member, sequence element and
/// mapping value that holds the failing value, and none for a value written before it, whether that value was written
/// as one scalar by the library's converters or through a converter of the caller's.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>
    /// Verifies that a reference cycle beneath a sequence element, after scalar members and scalar elements, reports the
    /// member, the element's index and the member that closes the cycle.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCycleIsBeneathSequenceElement_ShouldReportElementIndex()
    {
        var holder = new FailurePathHolder { Name = "a", Count = 1, Tags = ["x", "y"], Items = [new CycleNode { Id = 0 }, CreateSelfCycle()] };

        Assert.AreEqual("Items[1].Next", SerializeExpectingFailure(holder, new YamlSerializerOptions()).Path);
    }

    /// <summary>
    /// Verifies that a reference cycle beneath a mapping value, after scalar values, reports the member, the value's key
    /// and the member that closes the cycle.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCycleIsBeneathMappingValue_ShouldReportValueKey()
    {
        var holder = new FailurePathHolder
        {
            Name = "a",
            Counts = new Dictionary<string, int> { ["c"] = 1 },
            Nodes = new Dictionary<string, CycleNode> { ["j"] = new CycleNode { Id = 0 }, ["k"] = CreateSelfCycle() },
        };

        Assert.AreEqual("Nodes.k.Next", SerializeExpectingFailure(holder, new YamlSerializerOptions()).Path);
    }

    /// <summary>
    /// Verifies that a reference cycle beneath a member that follows scalar members of every kind reports only the
    /// segments of the containers that hold it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCycleFollowsScalarMembers_ShouldReportOnlyContainerSegments()
    {
        var holder = new FailurePathHolder { Name = "a", Count = 2, Rating = 3, Ratio = 0.5, Hue = Color.Blue, Node = CreateSelfCycle() };

        Assert.AreEqual("Node.Next", SerializeExpectingFailure(holder, new YamlSerializerOptions()).Path);
    }

    /// <summary>
    /// Verifies that a converter of the caller's for a nullable value's type, which opens mappings past the nesting
    /// limit, has the failure report the member that holds the value.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallerConverterOfNullableValueExceedsMaxDepth_ShouldReportMemberPath()
    {
        var options = new YamlSerializerOptions { MaxDepth = 2, Converters = { new NestingPointConverter() } };
        var holder = new FailurePathHolder { Name = "a", Point = new FailurePathPoint { X = 1 } };

        Assert.AreEqual("Point", SerializeExpectingFailure(holder, options).Path);
    }

    /// <summary>
    /// Verifies that a converter of the caller's for a type the library writes as a scalar, which opens mappings past
    /// the nesting limit, has the failure report the member that holds the value.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallerConverterOfScalarTypeExceedsMaxDepth_ShouldReportMemberPath()
    {
        var options = new YamlSerializerOptions { MaxDepth = 2, Converters = { new NestingStringConverter() } };
        var holder = new FailurePathHolder { Name = "a" };

        Assert.AreEqual("Name", SerializeExpectingFailure(holder, options).Path);
    }

    /// <summary>
    /// Serializes a value whose write records a failure, and returns the exception that reports it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The exception.</returns>
    private static YamlSerializationException SerializeExpectingFailure(FailurePathHolder value, YamlSerializerOptions options) =>
        Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Serialize(value, options);
        });

    /// <summary>
    /// Creates a node whose next node is itself.
    /// </summary>
    /// <returns>The node.</returns>
    private static CycleNode CreateSelfCycle()
    {
        var node = new CycleNode { Id = 9 };
        node.Next = node;
        return node;
    }

    /// <summary>
    /// A value of the caller's type, written by <see cref="NestingPointConverter" />.
    /// </summary>
    private struct FailurePathPoint
    {
        /// <summary>
        /// Gets or sets the coordinate.
        /// </summary>
        /// <value>The coordinate.</value>
        public int X { get; set; }
    }

    /// <summary>
    /// A holder of scalar members of every kind, and of members whose values may hold a failure.
    /// </summary>
    private sealed class FailurePathHolder
    {
        /// <summary>
        /// Gets or sets a string.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets an integer.
        /// </summary>
        /// <value>The count.</value>
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets a nullable integer.
        /// </summary>
        /// <value>The rating.</value>
        public int? Rating { get; set; }

        /// <summary>
        /// Gets or sets a floating-point number.
        /// </summary>
        /// <value>The ratio.</value>
        public double Ratio { get; set; }

        /// <summary>
        /// Gets or sets an enumeration value.
        /// </summary>
        /// <value>The hue.</value>
        public Color Hue { get; set; }

        /// <summary>
        /// Gets or sets a nullable value of the caller's type.
        /// </summary>
        /// <value>The point.</value>
        public FailurePathPoint? Point { get; set; }

        /// <summary>
        /// Gets or sets a sequence of strings.
        /// </summary>
        /// <value>The tags.</value>
        public List<string>? Tags { get; set; }

        /// <summary>
        /// Gets or sets a mapping of integers.
        /// </summary>
        /// <value>The counts.</value>
        public Dictionary<string, int>? Counts { get; set; }

        /// <summary>
        /// Gets or sets a sequence of nodes.
        /// </summary>
        /// <value>The items.</value>
        public List<CycleNode>? Items { get; set; }

        /// <summary>
        /// Gets or sets a mapping of nodes.
        /// </summary>
        /// <value>The nodes.</value>
        public Dictionary<string, CycleNode>? Nodes { get; set; }

        /// <summary>
        /// Gets or sets a node.
        /// </summary>
        /// <value>The node.</value>
        public CycleNode? Node { get; set; }
    }

    /// <summary>
    /// Writes a <see cref="FailurePathPoint" /> as a mapping holding a mapping.
    /// </summary>
    private sealed class NestingPointConverter
        : YamlConverter<FailurePathPoint>
    {
        /// <inheritdoc />
        public override FailurePathPoint Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, FailurePathPoint value, YamlSerializerOptions options)
        {
            writer.WriteStartMapping();
            writer.WritePropertyName("inner");
            writer.WriteStartMapping();
            writer.WritePropertyName("x");
            writer.WriteInteger(value.X);
            writer.WriteEndMapping();
            writer.WriteEndMapping();
        }
    }

    /// <summary>
    /// Writes a string as a mapping holding a mapping.
    /// </summary>
    private sealed class NestingStringConverter
        : YamlConverter<string>
    {
        /// <inheritdoc />
        public override string Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, string value, YamlSerializerOptions options)
        {
            writer.WriteStartMapping();
            writer.WritePropertyName("inner");
            writer.WriteStartMapping();
            writer.WritePropertyName("text");
            writer.WriteString(value);
            writer.WriteEndMapping();
            writer.WriteEndMapping();
        }
    }
}
