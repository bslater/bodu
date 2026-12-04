// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeSerializerTests.IntegerRange.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using Bodu.Test.Kat;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that an integer binds to each integer member type read through the signed 64-bit surface up to the edges
/// of the type's range, and that one just beyond an edge is reported with the value, the type, the integer's offset,
/// and the exception the checked conversion to the type throws as the inner exception.
/// </summary>
public partial class BencodeSerializerTests
{
    /// <summary>
    /// Gets the integers at the edges of the range of each integer member type read through the signed 64-bit surface.
    /// </summary>
    /// <value>One row per integer.</value>
    public static IEnumerable<object[]> IntegersWithinRange =>
        IntegerEdges().Where(static kat => kat.OverflowMessage is null).Select(static kat => new object[] { kat });

    /// <summary>
    /// Gets the integers just beyond the edges of the range of each integer member type read through the signed 64-bit
    /// surface, within that surface.
    /// </summary>
    /// <value>One row per integer.</value>
    public static IEnumerable<object[]> IntegersBeyondRange =>
        IntegerEdges().Where(static kat => kat.OverflowMessage is not null).Select(static kat => new object[] { kat });

    /// <summary>
    /// Verifies that an integer at an edge of an integer member type's range binds to the member as that value.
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
    /// Verifies that an integer just beyond an edge of an integer member type's range is reported with the value and
    /// the type, at the start of the integer, with the checked conversion's exception as the inner exception.
    /// </summary>
    /// <param name="kat">The integer, the member type and the checked conversion's message.</param>
    [TestMethod]
    [DynamicData(nameof(IntegersBeyondRange), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Deserialize_WhenIntegerIsJustBeyondAnEdgeOfTheMembersRange_ShouldReportTheCheckedConversionsOverflow(IntegerEdgeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = ReadIntegerMember(kat);
        });

        Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, "The value {0} is outside the representable range of type '{1}'.", kat.Value, kat.MemberType), ex.Message);
        Assert.AreEqual(8, ex.BytesOffset);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<OverflowException>(ex.InnerException);
        Assert.AreEqual(kat.OverflowMessage, ex.InnerException.Message);
    }

    /// <summary>
    /// Verifies that an integer just beyond <see cref="long.MaxValue" /> is reported, with no inner exception, as
    /// outside the range of a member that cannot hold it and as outside the signed 64-bit surface for one that can.
    /// </summary>
    /// <param name="memberType">The member's type: <c>long</c>, <c>int</c> or <c>Int128</c>.</param>
    /// <param name="message">The message expected.</param>
    [TestMethod]
    [DataRow("long", "The value 9223372036854775808 is outside the representable range of type 'System.Int64'.", DisplayName = "long")]
    [DataRow("int", "The value 9223372036854775808 is outside the representable range of type 'System.Int32'.", DisplayName = "int")]
    [DataRow("Int128", "The value 9223372036854775808 is outside the signed 64-bit range in which a member of type 'System.Int128' is read.", DisplayName = "Int128")]
    public void Deserialize_WhenIntegerIsJustBeyondTheSignedSurface_ShouldReportItWithoutAnInnerException(string memberType, string message)
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei9223372036854775808ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = DeserializeSignedSurfaceMember(memberType, bytes);
        });

        Assert.AreEqual(message, ex.Message);
        Assert.AreEqual(8, ex.BytesOffset);
        Assert.IsNull(ex.InnerException);
    }

    /// <summary>
    /// Gets the integers at and just beyond the edges of the range of every integer member type read through the
    /// signed 64-bit surface.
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
        .. EdgesOf<nint>(),
        .. EdgesOf<Int128>(),
    ];

    /// <summary>
    /// Gets the integers at the edges of the range of <typeparamref name="T" /> within the signed 64-bit surface, and
    /// the integers just beyond them within it.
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
            yield return new IntegerEdgeKat(typeof(T), minimum - 1, null, CheckedOverflowMessage<T>(minimum - 1));

        if (maximum < long.MaxValue)
            yield return new IntegerEdgeKat(typeof(T), maximum + 1, null, CheckedOverflowMessage<T>(maximum + 1));
    }

    /// <summary>
    /// Gets the message of the exception the checked conversion of <paramref name="value" /> to
    /// <typeparamref name="T" /> throws.
    /// </summary>
    /// <typeparam name="T">The integer type.</typeparam>
    /// <param name="value">An integer outside the range of <typeparamref name="T" />.</param>
    /// <returns>The message.</returns>
    private static string CheckedOverflowMessage<T>(long value)
        where T : IBinaryInteger<T>
    {
        try
        {
            _ = T.CreateChecked(value);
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
        typeof(BencodeSerializerTests)
            .GetMethod(nameof(ReadIntegerMemberOf), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(kat.MemberType)
            .Invoke(null, BindingFlags.DoNotWrapExceptions, null, [kat.Value], CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a document whose one member, of type <typeparamref name="T" />, holds <paramref name="value" />.
    /// </summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="value">The integer.</param>
    /// <returns>The member's value.</returns>
    private static T? ReadIntegerMemberOf<T>(long value) =>
        BencodeSerializer.Deserialize<SingleValueModel<T>>(Encoding.Latin1.GetBytes("d5:Valuei" + value.ToString(CultureInfo.InvariantCulture) + "ee"))!.Value;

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
    /// The message of the exception the checked conversion to <paramref name="MemberType" /> throws, or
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
