// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlStyleAttributeTests.Inline.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Nodes;

namespace Bodu.Text.Toml.Serialization;

public sealed partial class TomlStyleAttributeTests
{
    /// <summary>
    /// Verifies that an object, a dictionary and a list of objects are written on the line of their key when their member
    /// asks for it, before the sections of the members that do not, and that an empty one and a scalar are as they were.
    /// </summary>
    [TestMethod]
    public void Inline_WhenMemberHoldsTables_ShouldWriteThemOnOneLine() =>
        AssertWrites(
            """
            Limits = { Cpu = 4, Name = "a" }
            Map = { "k 1" = 1, k2 = 2 }
            Empty = {}
            Rows = [{ Cpu = 1 }, { Cpu = 2, Name = "b" }]
            Deep = { x = { Cpu = 5 } }
            NoRows = []
            Scalar = 7

            [Section]
            Cpu = 3

            """,
            new Tables
            {
                Limits = new() { Cpu = 4, Name = "a" },
                Section = new() { Cpu = 3 },
                Map = new() { ["k 1"] = 1, ["k2"] = 2 },
                Rows = [new() { Cpu = 1 }, new() { Cpu = 2, Name = "b" }],
                Deep = new() { ["x"] = new() { Cpu = 5 } },
                Scalar = 7,
            });

    /// <summary>
    /// Verifies that a member's style applies to everything in it, and that a member of its own with another style keeps
    /// that one.
    /// </summary>
    [TestMethod]
    public void Inline_WhenStylesAreNested_ShouldKeepTheInnermostOfEachKind() =>
        AssertWrites(
            """
            Outer = { Octal = 0o10, Hexadecimal = 0x10, Text = '\', Inner = { Cpu = 0x9, Name = 'n' } }

            """,
            new Nested
            {
                Outer = new() { Octal = 8, Hexadecimal = 16, Text = "\\", Inner = new() { Cpu = 9, Name = "n" } },
            });

    /// <summary>
    /// Verifies that a member of an element of an array of tables is written in its style in every element.
    /// </summary>
    [TestMethod]
    public void Inline_WhenMemberIsInAnArrayOfTables_ShouldWriteEachOnOneLine() =>
        AssertWrites(
            """
            [[Items]]
            Limits = { Cpu = 0x1 }

            [[Items]]
            Limits = { Cpu = 0xFF, Name = "z" }

            """,
            new Catalog { Items = [new() { Limits = new() { Cpu = 1 } }, new() { Limits = new() { Cpu = 255, Name = "z" } }] });

    /// <summary>
    /// Verifies that a field takes a style, as a property does.
    /// </summary>
    [TestMethod]
    public void Inline_WhenMemberIsAField_ShouldApply() =>
        AssertWrites("Limits = { Cpu = 1 }\n", new Fields { Limits = new() { Cpu = 1 } });

