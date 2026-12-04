// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlValueTests.GetValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Nodes;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="YamlValue.GetValue{T}" />.
/// </summary>
public partial class YamlValueTests
{
    /// <summary>
    /// Verifies that <see cref="YamlValue.GetValue{T}" /> wraps a failed conversion in an
    /// <see cref="InvalidOperationException" /> that carries the original cause.
    /// </summary>
    [TestMethod]
    public void GetValue_WhenConversionFails_ShouldThrowWithInnerException()
    {
        var value = YamlValue.Create("not-a-number");

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => value.GetValue<int>());
        Assert.IsNotNull(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a scalar asked for as an object returns its value boxed, the same instance on every request, for
    /// every kind of scalar a value holds unboxed.
    /// </summary>
    /// <param name="kind">The kind of scalar to create.</param>
    [TestMethod]
    [DataRow(YamlValueKind.Integer)]
    [DataRow(YamlValueKind.Float)]
    [DataRow(YamlValueKind.Boolean)]
    [DataRow(YamlValueKind.String)]
    public void GetValue_WhenAskedForAnObjectTwice_ShouldReturnTheSameInstance(YamlValueKind kind)
    {
        YamlValue value = CreateValue(kind);

        object first = value.GetValue<object>();
        object second = value.GetValue<object>();

        Assert.AreSame(first, second);
        Assert.AreEqual(ExpectedObject(kind), first);
    }

    /// <summary>
    /// Verifies that threads asking a scalar for its value as an object at once all receive the same instance.
    /// </summary>
    [TestMethod]
    public void GetValue_WhenManyThreadsAskForAnObjectAtOnce_ShouldReturnOneInstance()
    {
        for (int round = 0; round < 50; round++)
        {
            var value = YamlValue.Create(round * 1_000_000L);
            var boxes = new object[8];
            Parallel.For(0, boxes.Length, i => boxes[i] = value.GetValue<object>());

            foreach (object box in boxes)
                Assert.AreSame(boxes[0], box);
        }
    }

    /// <summary>
    /// Verifies that a scalar answers a request for its value as each type it is assignable to, nullable and interface
    /// types included, with its own value, as it did when it held the value boxed.
    /// </summary>
    [TestMethod]
    public void GetValue_WhenAskedForATypeTheValueIsAssignableTo_ShouldReturnTheValue()
    {
        var integer = YamlValue.Create(42L);
        var real = YamlValue.Create(2.5);
        var flag = YamlValue.Create(true);

        object?[] actual =
        [
            integer.GetValue<long>(), integer.GetValue<long?>(), integer.GetValue<IComparable>(), integer.GetValue<IConvertible>(),
            integer.GetValue<ValueType>(), integer.GetValue<int>(), integer.GetValue<string>(), integer.GetValue<double>(),
            real.GetValue<double>(), real.GetValue<double?>(), real.GetValue<IFormattable>(), real.GetValue<string>(), real.GetValue<decimal>(),
            flag.GetValue<bool>(), flag.GetValue<bool?>(), flag.GetValue<string>(), flag.GetValue<IComparable<bool>>(),
        ];

        object?[] expected = [42L, 42L, 42L, 42L, 42L, 42, "42", 42.0, 2.5, 2.5, 2.5, "2.5", 2.5m, true, true, "true", true];
        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// Verifies that a floating-point scalar keeps the exact bits of its value, a NaN payload and a negative zero
    /// included.
    /// </summary>
    /// <param name="bits">The raw bits of the value.</param>
    [TestMethod]
    [DataRow(unchecked((long)0xFFF8000000000001UL))]
    [DataRow(unchecked((long)0x8000000000000000UL))]
    [DataRow(0x7FF0000000000000L)]
    public void GetValue_WhenFloatHasUnusualBits_ShouldKeepThem(long bits)
    {
        var value = YamlValue.Create(BitConverter.Int64BitsToDouble(bits));

        Assert.AreEqual(bits, BitConverter.DoubleToInt64Bits(value.GetValue<double>()));
        Assert.AreEqual(bits, BitConverter.DoubleToInt64Bits((double)value.GetValue<object>()));
    }

    /// <summary>
    /// Verifies that a string scalar created from a null string gives a null string, and a null object.
    /// </summary>
    [TestMethod]
    public void GetValue_WhenStringScalarHoldsNull_ShouldReturnNull()
    {
        var value = YamlValue.Create((string)null!);

        Assert.IsNull(value.GetValue<string>());
        Assert.IsNull(value.GetValue<object>());
    }

    /// <summary>
    /// Creates a scalar of the given kind.
    /// </summary>
    /// <param name="kind">The kind of scalar.</param>
    /// <returns>The scalar.</returns>
    private static YamlValue CreateValue(YamlValueKind kind) => kind switch
    {
        YamlValueKind.Integer => YamlValue.Create(7L),
        YamlValueKind.Float => YamlValue.Create(0.25),
        YamlValueKind.Boolean => YamlValue.Create(false),
        _ => YamlValue.Create("text"),
    };

    /// <summary>
    /// Gives the value a scalar <see cref="CreateValue" /> creates, as an object.
    /// </summary>
    /// <param name="kind">The kind of scalar.</param>
    /// <returns>The value.</returns>
    private static object ExpectedObject(YamlValueKind kind) => kind switch
    {
        YamlValueKind.Integer => 7L,
        YamlValueKind.Float => 0.25,
        YamlValueKind.Boolean => false,
        _ => "text",
    };
}
