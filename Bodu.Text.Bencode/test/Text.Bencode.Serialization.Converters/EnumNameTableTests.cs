// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumNameTableTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies the shared <see cref="EnumNameTable{T}" /> that the by-name enumeration converters read and write names
/// through, as Bodu.Text.Bencode compiles it.
/// </summary>
/// <remarks>
/// The table's UTF-8 match is held to its text lookup: a byte string matches exactly when it is the UTF-8 encoding of a
/// whole wire name, and then returns the member <see cref="EnumNameTable{T}.TryParse(string, out T)" /> returns for
/// its decoded text. The wire names the tests expect are worked out from the members by the documented rule, the
/// configured name, else the naming policy's name, else the CLR name, the last member winning a name several share.
/// </remarks>
[TestClass]
public partial class EnumNameTableTests
{
    /// <summary>
    /// Gets the naming policies the tables are built with: none, every built-in policy, and policies that end every name
    /// with a lone surrogate and give every member the same name.
    /// </summary>
    /// <value>The policies, <see langword="null" /> among them.</value>
    private static NamingPolicy?[] Policies { get; } =
    [
        null,
        NamingPolicy.CamelCase,
        NamingPolicy.SnakeCaseLower,
        NamingPolicy.SnakeCaseUpper,
        NamingPolicy.KebabCaseLower,
        NamingPolicy.KebabCaseUpper,
        new LoneSurrogateSuffixPolicy(),
        new ConstantPolicy(),
    ];

    /// <summary>
    /// Works out the wire names of the members of <typeparamref name="T" /> under a naming policy, by the documented
    /// rule, with the member each name binds.
    /// </summary>
    /// <typeparam name="T">The enumeration type.</typeparam>
    /// <param name="policy">The naming policy, or <see langword="null" /> for none.</param>
    /// <returns>Each wire name with the member it binds, the last member declared winning a name several share.</returns>
    private static Dictionary<string, T> WireNames<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>(NamingPolicy? policy)
        where T : struct, Enum
    {
        var names = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (FieldInfo field in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            string? configured = field.GetCustomAttribute<StringEnumMemberNameAttribute>()?.Name;
            names[configured ?? policy?.ConvertName(field.Name) ?? field.Name] = (T)field.GetValue(null)!;
        }

        return names;
    }

