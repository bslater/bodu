// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlReaderRowTests.Layout.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the storage contract of <see cref="TomlReaderRow" />: the row's size, and which of its fields share bytes.
/// </summary>
public sealed partial class TomlReaderRowTests
{
    /// <summary>
    /// Verifies that a row takes thirty-two bytes, half the sixty-four it took before a scalar's payload shared its bytes
    /// with a container's child links.
    /// </summary>
    [TestMethod]
    public void Layout_WhenMeasured_ShouldTakeThirtyTwoBytes()
    {
        Assert.AreEqual(32, Unsafe.SizeOf<TomlReaderRow>());
    }

    /// <summary>
    /// Verifies that a row holds no reference, so a store of rows goes back to the pool without being cleared.
    /// </summary>
    [TestMethod]
    public void Layout_WhenInspected_ShouldHoldNoReference()
    {
        Assert.IsFalse(RuntimeHelpers.IsReferenceOrContainsReferences<TomlReaderRow>());
    }

    /// <summary>
    /// Verifies that a scalar's payload and offset minutes keep the values written to them when the fields a scalar
    /// shares no bytes with - its key, offset, next sibling, kind and token type - are written afterwards.
    /// </summary>
    [TestMethod]
    public void Layout_WhenScalarFieldsAreWritten_ShouldKeepThePayloadAndOffsetMinutes()
    {
        TomlReaderRow row = Scalar(long.MinValue + 12_345, offsetMinutes: -840);

        row.KeyStart = int.MaxValue;
        row.KeyLength = TomlReaderRow.PackKeyLength(255, escaped: true);
        row.Offset = 99;
        row.NextSibling = 42;
        row.Flags = TomlReaderRowFlags.Indexed;
        row.Depth = 64;

        Assert.AreEqual(long.MinValue + 12_345, row.ScalarBits);
        Assert.AreEqual((short)-840, row.ScalarOffsetMinutes);
        Assert.AreEqual(TomlReaderNodeKind.Scalar, row.Kind);
        Assert.AreEqual(TomlTokenType.Integer, row.TokenType);
    }

    /// <summary>
    /// Verifies that a container's first and last child are the low and high halves of the bytes a scalar's payload
    /// takes, and its child count the bytes of the offset minutes, so that each kind of row reads only its own fields.
    /// </summary>
    [TestMethod]
    public void Layout_WhenContainerFieldsAreWritten_ShouldShareTheScalarFieldsBytes()
    {
        var row = new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Table,
            FirstChild = 3,
            LastChild = 5,
            ChildCount = 0x0001_0002,
        };

        Assert.AreEqual((5L << 32) | 3L, row.ScalarBits);
        Assert.AreEqual((short)2, row.ScalarOffsetMinutes);
        Assert.AreEqual(TomlTokenType.None, row.TokenType);
    }

    /// <summary>
    /// Verifies that the token type a row holds in a single byte reads back as every token type a scalar can have.
    /// </summary>
    /// <param name="tokenType">The token type to store.</param>
    [TestMethod]
    [DataRow(TomlTokenType.String)]
    [DataRow(TomlTokenType.Integer)]
    [DataRow(TomlTokenType.Float)]
    [DataRow(TomlTokenType.Boolean)]
    [DataRow(TomlTokenType.OffsetDateTime)]
    [DataRow(TomlTokenType.LocalDateTime)]
    [DataRow(TomlTokenType.LocalDate)]
    [DataRow(TomlTokenType.LocalTime)]
    public void Layout_WhenTokenTypeIsStored_ShouldReadItBack(TomlTokenType tokenType)
    {
        TomlReaderRow row = Scalar(1);

        row.TokenType = tokenType;

        Assert.AreEqual(tokenType, row.TokenType);
    }
}