    /// <summary>
    /// Verifies that a node keeps its comments when its member is written on one line: those above it stay there, that
    /// of its header ends the line, and those inside it stand above it.
    /// </summary>
    [TestMethod]
    public void Inline_WhenMemberIsANodeWithComments_ShouldKeepThem()
    {
        TomlObject node = TomlNode.Parse(
            """
            # above
            [t] # header
            a = 1 # of a
            # last

            """u8,
            new TomlNodeOptions { PreserveComments = true })!["t"]!.DeepClone().AsObject();

        string text = TomlSerializer.Serialize(new NodeHolder { Table = node });

        Assert.AreEqual("# above\n# of a\n# last\nTable = { a = 0x1 } # header\n", text.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Verifies that a member that is on one line already, and one in a form of its own, are left as they are by a layout
    /// that would write them otherwise.
    /// </summary>
    [TestMethod]
    public void Inline_WhenDocumentHasALayout_ShouldKeepTheMembersForm() =>
        AssertWrites(
            """
            Outer = { Octal = 0o10, Hexadecimal = 0x10, Text = '\', Inner = { Cpu = 0x9, Name = "it's" } }

            """,
            new Nested
            {
                Outer = new() { Octal = 8, Hexadecimal = 16, Text = "\\", Inner = new() { Cpu = 9, Name = "it's" } },
            },
            new TomlSerializerOptions { Layout = new TomlLayout { IndentSize = 2, MultiLineStrings = true } });

    /// <summary>
    /// Verifies that a value that cannot be written fails with the path of its member, as it does without a style.
    /// </summary>
    [TestMethod]
    public void Inline_WhenValueCannotBeWritten_ShouldReportItsPath()
    {
        var value = new Cyclic();
        value.Next = value;

        TomlSerializationException exception = Assert.ThrowsExactly<TomlSerializationException>(() => TomlSerializer.Serialize(value));

        Assert.AreEqual("Next", exception.Path);
    }

    /// <summary>
    /// Verifies that the attribute changes nothing where a type maps a member to nothing the writer has forms for: one
    /// that holds extension data.
    /// </summary>
    [TestMethod]
    public void Inline_WhenMemberHoldsExtensionData_ShouldHaveNoEffect() =>
        AssertWrites("Known = 1\nother = 2\n\n[table]\nx = 3\n", new Extended { Known = 1, Data = new() { ["other"] = 2, ["table"] = new TomlObject { ["x"] = 3 } } });

    /// <summary>
    /// A type whose members hold tables.
    /// </summary>
    private sealed class Tables
    {
        /// <summary>
        /// Gets or sets an object written on one line.
        /// </summary>
        /// <value>The object.</value>
        [TomlStyle(Inline = true)]
        public Limits? Limits { get; set; }

        /// <summary>
        /// Gets or sets an object written as a section.
        /// </summary>
        /// <value>The object.</value>
        public Limits? Section { get; set; }

        /// <summary>
        /// Gets or sets a dictionary written on one line.
        /// </summary>
        /// <value>The dictionary.</value>
        [TomlStyle(Inline = true)]
        public Dictionary<string, int> Map { get; set; } = [];

        /// <summary>
        /// Gets or sets an empty dictionary.
        /// </summary>
        /// <value>The dictionary.</value>
        [TomlStyle(Inline = true)]
        public Dictionary<string, int> Empty { get; set; } = [];

        /// <summary>
        /// Gets or sets a list of objects written on one line.
        /// </summary>
        /// <value>The list.</value>
        [TomlStyle(Inline = true)]
        public List<Limits> Rows { get; set; } = [];

        /// <summary>
        /// Gets or sets a dictionary of objects written on one line.
        /// </summary>
        /// <value>The dictionary.</value>
        [TomlStyle(Inline = true)]
        public Dictionary<string, Limits> Deep { get; set; } = [];

        /// <summary>
        /// Gets or sets an empty list of objects.
        /// </summary>
        /// <value>The list.</value>
        [TomlStyle(Inline = true)]
        public List<Limits> NoRows { get; set; } = [];

        /// <summary>
        /// Gets or sets an integer, which is on one line already.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(Inline = true)]
        public int Scalar { get; set; }
    }

    /// <summary>
    /// A type with a member that has every kind of style.
    /// </summary>
    private sealed class Nested
    {
        /// <summary>
        /// Gets or sets the object the styles apply to.
        /// </summary>
        /// <value>The object.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal, StringStyle = TomlStringStyle.Literal, Inline = true)]
        public NestedOuter? Outer { get; set; }
    }

    /// <summary>
    /// A type with a member that has a style of its own.
    /// </summary>
    private sealed class NestedOuter
    {
        /// <summary>
        /// Gets or sets an integer with a style of its own.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Octal)]
        public int Octal { get; set; }

        /// <summary>
        /// Gets or sets an integer with no style of its own.
        /// </summary>
        /// <value>The integer.</value>
        public int Hexadecimal { get; set; }

        /// <summary>
        /// Gets or sets a string with no style of its own.
        /// </summary>
        /// <value>The string.</value>
        public string? Text { get; set; }

        /// <summary>
        /// Gets or sets an object with no style of its own.
        /// </summary>
        /// <value>The object.</value>
        public Limits? Inner { get; set; }
    }

    /// <summary>
    /// A type with a list of objects that have a styled member.
    /// </summary>
    private sealed class Catalog
    {
        /// <summary>
        /// Gets or sets the objects.
        /// </summary>
        /// <value>The objects.</value>
        public List<CatalogItem> Items { get; set; } = [];
    }

    /// <summary>
    /// A type with a styled member.
    /// </summary>
    private sealed class CatalogItem
    {
        /// <summary>
        /// Gets or sets an object written on one line.
        /// </summary>
        /// <value>The object.</value>
        [TomlStyle(Inline = true, IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public Limits? Limits { get; set; }
    }

    /// <summary>
    /// A type with a styled field.
    /// </summary>
    private sealed class Fields
    {
#pragma warning disable SA1401 // Fields should be private: the test is of a public field.
        /// <summary>An object written on one line.</summary>
        [Include]
        [TomlStyle(Inline = true)]
        public Limits? Limits;
#pragma warning restore SA1401
    }

    /// <summary>
    /// A type that holds a node.
    /// </summary>
    private sealed class NodeHolder
    {
        /// <summary>
        /// Gets or sets a table written on one line.
        /// </summary>
        /// <value>The table.</value>
        [TomlStyle(Inline = true, IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public TomlObject? Table { get; set; }
    }

    /// <summary>
    /// A type that can hold itself.
    /// </summary>
    private sealed class Cyclic
    {
        /// <summary>
        /// Gets or sets the object held.
        /// </summary>
        /// <value>The object.</value>
        [TomlStyle(Inline = true, IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public Cyclic? Next { get; set; }
    }

    /// <summary>
    /// A type that keeps the members it does not know.
    /// </summary>
    private sealed class Extended
    {
        /// <summary>
        /// Gets or sets a known member.
        /// </summary>
        /// <value>The member's value.</value>
        public int Known { get; set; }

        /// <summary>
        /// Gets or sets the members the type does not know.
        /// </summary>
        /// <value>The members.</value>
        [ExtensionData]
        [TomlStyle(Inline = true, IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public Dictionary<string, TomlNode>? Data { get; set; }
    }
}
