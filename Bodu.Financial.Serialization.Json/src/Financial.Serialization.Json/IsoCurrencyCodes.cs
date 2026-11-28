// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IsoCurrencyCodes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Frozen;
using Bodu.Financial.Currencies;

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Resolves the ISO 4217 alphabetic codes the converters read to <see cref="CurrencyCode" /> members, and names the
/// members they write, caching the answers <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" /> and
/// <see cref="Enum.ToString()" /> give so that neither allocates nor parses the enumeration.
/// </summary>
/// <remarks>
/// <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" /> resolves the name of a
/// <see cref="CurrencyCode" /> member and nothing else. The cache holds its answer for the name of every member and is
/// built on first use; text the cache does not hold is passed to the method itself, so every answer is the one the
/// method gives. The names the members are written as are the ones <see cref="Enum.ToString()" /> returns.
/// </remarks>
internal static class IsoCurrencyCodes
{
    /// <summary>The resolved members and their names, keyed by the three characters of the name.</summary>
    private static readonly FrozenDictionary<long, (CurrencyCode Code, string IsoCode)> s_resolved = Build();

    /// <summary>The name <see cref="Enum.ToString()" /> gives each member.</summary>
    private static readonly FrozenDictionary<CurrencyCode, string> s_names =
        Enum.GetValues<CurrencyCode>().Distinct().ToFrozenDictionary(code => code, code => code.ToString());

    /// <summary>
    /// Returns the name of <paramref name="code" />, as <see cref="Enum.ToString()" /> gives it.
    /// </summary>
    /// <param name="code">The currency to name.</param>
    /// <returns>The member's name, or the numeric value of a value that is not a member.</returns>
    internal static string GetName(CurrencyCode code) =>
        s_names.TryGetValue(code, out string? name) ? name : code.ToString();

    /// <summary>
    /// Returns the ISO code the converters write for <paramref name="code" />: nothing for
    /// <see cref="CurrencyCode.None" />, and its name otherwise.
    /// </summary>
    /// <param name="code">The currency to name.</param>
    /// <returns>
    /// The empty string for <see cref="CurrencyCode.None" />; otherwise the name <see cref="GetName" /> returns.
    /// </returns>
    internal static string GetIsoCodeOrEmpty(CurrencyCode code) =>
        code == CurrencyCode.None ? string.Empty : GetName(code);

    /// <summary>
    /// Resolves <paramref name="text" /> as <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" />
    /// resolves it.
    /// </summary>
    /// <param name="text">The ISO code text to resolve.</param>
    /// <param name="code">
    /// When this method returns, the member <paramref name="text" /> names, or <see cref="CurrencyCode.None" /> when it
    /// names none.
    /// </param>
    /// <returns>
    /// <paramref name="text" /> as a string: the cached member name when <paramref name="text" /> names a member, and a
    /// new string otherwise.
    /// </returns>
    internal static string Resolve(ReadOnlySpan<char> text, out CurrencyCode code)
    {
        if (text.Length == 3 && s_resolved.TryGetValue(Key(text), out (CurrencyCode Code, string IsoCode) entry))
        {
            code = entry.Code;
            return entry.IsoCode;
        }

        string isoCode = text.ToString();
        if (!CurrencyInfo.TryGetCurrencyCode(isoCode, out code))
            code = CurrencyCode.None;

        return isoCode;
    }

    /// <summary>
    /// Attempts to resolve <paramref name="text" /> as
    /// <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" /> resolves it.
    /// </summary>
    /// <param name="text">The ISO code text to resolve.</param>
    /// <param name="code">
    /// When this method returns, the member <paramref name="text" /> names, or <see cref="CurrencyCode.None" /> when it
    /// names none.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="text" /> names a member; otherwise <see langword="false" />.
    /// </returns>
    internal static bool TryGetCurrencyCode(ReadOnlySpan<char> text, out CurrencyCode code)
    {
        _ = Resolve(text, out code);
        return code != CurrencyCode.None;
    }

    /// <summary>
    /// Packs three characters into one key.
    /// </summary>
    /// <param name="text">The three characters.</param>
    /// <returns>The key.</returns>
    private static long Key(ReadOnlySpan<char> text) =>
        text[0] | ((long)text[1] << 16) | ((long)text[2] << 32);

    /// <summary>
    /// Builds the cache from the answer <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" /> gives
    /// for the name of every <see cref="CurrencyCode" /> member.
    /// </summary>
    /// <returns>The cache.</returns>
    private static FrozenDictionary<long, (CurrencyCode Code, string IsoCode)> Build()
    {
        var resolved = new Dictionary<long, (CurrencyCode Code, string IsoCode)>();
        foreach (string name in Enum.GetNames<CurrencyCode>())
        {
            if (name.Length == 3 && CurrencyInfo.TryGetCurrencyCode(name, out CurrencyCode code))
                resolved[Key(name)] = (code, name);
        }

        return resolved.ToFrozenDictionary();
    }
}
