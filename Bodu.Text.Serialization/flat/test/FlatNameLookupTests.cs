// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatNameLookupTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Reflection;
using System.Text;

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for the shared <see cref="FlatNameLookup" />, which matches a key's UTF-8 bytes to member names, held
/// to a scan that decodes the key and compares it with every name, compiled into the test project of each line format
/// that compiles it.
/// </summary>
[TestClass]
public sealed partial class FlatNameLookupTests
{
    /// <summary>The seed of the random names and keys, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>
    /// Creates a lookup over members with the given names.
    /// </summary>
    /// <param name="ignoreCase"><see langword="true" /> to compare names ignoring case; otherwise, ordinally.</param>
    /// <param name="names">The names, at most sixteen, distinct ordinally.</param>
    /// <returns>The lookup.</returns>
    private static FlatNameLookup CreateLookup(bool ignoreCase, params string[] names) =>
        new(CreateMembers(names), ignoreCase);

    /// <summary>
    /// Creates descriptors of members with the given names, through a naming policy that renames the members of a sample
    /// type.
    /// </summary>
    /// <param name="names">The names, at most sixteen.</param>
    /// <returns>The descriptors.</returns>
    private static FlatMemberDescriptor[] CreateMembers(string[] names)
    {
        var policy = new MappedNamingPolicy(names);
        return
        [
            .. typeof(SixteenMembers).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .OrderBy(static property => property.Name, StringComparer.Ordinal)
                .Take(names.Length)
                .Select(property => new FlatMemberDescriptor(property, policy)),
        ];
    }

    /// <summary>
    /// Matches a key through a lookup.
    /// </summary>
    /// <param name="lookup">The lookup.</param>
    /// <param name="key">The key's UTF-8 bytes.</param>
    /// <param name="hint">The member tried first.</param>
    /// <returns>The indexes of the members matched, in the order the lookup reports them.</returns>
    private static int[] Match(FlatNameLookup lookup, byte[] key, int hint)
    {
        int[] matches = new int[lookup.Count];
        int count = lookup.Match(key, hint, matches);
        return matches[..count];
    }

    /// <summary>
    /// Matches a key by decoding it and comparing it with every name, as the binders matched keys before the lookup.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <param name="key">The key's UTF-8 bytes.</param>
    /// <param name="ignoreCase"><see langword="true" /> to compare ignoring case; otherwise, ordinally.</param>
    /// <returns>The indexes of the names matched, in member order.</returns>
    private static int[] ScanNames(string[] names, byte[] key, bool ignoreCase)
    {
        string decoded = Encoding.UTF8.GetString(key);
        StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return [.. Enumerable.Range(0, names.Length).Where(i => string.Equals(decoded, names[i], comparison))];
    }

    /// <summary>
    /// Creates a string of UTF-16 code units, so that the tests' sources name each character outside ASCII by its value.
    /// </summary>
    /// <param name="units">The code units.</param>
    /// <returns>The string.</returns>
    private static string U(params int[] units) =>
        new(units.Select(static unit => (char)unit).ToArray());

    /// <summary>
    /// A naming policy that renames the members of <see cref="SixteenMembers" />, <c>P00</c> to <c>P15</c>, to given names.
    /// </summary>
    private sealed class MappedNamingPolicy : NamingPolicy
    {
        /// <summary>The names, by member number.</summary>
        private readonly string[] _names;

        /// <summary>
        /// Initializes a new instance of the <see cref="MappedNamingPolicy" /> class.
        /// </summary>
        /// <param name="names">The names, by member number.</param>
        public MappedNamingPolicy(string[] names) => _names = names;

        /// <inheritdoc />
        public override string ConvertName(string name) =>
            _names[int.Parse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture)];
    }

    /// <summary>
    /// A type of sixteen members, which <see cref="MappedNamingPolicy" /> renames.
    /// </summary>
    private sealed class SixteenMembers
    {
        /// <summary>Gets or sets member 0.</summary>
        public int P00 { get; set; }

        /// <summary>Gets or sets member 1.</summary>
        public int P01 { get; set; }

        /// <summary>Gets or sets member 2.</summary>
        public int P02 { get; set; }

        /// <summary>Gets or sets member 3.</summary>
        public int P03 { get; set; }

        /// <summary>Gets or sets member 4.</summary>
        public int P04 { get; set; }

        /// <summary>Gets or sets member 5.</summary>
        public int P05 { get; set; }

        /// <summary>Gets or sets member 6.</summary>
        public int P06 { get; set; }

        /// <summary>Gets or sets member 7.</summary>
        public int P07 { get; set; }

        /// <summary>Gets or sets member 8.</summary>
        public int P08 { get; set; }

        /// <summary>Gets or sets member 9.</summary>
        public int P09 { get; set; }

        /// <summary>Gets or sets member 10.</summary>
        public int P10 { get; set; }

        /// <summary>Gets or sets member 11.</summary>
        public int P11 { get; set; }

        /// <summary>Gets or sets member 12.</summary>
        public int P12 { get; set; }

        /// <summary>Gets or sets member 13.</summary>
        public int P13 { get; set; }

        /// <summary>Gets or sets member 14.</summary>
        public int P14 { get; set; }

        /// <summary>Gets or sets member 15.</summary>
        public int P15 { get; set; }
    }
}
