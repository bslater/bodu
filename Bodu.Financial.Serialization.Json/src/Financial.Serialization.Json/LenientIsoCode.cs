// ---------------------------------------------------------------------------------------------------------------
// <copyright file="LenientIsoCode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Normalizes the ISO currency codes that the converters read under <see cref="FinancialJsonPolicy.Lenient" />.
/// </summary>
internal static class LenientIsoCode
{
    /// <summary>
    /// Writes <paramref name="code" /> to <paramref name="destination" /> without its surrounding white space, with its
    /// ASCII lower-case letters raised to upper case and every other character unchanged.
    /// </summary>
    /// <param name="code">The code as read from the payload.</param>
    /// <param name="destination">The span that receives the normalized code.</param>
    /// <returns>The length of the normalized code, which the caller then validates as an ISO code.</returns>
    /// <remarks>
    /// <para>
    /// <paramref name="destination" /> must be at least as long as <paramref name="code" />, and may be
    /// <paramref name="code" /> itself.
    /// </para>
    /// <para>
    /// Invariant uppercasing would also map U+017F LATIN SMALL LETTER LONG S to <c>S</c>, so a code that holds it would
    /// read as the ISO code it resembles. Raising <c>a</c>-<c>z</c> alone leaves such a code to fail validation, as any
    /// other code that is not three ASCII letters does.
    /// </para>
    /// </remarks>
    internal static int Normalize(ReadOnlySpan<char> code, Span<char> destination)
    {
        ReadOnlySpan<char> trimmed = code.Trim();
        trimmed.CopyTo(destination);

        Span<char> normalized = destination[..trimmed.Length];
        for (int i = 0; i < normalized.Length; i++)
        {
            char c = normalized[i];
            if (char.IsAsciiLetterLower(c))
                normalized[i] = (char)(c - ('a' - 'A'));
        }

        return normalized.Length;
    }
}
