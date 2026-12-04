// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.NumericRange.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Reflection;
using Bodu.Test.Kat;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that an integer scalar binds to each integer member type up to the edges of the type's range, and that one
/// just beyond an edge is reported with the scalar's text, the type, the member's path and position, and the exception
/// converting the text throws as the inner exception; and that a float scalar binds to a <see cref="double" /> or a
/// <see cref="float" /> member up to the edge of the finite values it holds, and on either side of that edge as it
/// always has.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>
    /// Gets the integers at the edges of each integer member type's range.
    /// </summary>
    /// <value>One row per integer.</value>
    public static IEnumerable<object[]> IntegersWithinRange =>
        IntegerEdges().Where(static kat => kat.OverflowMessage is null).Select(static kat => new object[] { kat });

    /// <summary>
    /// Gets the integers just beyond the edges of each integer member type's range that an integer scalar can reach.
    /// </summary>
    /// <value>One row per integer.</value>
    public static IEnumerable<object[]> IntegersBeyondRange =>
        IntegerEdges().Where(static kat => kat.OverflowMessage is not null).Select(static kat => new object[] { kat });

    /// <summary>
    /// Verifies that an integer scalar at an edge of an integer member type's range binds to the member as that value.
    /// </summary>
    /// <param name="kat">The integer and the member type.</param>
    [TestMethod]
    [DynamicData(nameof(IntegersWithinRange), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Deserialize_WhenIntegerIsAtAnEdgeOfTheMembersRange_ShouldBindIt(IntegerEdgeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        object? value = ReadIntegerMember(kat);

        Assert.AreEqual(kat.Expected, value);
    }

    /// <summary>
    /// Verifies that an integer scalar just beyond an edge of an integer member type's range is reported with its text
    /// and the type, the member's path and position, and the exception converting its text throws as the inner
    /// exception.
    /// </summary>
    /// <param name="kat">The integer, the member type and the text conversion's message.</param>
    [TestMethod]
    [DynamicData(nameof(IntegersBeyondRange), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Deserialize_WhenIntegerIsJustBeyondAnEdgeOfTheMembersRange_ShouldReportTheTextConversionsOverflow(IntegerEdgeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = ReadIntegerMember(kat);
        });

        string text = kat.Value.ToString(CultureInfo.InvariantCulture);
        Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, "The numeric value '{0}' is outside the range of the target type '{1}'.", text, kat.MemberType), ex.Message);
        Assert.AreEqual("A", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(4, ex.ColumnNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<OverflowException>(ex.InnerException);
        Assert.AreEqual(kat.OverflowMessage, ex.InnerException.Message);
    }

    /// <summary>
    /// Verifies that a float scalar at or beyond the edge of the finite values of <see cref="double" /> binds to a
    /// <see cref="double" /> member: the largest finite magnitude as itself, and a larger one as the infinity of its
    /// sign.
    /// </summary>
    /// <param name="text">The scalar.</param>
    /// <param name="expected">The value expected.</param>
    [TestMethod]
    [DataRow("1.7976931348623157e308", double.MaxValue, DisplayName = "the largest finite value")]
    [DataRow("-1.7976931348623157e308", double.MinValue, DisplayName = "the smallest finite value")]
    [DataRow("4.9406564584124654e-324", double.Epsilon, DisplayName = "the smallest subnormal value")]
    [DataRow("1.8e308", double.PositiveInfinity, DisplayName = "a positive overflow")]
    [DataRow("-1.8e308", double.NegativeInfinity, DisplayName = "a negative overflow")]
    public void Deserialize_WhenFloatIsAtOrBeyondTheEdgeOfDoubleRange_ShouldBindIt(string text, double expected)
    {
        MemberHolder<double> holder = YamlSerializer.Deserialize<MemberHolder<double>>($"A: {text}\n")!;

        Assert.AreEqual(expected, holder.A);
    }

    /// <summary>
    /// Verifies that the largest float scalar that narrows to a finite <see cref="float" /> binds to a
    /// <see cref="float" /> member as <see cref="float.MaxValue" />, of either sign.
    /// </summary>
    /// <param name="text">The scalar.</param>
    /// <param name="expected">The value expected.</param>
    [TestMethod]
    [DataRow("3.4028235677973362e38", float.MaxValue, DisplayName = "the largest that narrows to float.MaxValue")]
    [DataRow("-3.4028235677973362e38", float.MinValue, DisplayName = "the smallest that narrows to float.MinValue")]
    public void Deserialize_WhenFloatNarrowsToTheEdgeOfSingleRange_ShouldBindIt(string text, float expected)
    {
        MemberHolder<float> holder = YamlSerializer.Deserialize<MemberHolder<float>>($"A: {text}\n")!;

        Assert.AreEqual(expected, holder.A);
    }

    /// <summary>
    /// Verifies that the smallest finite float scalar that narrows to an infinite <see cref="float" /> is reported, for
    /// a <see cref="float" /> member, with the invariant text of its value, the member's path, and no inner exception.
    /// </summary>
    /// <param name="text">The scalar.</param>
    /// <param name="reported">The text the message reports.</param>
    [TestMethod]
    [DataRow("3.4028235677973366e38", "3.4028235677973366E+38", DisplayName = "the smallest that narrows to positive infinity")]
    [DataRow("-3.4028235677973366e38", "-3.4028235677973366E+38", DisplayName = "the largest that narrows to negative infinity")]
    public void Deserialize_WhenFloatNarrowsBeyondTheEdgeOfSingleRange_ShouldReportItsText(string text, string reported)
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<MemberHolder<float>>($"A: {text}\n");
        });

        Assert.AreEqual($"The numeric value '{reported}' is outside the range of the target type 'System.Single'.", ex.Message);
        Assert.AreEqual("A", ex.Path);
        Assert.IsNull(ex.InnerException);
    }

    /// <summary>
    /// Gets the integers at and just beyond the edges of the range of every integer member type.
    /// </summary>
    /// <returns>The rows.</returns>
    private static IEnumerable<IntegerEdgeKat> IntegerEdges() =>
    [
        .. EdgesOf<sbyte>(),
        .. EdgesOf<byte>(),
        .. EdgesOf<short>(),
        .. EdgesOf<ushort>(),
        .. EdgesOf<int>(),
        .. EdgesOf<uint>(),
        .. EdgesOf<long>(),
        .. EdgesOf<ulong>(),
        .. EdgesOf<nint>(),
        .. EdgesOf<nuint>(),
        .. EdgesOf<Int128>(),
        .. EdgesOf<UInt128>(),
    ];

    /// <summary>
    /// Gets the integers at the edges of the range of <typeparamref name="T" /> that an integer scalar can reach, and
    /// the integers just beyond them that it can reach.
    /// </summary>
    /// <typeparam name="T">The integer member type.</typeparam>
    /// <returns>The rows.</returns>
    private static IEnumerable<IntegerEdgeKat> EdgesOf<T>()
        where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        long minimum = long.CreateSaturating(T.MinValue);
        long maximum = long.CreateSaturating(T.MaxValue);

        yield return new IntegerEdgeKat(typeof(T), minimum, T.CreateChecked(minimum), null);
        yield return new IntegerEdgeKat(typeof(T), maximum, T.CreateChecked(maximum), null);
        if (minimum > long.MinValue)
            yield return new IntegerEdgeKat(typeof(T), minimum - 1, null, TextOverflowMessage<T>(minimum - 1));

        if (maximum < long.MaxValue)
            yield return new IntegerEdgeKat(typeof(T), maximum + 1, null, TextOverflowMessage<T>(maximum + 1));
    }

    /// <summary>
    /// Gets the message of the exception that converting the invariant text of <paramref name="value" /> to
    /// <typeparamref name="T" /> throws, as the integer converter converts a scalar's text.
    /// </summary>
    /// <typeparam name="T">The integer type.</typeparam>
    /// <param name="value">An integer outside the range of <typeparamref name="T" />.</param>
    /// <returns>The message.</returns>
    private static string TextOverflowMessage<T>(long value)
    {
        string text = value.ToString(CultureInfo.InvariantCulture);
        try
        {
            if (typeof(T) == typeof(Int128))
                _ = Int128.Parse(text, CultureInfo.InvariantCulture);
            else if (typeof(T) == typeof(UInt128))
                _ = UInt128.Parse(text, CultureInfo.InvariantCulture);
            else if (typeof(T) == typeof(nint))
                _ = nint.Parse(text, CultureInfo.InvariantCulture);
            else if (typeof(T) == typeof(nuint))
                _ = nuint.Parse(text, CultureInfo.InvariantCulture);
            else
                _ = Convert.ChangeType(text, typeof(T), CultureInfo.InvariantCulture);
        }
        catch (OverflowException overflow)
        {
            return overflow.Message;
        }

        throw new InvalidOperationException("The conversion did not overflow.");
    }

    /// <summary>
    /// Reads a document whose one member, of the row's member type, holds the row's integer, and returns the member's
    /// value, letting any exception the read throws pass through unwrapped.
    /// </summary>
    /// <param name="kat">The row.</param>
    /// <returns>The member's value, boxed.</returns>
    private static object? ReadIntegerMember(IntegerEdgeKat kat) =>
        typeof(YamlSerializerTests)
            .GetMethod(nameof(ReadIntegerMemberOf), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(kat.MemberType)
            .Invoke(null, BindingFlags.DoNotWrapExceptions, null, [kat.Value], CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a document whose one member, of type <typeparamref name="T" />, holds <paramref name="value" />.
    /// </summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="value">The integer.</param>
    /// <returns>The member's value.</returns>
    private static T ReadIntegerMemberOf<T>(long value) =>
        YamlSerializer.Deserialize<MemberHolder<T>>("A: " + value.ToString(CultureInfo.InvariantCulture) + "\n")!.A;

    /// <summary>
    /// An integer at or just beyond an edge of the range of an integer member type.
    /// </summary>
    /// <param name="MemberType">The integer member type.</param>
    /// <param name="Value">The integer.</param>
    /// <param name="Expected">
    /// The value the member binds to, boxed as <paramref name="MemberType" />, or <see langword="null" /> when the
    /// integer is beyond the range.
    /// </param>
    /// <param name="OverflowMessage">
    /// The message of the exception converting the integer's text to <paramref name="MemberType" /> throws, or
    /// <see langword="null" /> when the integer is within the range.
    /// </param>
    public sealed record IntegerEdgeKat(Type MemberType, long Value, object? Expected, string? OverflowMessage)
        : IKat
    {
        /// <inheritdoc />
        public string Name =>
            $"{MemberType.Name} {Value.ToString(CultureInfo.InvariantCulture)}";
    }
}
