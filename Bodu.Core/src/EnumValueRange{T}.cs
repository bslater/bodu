// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumValueRange{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu;

/// <summary>
/// Caches, for one enumeration type, whether its defined values form a single contiguous range, so that testing a value
/// for definition costs two comparisons rather than <see cref="Enum.IsDefined{TEnum}(TEnum)" />'s metadata lookup.
/// </summary>
/// <typeparam name="TEnum">The enumeration type.</typeparam>
/// <remarks>
/// <para>
/// An enumeration marked with <see cref="FlagsAttribute" />, one with gaps between its values, and one with no values
/// keep <see cref="Enum.IsDefined{TEnum}(TEnum)" />, so the answer is always the one it gives.
/// </para>
/// <para>
/// Values are compared as 64-bit integers: a signed underlying type is widened with its sign, an unsigned one without,
/// and an unsigned 64-bit value is reinterpreted. The cached bounds are read through the same conversion as the value
/// tested, so the range test is exact whatever the underlying type.
/// </para>
/// </remarks>
internal static class EnumValueRange<TEnum>
    where TEnum : struct, Enum
{
    /// <summary>Indicates whether the enumeration's underlying type is signed.</summary>
    private static readonly bool s_isSigned = Type.GetTypeCode(Enum.GetUnderlyingType(typeof(TEnum))) is TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64;

    /// <summary>The smallest defined value, widened, when the values are contiguous.</summary>
    private static readonly long s_min;

    /// <summary>The largest defined value, widened, when the values are contiguous.</summary>
    private static readonly long s_max;

    /// <summary>Indicates whether the defined values form one contiguous range, from <see cref="s_min" /> to <see cref="s_max" />.</summary>
    private static readonly bool s_isContiguous = TryReadRange(out s_min, out s_max);

    /// <summary>
    /// Determines whether a value is one the enumeration defines.
    /// </summary>
    /// <param name="value">The value to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> equals a defined value; otherwise
    /// <see langword="false" />.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsDefined(TEnum value)
    {
        if (!s_isContiguous)
            return Enum.IsDefined(value);

        long widened = Widen(value);
        return widened >= s_min && widened <= s_max;
    }

    /// <summary>
    /// Widens a value of the enumeration to a 64-bit integer, keeping the sign of a signed underlying type.
    /// </summary>
    /// <param name="value">The value to widen.</param>
    /// <returns>The widened value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Widen(TEnum value)
    {
        if (Unsafe.SizeOf<TEnum>() == sizeof(byte))
            return s_isSigned ? Unsafe.As<TEnum, sbyte>(ref value) : Unsafe.As<TEnum, byte>(ref value);

        if (Unsafe.SizeOf<TEnum>() == sizeof(short))
            return s_isSigned ? Unsafe.As<TEnum, short>(ref value) : Unsafe.As<TEnum, ushort>(ref value);

        if (Unsafe.SizeOf<TEnum>() == sizeof(int))
            return s_isSigned ? Unsafe.As<TEnum, int>(ref value) : Unsafe.As<TEnum, uint>(ref value);

        return Unsafe.As<TEnum, long>(ref value);
    }

    /// <summary>
    /// Finds the range of the enumeration's defined values when they are contiguous and it is not a flags enumeration.
    /// </summary>
    /// <param name="min">When this method returns <see langword="true" />, the smallest defined value, widened.</param>
    /// <param name="max">When this method returns <see langword="true" />, the largest defined value, widened.</param>
    /// <returns>
    /// <see langword="true" /> when every value from <paramref name="min" /> to <paramref name="max" /> is defined;
    /// otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The values are counted rather than sorted, because the first sort of an array of integers in a process costs far
    /// more than the test does. <see cref="Enum.GetValues{TEnum}" /> orders the values by their unsigned magnitude, so
    /// two names of one value are next to each other and the value is counted once.
    /// </remarks>
    private static bool TryReadRange(out long min, out long max)
    {
        min = 0;
        max = 0;
        if (typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
            return false;

        TEnum[] defined = Enum.GetValues<TEnum>();
        if (defined.Length == 0)
            return false;

        long previous = min = max = Widen(defined[0]);
        ulong distinct = 1;
        for (int i = 1; i < defined.Length; i++)
        {
            long value = Widen(defined[i]);
            if (value == previous)
                continue;

            previous = value;
            distinct++;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        return (ulong)(max - min) == distinct - 1;
    }
}
