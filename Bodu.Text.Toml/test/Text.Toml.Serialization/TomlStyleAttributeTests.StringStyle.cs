// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlStyleAttributeTests.StringStyle.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;

namespace Bodu.Text.Toml.Serialization;

public sealed partial class TomlStyleAttributeTests
{
    /// <summary>
    /// Verifies that strings, elements and values written as text are given the form of their member, with one that form
    /// cannot hold in quotation marks, and that keys, and members without a style, are left alone.
    /// </summary>
    [TestMethod]
    public void StringStyle_WhenMemberHoldsStrings_ShouldWriteThatForm() =>
        AssertWrites(
            """
            Plain = "C:\\a"
            Path = 'C:\a'
            Quote = "it's"
            Text = '''
            one
            two\'''
            List = ['a\b', "it's"]
            Id = '6f9619ff-8b86-d011-b42d-00cf4fc964ff'
            Late = '\'

            [Map]
            "k 1" = 'v'

            """.ReplaceLineEndings("\n"),
            new Strings
            {
                Plain = @"C:\a",
                Path = @"C:\a",
                Quote = "it's",
                Text = "one\ntwo\\",
                List = [@"a\b", "it's"],
                Id = Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"),
                Map = new() { ["k 1"] = "v" },
                Late = "\\",
            });

    /// <summary>
    /// Verifies that a form the enumeration does not define is refused.
    /// </summary>
    [TestMethod]
    public void StringStyle_WhenUndefined_ShouldThrowArgumentOutOfRangeException()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TomlStyleAttribute { StringStyle = (TomlStringStyle)4 });

        Assert.AreEqual("value", exception.ParamName);
    }

    /// <summary>
    /// A type whose members hold strings in different forms.
    /// </summary>
    private sealed class Strings
    {
        /// <summary>
        /// Gets or sets a string with no style.
        /// </summary>
        /// <value>The string.</value>
        public string? Plain { get; set; }

        /// <summary>
        /// Gets or sets a literal string.
        /// </summary>
        /// <value>The string.</value>
        [TomlStyle(StringStyle = TomlStringStyle.Literal)]
        public string? Path { get; set; }

        /// <summary>
        /// Gets or sets a string a literal one cannot hold.
        /// </summary>
        /// <value>The string.</value>
        [TomlStyle(StringStyle = TomlStringStyle.Literal)]
        public string? Quote { get; set; }

        /// <summary>
        /// Gets or sets a string of several lines.
        /// </summary>
        /// <value>The string.</value>
        [TomlStyle(StringStyle = TomlStringStyle.MultiLineLiteral)]
        public string? Text { get; set; }

        /// <summary>
        /// Gets or sets a list, whose strings stay on its line.
        /// </summary>
        /// <value>The list.</value>
        [TomlStyle(StringStyle = TomlStringStyle.MultiLineLiteral)]
        public List<string> List { get; set; } = [];

        /// <summary>
        /// Gets or sets a value written as a string.
        /// </summary>
        /// <value>The value.</value>
        [TomlStyle(StringStyle = TomlStringStyle.Literal)]
        public Guid Id { get; set; }

        /// <summary>
        /// Gets or sets a dictionary, which is written as a section.
        /// </summary>
        /// <value>The dictionary.</value>
        [TomlStyle(StringStyle = TomlStringStyle.Literal)]
        public Dictionary<string, string> Map { get; set; } = [];

        /// <summary>
        /// Gets or sets a string whose line is written after that of a section and stands before it.
        /// </summary>
        /// <value>The string.</value>
        [TomlStyle(StringStyle = TomlStringStyle.Literal)]
        public string? Late { get; set; }
    }
}
