// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlStyleAttributeTests.IntegerFormat.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;

namespace Bodu.Text.Toml.Serialization;

public sealed partial class TomlStyleAttributeTests
{
    /// <summary>
    /// Verifies that integers of every type, nullable ones, enumerations, elements and dictionary values are written in
    /// the base of their member, and that a member without a style and everything that is not an integer are not.
    /// </summary>
    [TestMethod]
    public void IntegerFormat_WhenMemberHoldsIntegers_ShouldWriteThatBase() =>
        AssertWrites(
            """
            Before = 255
            Byte = 0xFF
            Mode = 0o755
            Mask = 0b1010
            Offset = -1
            Day = 0x3
            NamedDay = 'Wednesday'
            Bytes = [0x1, 0xAB]
            Ratio = 16.0
            After = 255

            [ByName]
            "a 1" = 0x10
            b = 0x11

            """,
            new Integers
            {
                Before = 255,
                Byte = 255,
                Mode = 493,
                Mask = 10,
                Missing = null,
                Offset = -1,
                Day = DayOfWeek.Wednesday,
                NamedDay = DayOfWeek.Wednesday,
                Bytes = [1, 0xAB],
                Ratio = 16,
                ByName = new() { ["a 1"] = 16, ["b"] = 17 },
                After = 255,
            });

    /// <summary>
    /// Verifies that a base the enumeration does not define is refused.
    /// </summary>
    [TestMethod]
    public void IntegerFormat_WhenUndefined_ShouldThrowArgumentOutOfRangeException()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TomlStyleAttribute { IntegerFormat = (TomlIntegerFormat)(-1) });

        Assert.AreEqual("value", exception.ParamName);
    }

    /// <summary>
    /// A type whose members hold integers in different bases.
    /// </summary>
    private sealed class Integers
    {
        /// <summary>
        /// Gets or sets an integer with no style.
        /// </summary>
        /// <value>The integer.</value>
        public int Before { get; set; }

        /// <summary>
        /// Gets or sets an 8-bit integer.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public byte Byte { get; set; }

        /// <summary>
        /// Gets or sets a nullable integer.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Octal)]
        public int? Mode { get; set; }

        /// <summary>
        /// Gets or sets a 64-bit integer.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Binary)]
        public ulong Mask { get; set; }

        /// <summary>
        /// Gets or sets a nullable integer that is not written.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Binary)]
        public int? Missing { get; set; }

        /// <summary>
        /// Gets or sets a negative integer.
        /// </summary>
        /// <value>The integer.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public long Offset { get; set; }

        /// <summary>
        /// Gets or sets an enumeration value.
        /// </summary>
        /// <value>The value.</value>
        [Converter(typeof(TomlNumberEnumConverter<DayOfWeek>))]
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public DayOfWeek Day { get; set; }

        /// <summary>
        /// Gets or sets an enumeration value written by name.
        /// </summary>
        /// <value>The value.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal, StringStyle = TomlStringStyle.Literal)]
        public DayOfWeek NamedDay { get; set; }

        /// <summary>
        /// Gets or sets a byte array.
        /// </summary>
        /// <value>The array.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public byte[] Bytes { get; set; } = [];

        /// <summary>
        /// Gets or sets a number that is not an integer.
        /// </summary>
        /// <value>The number.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public double Ratio { get; set; }

        /// <summary>
        /// Gets or sets a dictionary, which is written as a section.
        /// </summary>
        /// <value>The dictionary.</value>
        [TomlStyle(IntegerFormat = TomlIntegerFormat.Hexadecimal)]
        public Dictionary<string, int> ByName { get; set; } = [];

        /// <summary>
        /// Gets or sets an integer with no style, whose line is written after that of a section and stands before it.
        /// </summary>
        /// <value>The integer.</value>
        public int After { get; set; }
    }
}
