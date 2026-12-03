// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimal.Normalization.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;

namespace Bodu.Numerics;

public readonly partial struct BigDecimal
{
    /// <summary>The number of squares of five, 5, 25, 625 and so on up to 5<sup>512</sup>, that <see cref="DivideOutFives(ref BigInteger, int)" /> tries before it looks for the factors of five from the top.</summary>
    /// <remarks>
    /// They take up to 1,023 factors of five for the cost of ten divisions by small numbers. A value with more is
    /// mostly a power of five.
    /// </remarks>
    private const int SmallFiveSquares = 10;

    /// <summary>The number of bits each factor of five adds to a value, the base-2 logarithm of five.</summary>
    private const double BitsPerFactorOfFive = 2.321928094887362;

    /// <summary>
    /// Takes the trailing zeros off a non-zero unscaled value, as many as the scale has places for, lowering the scale
    /// by each.
    /// </summary>
    /// <param name="mantissa">The non-zero unscaled value, updated in place.</param>
    /// <param name="scale">The positive scale, updated in place.</param>
    /// <remarks>
    /// <para>
    /// A decimal zero is a factor of two and a factor of five, so the binary trailing zeros, which cost nothing to
    /// count, bound how many decimal zeros there are, and an odd value, the commonest kind, ends in none. The value is
    /// <c>y &#215; 2<sup>bound</sup></c>, and for any <c>t</c> up to the bound, <c>10<sup>t</sup></c> divides it
    /// exactly when <c>5<sup>t</sup></c> divides <c>y</c>, so the zeros are counted as the factors of five of <c>y</c>.
    /// </para>
    /// <para>
    /// Taking the zeros off one division by ten at a time, as before, cost a pass over the whole value for each zero,
    /// so a value of a million digits, most of them zeros, took minutes (bslater/bodu#1409).
    /// </para>
    /// </remarks>
    private static void StripTrailingZeros(ref BigInteger mantissa, ref int scale)
    {
        BigInteger magnitude = BigInteger.Abs(mantissa);
        int bound = (int)Math.Min(scale, (long)BigInteger.TrailingZeroCount(magnitude));
        if (bound == 0)
            return;

        BigInteger fives = magnitude >> bound;
        int zeros = DivideOutFives(ref fives, bound);
        if (zeros == 0)
            return;

        // The factors of two the zeros did not take go back.
        magnitude = fives << (bound - zeros);
        mantissa = mantissa.Sign < 0 ? -magnitude : magnitude;
        scale -= zeros;
    }

    /// <summary>
    /// Divides the factors of five out of a positive value, at most <paramref name="limit" /> of them.
    /// </summary>
    /// <param name="value">The positive value, divided in place.</param>
    /// <param name="limit">The most factors of five to divide out.</param>
    /// <returns>The number of factors of five divided out.</returns>
    /// <remarks>
    /// The squares 5, 25, 625 and so on up to 5<sup>512</sup> are tried first, which costs a few divisions by small
    /// numbers. When every one of them divides, the value is mostly a power of five, as a short number followed by many
    /// zeros is, so the largest power of five its size allows, less a gap of 16 factors, then 256, 4,096 and so on, is
    /// tried until one divides: for the commonest such values that costs one power of five and one division whose
    /// quotient is small. The squares then take the factors left.
    /// </remarks>
    private static int DivideOutFives(ref BigInteger value, int limit)
    {
        int count = DivideOutFivesBySquares(ref value, limit, SmallFiveSquares, out bool complete);
        if (complete)
            return count;

        int top = (int)Math.Min(limit - count, (long)(value.GetBitLength() / BitsPerFactorOfFive));
        for (long gap = 16; gap < top; gap *= 16)
        {
            int exponent = (int)(top - gap);
            BigInteger quotient = BigInteger.DivRem(value, BigInteger.Pow(5, exponent), out BigInteger remainder);
            if (remainder.IsZero)
            {
                value = quotient;
                count += exponent;
                break;
            }
        }

        return count + DivideOutFivesBySquares(ref value, limit - count, int.MaxValue, out _);
    }

    /// <summary>
    /// Divides the squares 5, 25, 625 and so on out of a positive value while each divides and fits within the limit,
    /// at most <paramref name="maxSquares" /> of them, and then the same squares again from the largest down, which
    /// takes the factors of five left.
    /// </summary>
    /// <param name="value">The positive value, divided in place.</param>
    /// <param name="limit">The most factors of five to divide out.</param>
    /// <param name="maxSquares">The most squares to try.</param>
    /// <param name="complete">
    /// When this method returns, <see langword="true" /> when every factor of five the limit allows has been divided
    /// out; <see langword="false" /> when all <paramref name="maxSquares" /> squares divided, so that more may be left.
    /// </param>
    /// <returns>The number of factors of five divided out.</returns>
    /// <remarks>
    /// The first square that does not divide, or would pass the limit, bounds what is left below its own number of
    /// factors, and the squares before it, tried from the largest, take exactly what is left: its binary digits.
    /// </remarks>
    private static int DivideOutFivesBySquares(ref BigInteger value, int limit, int maxSquares, out bool complete)
    {
        var squares = new List<BigInteger>();
        BigInteger square = 5;
        long factors = 1;
        int count = 0;
        complete = true;
        while (factors <= limit - count)
        {
            if (squares.Count == maxSquares)
            {
                complete = false;
                return count;
            }

            BigInteger quotient = BigInteger.DivRem(value, square, out BigInteger remainder);
            if (!remainder.IsZero)
                break;

            value = quotient;
            count += (int)factors;
            squares.Add(square);

            // The next square has twice this one's bits, less at most one; one larger than the value cannot divide it.
            if ((square.GetBitLength() * 2) - 1 > value.GetBitLength())
                break;

            square *= square;
            factors *= 2;
        }

        for (int index = squares.Count - 1; index >= 0; index--)
        {
            int squareFactors = 1 << index;
            if (squareFactors > limit - count)
                continue;

            BigInteger quotient = BigInteger.DivRem(value, squares[index], out BigInteger remainder);
            if (remainder.IsZero)
            {
                value = quotient;
                count += squareFactors;
            }
        }

        return count;
    }
}
