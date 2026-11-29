// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlValueTests.ValueTypes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Toml.Serialization.Converters;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies that a <see cref="TomlValue" /> holds its value-typed scalars without boxing them and reads every scalar
/// back as the boxed value it once held would read: bit for bit as its own type, through every other requested type,
/// in its text, its clone and its equality, while reading its own type and creating it allocate nothing beyond the
/// node.
/// </summary>
public partial class TomlValueTests
{
    /// <summary>The node most recently created by <see cref="MeasureCreate" />, held so that the node escapes.</summary>
    private static TomlNode? s_created;

    /// <summary>
    /// An enumeration over <see cref="sbyte" />.
    /// </summary>
    private enum SByteEnum : sbyte
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// An enumeration over <see cref="byte" />.
    /// </summary>
    private enum ByteEnum : byte
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// An enumeration over <see cref="short" />.
    /// </summary>
    private enum ShortEnum : short
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// An enumeration over <see cref="int" />.
    /// </summary>
    private enum IntEnum
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// An enumeration over <see cref="uint" />.
    /// </summary>
    private enum UIntEnum : uint
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// An enumeration over <see cref="long" />.
    /// </summary>
    private enum LongEnum : long
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// An enumeration over <see cref="ulong" />.
    /// </summary>
    private enum ULongEnum : ulong
    {
        /// <summary>The only named value.</summary>
        One = 1,
    }

    /// <summary>
    /// Verifies that requesting any type - every fixed-width integer, the floating-point types, each kind's own type
    /// and its nullable form, <see cref="object" />, the interfaces the stored types implement, and enumerations of
    /// every underlying type - reads each scalar exactly as the boxed value it once held reads: the same success, and
    /// the same value of the same type.
    /// </summary>
    [TestMethod]
    public void TryGetValue_WhenAnyTypeIsRequested_ShouldReadAsTheBoxedValueReads()
    {
        foreach (object boxed in ScalarSamples())
        {
            TomlValue node = CreateFromBoxed(boxed);
            TomlValueKind kind = node.GetValueKind();
            string label = Describe(boxed);

            AssertReadsAsBoxed<sbyte>(node, kind, boxed, label);
            AssertReadsAsBoxed<byte>(node, kind, boxed, label);
            AssertReadsAsBoxed<short>(node, kind, boxed, label);
            AssertReadsAsBoxed<ushort>(node, kind, boxed, label);
            AssertReadsAsBoxed<int>(node, kind, boxed, label);
            AssertReadsAsBoxed<uint>(node, kind, boxed, label);
            AssertReadsAsBoxed<long>(node, kind, boxed, label);
            AssertReadsAsBoxed<ulong>(node, kind, boxed, label);
            AssertReadsAsBoxed<nint>(node, kind, boxed, label);
            AssertReadsAsBoxed<nuint>(node, kind, boxed, label);
            AssertReadsAsBoxed<char>(node, kind, boxed, label);
            AssertReadsAsBoxed<bool>(node, kind, boxed, label);
            AssertReadsAsBoxed<float>(node, kind, boxed, label);
            AssertReadsAsBoxed<double>(node, kind, boxed, label);
            AssertReadsAsBoxed<decimal>(node, kind, boxed, label);
            AssertReadsAsBoxed<Half>(node, kind, boxed, label);
            AssertReadsAsBoxed<string>(node, kind, boxed, label);
            AssertReadsAsBoxed<object>(node, kind, boxed, label);
            AssertReadsAsBoxed<ValueType>(node, kind, boxed, label);
            AssertReadsAsBoxed<DateTimeOffset>(node, kind, boxed, label);
            AssertReadsAsBoxed<DateTime>(node, kind, boxed, label);
            AssertReadsAsBoxed<DateOnly>(node, kind, boxed, label);
            AssertReadsAsBoxed<TimeOnly>(node, kind, boxed, label);
            AssertReadsAsBoxed<TimeSpan>(node, kind, boxed, label);
            AssertReadsAsBoxed<long?>(node, kind, boxed, label);
            AssertReadsAsBoxed<int?>(node, kind, boxed, label);
            AssertReadsAsBoxed<double?>(node, kind, boxed, label);
            AssertReadsAsBoxed<float?>(node, kind, boxed, label);
            AssertReadsAsBoxed<bool?>(node, kind, boxed, label);
            AssertReadsAsBoxed<DateTimeOffset?>(node, kind, boxed, label);
            AssertReadsAsBoxed<DateTime?>(node, kind, boxed, label);
            AssertReadsAsBoxed<DateOnly?>(node, kind, boxed, label);
            AssertReadsAsBoxed<TimeOnly?>(node, kind, boxed, label);
            AssertReadsAsBoxed<IComparable>(node, kind, boxed, label);
            AssertReadsAsBoxed<IConvertible>(node, kind, boxed, label);
            AssertReadsAsBoxed<IFormattable>(node, kind, boxed, label);
            AssertReadsAsBoxed<ISpanFormattable>(node, kind, boxed, label);
            AssertReadsAsBoxed<IEquatable<long>>(node, kind, boxed, label);
            AssertReadsAsBoxed<IEquatable<double>>(node, kind, boxed, label);
            AssertReadsAsBoxed<IEquatable<string>>(node, kind, boxed, label);
            AssertReadsAsBoxed<IComparable<DateTime>>(node, kind, boxed, label);
            AssertReadsAsBoxed<IEnumerable<char>>(node, kind, boxed, label);
            AssertReadsAsBoxed<SByteEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<ByteEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<ShortEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<IntEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<UIntEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<LongEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<ULongEnum>(node, kind, boxed, label);
            AssertReadsAsBoxed<IntEnum?>(node, kind, boxed, label);
        }
    }

