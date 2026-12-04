// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BigDecimalCanonicalReference.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;

namespace Bodu.Numerics;

/// <summary>
/// Provides the canonical form of a decimal as <see cref="BigDecimal" /> computed it before bslater/bodu#1409: the
/// trailing zeros of the unscaled value taken off one division by ten at a time, while the scale is positive.
/// </summary>
/// <remarks>
/// Kept as the oracle the search for trailing zeros is held to. It takes a pass over the value for each zero, so it is
/// used on values of a few thousand digits.
/// </remarks>
internal static class BigDecimalCanonicalReference
{
    /// <summary>
    /// Takes the trailing zeros off <paramref name="unscaledValue" /> one division by ten at a time, while the scale
    /// is positive.
    /// </summary>
    /// <param name="unscaledValue">The unscaled value.</param>
    /// <param name="scale">The scale, which is not negative.</param>
    /// <returns>The canonical unscaled value and scale.</returns>
    internal static (BigInteger UnscaledValue, int Scale) Canonicalize(BigInteger unscaledValue, int scale)
    {
        if (unscaledValue.IsZero)
            return (BigInteger.Zero, 0);

        var ten = new BigInteger(10);
        while (scale > 0)
        {
            BigInteger quotient = BigInteger.DivRem(unscaledValue, ten, out BigInteger remainder);
            if (!remainder.IsZero)
                break;

            unscaledValue = quotient;
            scale--;
        }

        return (unscaledValue, scale);
    }
}