    /// <summary>
    /// Returns the byte strings a sweep reads: each name given in several cases and spellings, padded, listed, cut
    /// short, followed by U+FFFD or by bytes that are not valid UTF-8, and with look-alike letters, then texts that
    /// name nothing.
    /// </summary>
    /// <param name="names">The names the candidates are made from.</param>
    /// <returns>The candidate byte strings, some of them repeated.</returns>
    private static IEnumerable<byte[]> Candidates(IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(name);
            yield return utf8;
            yield return Encoding.UTF8.GetBytes(name.ToLowerInvariant());
            yield return Encoding.UTF8.GetBytes(name.ToUpperInvariant());
            yield return Encoding.UTF8.GetBytes(string.Concat(name.Select(static c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c))));
            yield return Encoding.UTF8.GetBytes(" " + name);
            yield return Encoding.UTF8.GetBytes(name + " ");
            yield return Encoding.UTF8.GetBytes(name + "�");
            yield return Encoding.UTF8.GetBytes(name + "," + name);
            yield return Encoding.UTF8.GetBytes(name + ", ");
            yield return [.. utf8, 0xFF];
            yield return [.. utf8, 0xED, 0xA0, 0x80];
            yield return [0xC0, .. utf8];
            yield return Encoding.UTF8.GetBytes(name.Replace('s', 'ſ').Replace('S', 'ſ').Replace('k', 'K').Replace('K', 'K').Replace('i', 'ı'));
            if (utf8.Length > 0)
            {
                yield return utf8[..^1];
                yield return utf8[1..];
            }
        }

        yield return [];
        yield return " "u8.ToArray();
        yield return ","u8.ToArray();
        yield return "0"u8.ToArray();
        yield return "1"u8.ToArray();
        yield return "-1"u8.ToArray();
        yield return "99999999999999999999"u8.ToArray();
        yield return [0xFF];
        yield return [0x80];
        yield return [0xC0, 0x80];
        yield return [0xED, 0xA0, 0x80];
        yield return [0xEF, 0xBF, 0xBD];
        yield return [0xEF, 0xBF, 0xBD, 0xEF, 0xBF, 0xBD];
        yield return Enumerable.Repeat((byte)'A', 1024).ToArray();
    }

    /// <summary>
    /// An enumeration one of whose members is configured with the CLR name of another in lower case.
    /// </summary>
    private enum ShadowedStatus
    {
        /// <summary>
        /// The open state.
        /// </summary>
        Open = 0,

        /// <summary>
        /// The closed state, written under the name <c>open</c>.
        /// </summary>
        [StringEnumMemberName("open")]
        Closed = 1,
    }

    /// <summary>
    /// An enumeration whose two members are each configured with the other's CLR name.
    /// </summary>
    private enum SwappedStatus
    {
        /// <summary>
        /// The first state, written under the name <c>Second</c>.
        /// </summary>
        [StringEnumMemberName("Second")]
        First = 1,

        /// <summary>
        /// The second state, written under the name <c>First</c>.
        /// </summary>
        [StringEnumMemberName("First")]
        Second = 2,
    }

    /// <summary>
    /// An enumeration whose members share names, one configured twice and one configured as another's policy name.
    /// </summary>
    private enum SharedNames
    {
        /// <summary>
        /// The first member configured with the name <c>shared</c>.
        /// </summary>
        [StringEnumMemberName("shared")]
        First = 1,

        /// <summary>
        /// The second member configured with the name <c>shared</c>.
        /// </summary>
        [StringEnumMemberName("shared")]
        Second = 2,

        /// <summary>
        /// A member configured with the name the camel-case policy makes of <see cref="FourthItem" />.
        /// </summary>
        [StringEnumMemberName("fourthItem")]
        ThirdItem = 3,

        /// <summary>
        /// A member the camel-case policy names <c>fourthItem</c>.
        /// </summary>
        FourthItem = 4,
    }

    /// <summary>
    /// An enumeration whose configured names hold U+FFFD, a comma, white space and characters beyond ASCII.
    /// </summary>
    [Flags]
    private enum OddNames
    {
        /// <summary>
        /// No flags.
        /// </summary>
        None = 0,

        /// <summary>
        /// A member named by the naming policy or by its CLR name.
        /// </summary>
        Alpha = 1,

        /// <summary>
        /// A member written under the name <c>Alpha</c> followed by U+FFFD.
        /// </summary>
        [StringEnumMemberName("Alpha�")]
        Beta = 2,

        /// <summary>
        /// A member written under the name U+FFFD.
        /// </summary>
        [StringEnumMemberName("�")]
        Unknown = 4,

        /// <summary>
        /// A member written under a name that holds a comma.
        /// </summary>
        [StringEnumMemberName("Alpha,Beta")]
        Listed = 8,

        /// <summary>
        /// A member written under a name with white space at both ends.
        /// </summary>
        [StringEnumMemberName(" padded ")]
        Padded = 16,

        /// <summary>
        /// A member written under a name with a character beyond ASCII and one beyond the Basic Multilingual Plane.
        /// </summary>
        [StringEnumMemberName("café\U0001F600")]
        Cafe = 32,

        /// <summary>
        /// A member written under the empty name.
        /// </summary>
        [StringEnumMemberName("")]
        Empty = 64,

        /// <summary>
        /// A member whose CLR name holds the letters a look-alike replaces.
        /// </summary>
        Kiss = 128,
    }

    /// <summary>
    /// A naming policy that ends each name with a lone high surrogate, which no UTF-8 encoding carries.
    /// </summary>
    private sealed class LoneSurrogateSuffixPolicy : NamingPolicy
    {
        /// <inheritdoc />
        public override string ConvertName(string name) =>
            name + "\uD800";
    }

    /// <summary>
    /// A naming policy that gives every member the same name, so that only the member declared last keeps it.
    /// </summary>
    private sealed class ConstantPolicy : NamingPolicy
    {
        /// <inheritdoc />
        public override string ConvertName(string name) =>
            "same";
    }
}