    /// <summary>
    /// Verifies that each scalar reads back as its own type bit for bit, so that a float keeps its sign of zero and the
    /// payload of its not-a-number, an offset date-time its offset, and a local date-time its kind.
    /// </summary>
    [TestMethod]
    public void GetValue_WhenKindsOwnTypeIsRequested_ShouldReturnTheValueBitForBit()
    {
        foreach (object boxed in ScalarSamples())
        {
            TomlValue node = CreateFromBoxed(boxed);

            Assert.IsTrue(AreIdentical(boxed, ReadOwnType(node, boxed)), Describe(boxed));
        }
    }

    /// <summary>
    /// Verifies that reading a scalar as its own type, through either <see cref="TomlValue.TryGetValue{T}" /> or
    /// <see cref="TomlValue.GetValue{T}" />, allocates nothing.
    /// </summary>
    [TestMethod]
    public void TryGetValue_WhenKindsOwnTypeIsRequested_ShouldNotAllocate()
    {
        TomlValue[] values =
        [
            TomlValue.Create(42L),
            TomlValue.Create(1.5),
            TomlValue.Create(true),
            TomlValue.Create(new DateTimeOffset(2026, 1, 15, 8, 30, 0, TimeSpan.FromHours(10))),
            TomlValue.Create(new DateTime(2026, 1, 15, 8, 30, 0, DateTimeKind.Utc)),
            TomlValue.Create(new DateOnly(2026, 1, 15)),
            TomlValue.Create(new TimeOnly(8, 30)),
            TomlValue.Create("text"),
        ];

        long expected = ReadOwnTypes(values);
        long before = GC.GetAllocatedBytesForCurrentThread();
        long read = ReadOwnTypes(values);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(expected, read);
        Assert.AreEqual(0L, allocated);
    }

    /// <summary>
    /// Verifies that creating a scalar of a value type allocates the node alone, no more than creating a string
    /// scalar over an existing string does, since the value is held unboxed.
    /// </summary>
    [TestMethod]
    public void Create_WhenGivenAValueTypedScalar_ShouldAllocateTheNodeAlone()
    {
        long node = MeasureCreate(() => TomlValue.Create("text"));

        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(42L)), "integer");
        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(1.5)), "float");
        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(true)), "Boolean");
        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(DateTimeOffset.UnixEpoch)), "offset date-time");
        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(DateTime.UnixEpoch)), "local date-time");
        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(DateOnly.MinValue)), "local date");
        Assert.AreEqual(node, MeasureCreate(() => TomlValue.Create(TimeOnly.MinValue)), "local time");
    }

    /// <summary>
    /// Verifies that a clone of each scalar reads back as the same value, bit for bit, and is deeply equal to the
    /// original.
    /// </summary>
    [TestMethod]
    public void DeepClone_WhenAnyScalarIsCloned_ShouldHoldTheSameValue()
    {
        foreach (object boxed in ScalarSamples())
        {
            TomlValue node = CreateFromBoxed(boxed);
            TomlValue clone = node.DeepClone().AsValue();

            Assert.AreEqual(node.GetValueKind(), clone.GetValueKind(), Describe(boxed));
            Assert.IsTrue(AreIdentical(boxed, ReadOwnType(clone, boxed)), Describe(boxed));
            Assert.IsTrue(TomlNode.DeepEquals(node, clone), Describe(boxed));
        }
    }

    /// <summary>
    /// Verifies that each scalar's text is the text its boxed value gave: the string itself, the invariant integer and
    /// float, <c>true</c> or <c>false</c>, and the round-trip and sortable forms of the date-time kinds.
    /// </summary>
    [TestMethod]
    public void ToString_WhenAnyScalarIsFormatted_ShouldMatchItsBoxedValuesText()
    {
        foreach (object boxed in ScalarSamples())
        {
            string expected = boxed switch
            {
                string text => text,
                long integer => integer.ToString(CultureInfo.InvariantCulture),
                double number => number.ToString(CultureInfo.InvariantCulture),
                bool flag => flag ? "true" : "false",
                DateTimeOffset offset => offset.ToString("o", CultureInfo.InvariantCulture),
                DateTime local => local.ToString("s", CultureInfo.InvariantCulture),
                DateOnly date => date.ToString("o", CultureInfo.InvariantCulture),
                _ => ((TimeOnly)boxed).ToString("o", CultureInfo.InvariantCulture),
            };

            Assert.AreEqual(expected, CreateFromBoxed(boxed).ToString(), Describe(boxed));
        }
    }

    /// <summary>
    /// Returns a value of each TOML scalar kind at and around the edges of its type, boxed as the CLR type of its kind.
    /// </summary>
    /// <returns>The boxed values.</returns>
    internal static IEnumerable<object> ScalarSamples()
    {
        long[] integers =
        [
            0, 1, -1, sbyte.MinValue, sbyte.MaxValue, sbyte.MinValue - 1L, sbyte.MaxValue + 1L, byte.MaxValue, byte.MaxValue + 1L,
            short.MinValue, short.MaxValue, short.MinValue - 1L, short.MaxValue + 1L, ushort.MaxValue, ushort.MaxValue + 1L,
            int.MinValue, int.MaxValue, int.MinValue - 1L, int.MaxValue + 1L, uint.MaxValue, uint.MaxValue + 1L,
            long.MinValue, long.MaxValue,
        ];
        foreach (long integer in integers)
            yield return integer;

        double[] floats =
        [
            0.0, -0.0, 1.5, -1.5, double.NaN, BitConverter.Int64BitsToDouble(unchecked((long)0xFFF8_0000_0000_0001UL)),
            double.PositiveInfinity, double.NegativeInfinity, double.Epsilon, double.MaxValue, double.MinValue,
            float.MaxValue, 3.4028236e38, 1e-50,
        ];
        foreach (double number in floats)
            yield return number;

        yield return true;
        yield return false;

        foreach (string text in (string[])[string.Empty, "x", "héllo", "\uD800"])
            yield return text;

        yield return DateTimeOffset.MinValue;
        yield return DateTimeOffset.MaxValue;
        yield return DateTimeOffset.UnixEpoch;
        for (int minutes = -14 * 60; minutes <= 14 * 60; minutes += 45)
            yield return new DateTimeOffset(2026, 1, 15, 8, 30, 15, 123, TimeSpan.FromMinutes(minutes));

        yield return DateTime.MinValue;
        yield return DateTime.MaxValue;
        foreach (DateTimeKind dateTimeKind in (DateTimeKind[])[DateTimeKind.Unspecified, DateTimeKind.Utc, DateTimeKind.Local])
            yield return new DateTime(2026, 1, 15, 8, 30, 15, 123, dateTimeKind).AddTicks(4567);

        yield return DateOnly.MinValue;
        yield return DateOnly.MaxValue;
        yield return new DateOnly(2026, 1, 15);
        yield return TimeOnly.MinValue;
        yield return TimeOnly.MaxValue;
        yield return new TimeOnly(8, 30, 15, 123).Add(TimeSpan.FromTicks(4567));
    }

    /// <summary>
    /// Creates the scalar holding a boxed sample, through the factory overload of the sample's type.
    /// </summary>
    /// <param name="boxed">The boxed sample.</param>
    /// <returns>The scalar.</returns>
    internal static TomlValue CreateFromBoxed(object boxed) =>
        boxed switch
        {
            string text => TomlValue.Create(text),
            long integer => TomlValue.Create(integer),
            double number => TomlValue.Create(number),
            bool flag => TomlValue.Create(flag),
            DateTimeOffset offset => TomlValue.Create(offset),
            DateTime local => TomlValue.Create(local),
            DateOnly date => TomlValue.Create(date),
            _ => TomlValue.Create((TimeOnly)boxed),
        };

    /// <summary>
    /// Describes a boxed sample for an assertion message: its type and its round-trip text.
    /// </summary>
    /// <param name="boxed">The boxed sample.</param>
    /// <returns>The description.</returns>
    internal static string Describe(object boxed) =>
        boxed switch
        {
            double number => string.Create(CultureInfo.InvariantCulture, $"double {number:R} (0x{BitConverter.DoubleToInt64Bits(number):X16})"),
            DateTime local => string.Create(CultureInfo.InvariantCulture, $"DateTime {local:o} {local.Kind}"),
            IFormattable formattable => $"{boxed.GetType().Name} {formattable.ToString(null, CultureInfo.InvariantCulture)}",
            _ => string.Create(CultureInfo.InvariantCulture, $"{boxed.GetType().Name} {boxed}"),
        };

    /// <summary>
    /// Indicates whether two values are the same value of the same type: a float bit for bit, an offset date-time with
    /// its offset, and a local date-time with its kind.
    /// </summary>
    /// <param name="expected">The expected value.</param>
    /// <param name="actual">The actual value.</param>
    /// <returns><see langword="true" /> when the values are identical.</returns>
    private static bool AreIdentical(object? expected, object? actual)
    {
        if (expected is null || actual is null)
            return expected is null && actual is null;

        if (expected.GetType() != actual.GetType())
            return false;

        return expected switch
        {
            double number => BitConverter.DoubleToInt64Bits(number) == BitConverter.DoubleToInt64Bits((double)actual),
            float single => BitConverter.SingleToInt32Bits(single) == BitConverter.SingleToInt32Bits((float)actual),
            DateTimeOffset offset => offset.EqualsExact((DateTimeOffset)actual),
            DateTime local => local.Ticks == ((DateTime)actual).Ticks && local.Kind == ((DateTime)actual).Kind && local.ToBinary() == ((DateTime)actual).ToBinary(),
            _ => expected.Equals(actual),
        };
    }

    /// <summary>
    /// Asserts that <see cref="TomlValue.TryGetValue{T}" /> and <see cref="TomlValue.GetValue{T}" /> read a scalar as
    /// <see cref="ReadBoxed{T}" /> reads the boxed value it once held.
    /// </summary>
    /// <typeparam name="T">The requested type.</typeparam>
    /// <param name="node">The scalar.</param>
    /// <param name="kind">The scalar's kind.</param>
    /// <param name="boxed">The scalar's value, boxed as the CLR type of its kind.</param>
    /// <param name="label">The description of the scalar for the assertion messages.</param>
    private static void AssertReadsAsBoxed<T>(TomlValue node, TomlValueKind kind, object boxed, string label)
    {
        string message = $"{label} as {typeof(T).FullName}";
        bool expected = ReadBoxed(kind, boxed, out T expectedValue);
        bool actual = node.TryGetValue(out T actualValue);

        Assert.AreEqual(expected, actual, message);
        Assert.IsTrue(AreIdentical(expectedValue, actualValue), message);
        if (expected)
        {
            Assert.IsTrue(AreIdentical(expectedValue, node.GetValue<T>()), message);
        }
        else
        {
            InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                _ = node.GetValue<T>();
            });

            Assert.AreEqual(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_NodeValueConversion, typeof(T), kind),
                ex.Message,
                message);
        }
    }

    /// <summary>
    /// Reads a boxed scalar as the requested type the way <see cref="TomlValue.TryGetValue{T}" /> read the boxed value
    /// it held before it held its value types unboxed: an integer through a checked conversion chosen by the type code,
    /// a float narrowed to <see cref="float" />, and any other combination by a type test of the box.
    /// </summary>
    /// <typeparam name="T">The requested type.</typeparam>
    /// <param name="kind">The scalar's kind.</param>
    /// <param name="boxed">The scalar's value, boxed as the CLR type of its kind.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value read; otherwise the default.</param>
    /// <returns><see langword="true" /> when the value reads as <typeparamref name="T" />.</returns>
    private static bool ReadBoxed<T>(TomlValueKind kind, object boxed, out T value)
    {
        if (kind == TomlValueKind.Integer)
        {
            long integer = (long)boxed;
            try
            {
                object? converted = Type.GetTypeCode(typeof(T)) switch
                {
                    TypeCode.SByte => checked((sbyte)integer),
                    TypeCode.Byte => checked((byte)integer),
                    TypeCode.Int16 => checked((short)integer),
                    TypeCode.UInt16 => checked((ushort)integer),
                    TypeCode.Int32 => checked((int)integer),
                    TypeCode.UInt32 => checked((uint)integer),
                    TypeCode.Int64 => integer,
                    TypeCode.UInt64 => checked((ulong)integer),
                    _ => null,
                };

                if (converted is null)
                {
                    value = default!;
                    return false;
                }

                value = (T)converted;
                return true;
            }
            catch (OverflowException)
            {
                value = default!;
                return false;
            }
        }

        if (kind == TomlValueKind.Float && typeof(T) == typeof(float))
        {
            bool narrowed = FloatNarrowing.TryNarrow((double)boxed, out float single);
            value = (T)(object)single;
            return narrowed;
        }

        if (boxed is T typed)
        {
            value = typed;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>
    /// Reads a scalar as the CLR type of its kind, which is the type of the boxed sample it was created from.
    /// </summary>
    /// <param name="node">The scalar.</param>
    /// <param name="boxed">The boxed sample the scalar was created from.</param>
    /// <returns>The value read, boxed.</returns>
    private static object ReadOwnType(TomlValue node, object boxed) =>
        boxed switch
        {
            string => node.GetValue<string>(),
            long => node.GetValue<long>(),
            double => node.GetValue<double>(),
            bool => node.GetValue<bool>(),
            DateTimeOffset => node.GetValue<DateTimeOffset>(),
            DateTime => node.GetValue<DateTime>(),
            DateOnly => node.GetValue<DateOnly>(),
            _ => node.GetValue<TimeOnly>(),
        };

    /// <summary>
    /// Reads each scalar as its own type, through both reading members, and sums what it reads.
    /// </summary>
    /// <param name="values">The scalars: an integer, a float, a Boolean, the four date-time kinds, and a string.</param>
    /// <returns>A sum of the values read, which depends on every read.</returns>
    private static long ReadOwnTypes(TomlValue[] values)
    {
        long sum = 0;
        for (int i = 0; i < 100; i++)
        {
            sum += values[0].TryGetValue(out long integer) ? integer : 0;
            sum += values[0].GetValue<long>();
            sum += values[1].TryGetValue(out double number) ? (long)number : 0;
            sum += (long)values[1].GetValue<double>();
            sum += values[2].TryGetValue(out bool flag) && flag ? 1 : 0;
            sum += values[2].GetValue<bool>() ? 1 : 0;
            sum += values[3].TryGetValue(out DateTimeOffset offset) ? offset.Offset.Hours : 0;
            sum += values[3].GetValue<DateTimeOffset>().Minute;
            sum += values[4].TryGetValue(out DateTime local) ? local.Hour : 0;
            sum += values[4].GetValue<DateTime>().Minute;
            sum += values[5].TryGetValue(out DateOnly date) ? date.Day : 0;
            sum += values[5].GetValue<DateOnly>().Month;
            sum += values[6].TryGetValue(out TimeOnly time) ? time.Hour : 0;
            sum += values[6].GetValue<TimeOnly>().Minute;
            sum += values[7].TryGetValue(out string? text) ? text!.Length : 0;
            sum += values[7].GetValue<string>().Length;
        }

        return sum;
    }

    /// <summary>
    /// Measures the bytes one call of <paramref name="create" /> allocates, after a first call has absorbed the
    /// one-time costs.
    /// </summary>
    /// <param name="create">The creation to measure.</param>
    /// <returns>The bytes the second call allocated on the current thread.</returns>
    private static long MeasureCreate(Func<TomlNode> create)
    {
        s_created = create();
        long before = GC.GetAllocatedBytesForCurrentThread();
        s_created = create();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(s_created);
        return allocated;
    }
}
