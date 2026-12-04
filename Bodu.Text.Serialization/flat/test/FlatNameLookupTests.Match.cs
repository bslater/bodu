// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatNameLookupTests.Match.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatNameLookupTests
{
    /// <summary>
    /// Verifies that a key equal to a name matches that member alone, whichever member the hint names, a hint out of
    /// range included.
    /// </summary>
    [TestMethod]
    public void Match_WhenKeyEqualsAName_ShouldReturnItsIndexWhateverTheHint()
    {
        FlatNameLookup lookup = CreateLookup(ignoreCase: false, "Alpha", "Beta", "Gamma");

        for (int hint = -1; hint <= 4; hint++)
            CollectionAssert.AreEqual(new[] { 1 }, Match(lookup, "Beta"u8.ToArray(), hint), $"hint {hint}");
    }

    /// <summary>
    /// Verifies that, compared ordinally, a key that differs from a name in case matches nothing.
    /// </summary>
    [TestMethod]
    public void Match_WhenKeyDiffersInCase_ForOrdinalComparison_ShouldReturnNoMatch()
    {
        FlatNameLookup lookup = CreateLookup(ignoreCase: false, "Alpha", "Beta");

        Assert.IsEmpty(Match(lookup, "beta"u8.ToArray(), hint: 1));
        Assert.IsEmpty(Match(lookup, "BETA"u8.ToArray(), hint: 0));
    }

    /// <summary>
    /// Verifies that, compared ignoring case, a key matches every name equal to it ignoring case, in member order, even
    /// when the hint names one of them.
    /// </summary>
    [TestMethod]
    public void Match_WhenKeyMatchesSeveralNames_ForIgnoreCase_ShouldReturnEveryOneInMemberOrder()
    {
        FlatNameLookup lookup = CreateLookup(ignoreCase: true, "Name", "NAME", "Other", "name");

        for (int hint = -1; hint <= 4; hint++)
            CollectionAssert.AreEqual(new[] { 0, 1, 3 }, Match(lookup, "nAmE"u8.ToArray(), hint), $"hint {hint}");
    }

    /// <summary>
    /// Verifies that names whose bytes differ only in the bit that separates the cases of a letter, but are not letters,
    /// match only keys equal to them, ignoring the case of letters alone.
    /// </summary>
    [TestMethod]
    public void Match_WhenNamesDifferInTheCaseBitOfNonLetters_ShouldMatchOnlyEqualNames()
    {
        string[] names = ["a@", "a`", "a[", "a{", "_x", ((char)0x7F) + "x", "\0", " "];
        FlatNameLookup lookup = CreateLookup(ignoreCase: true, names);

        for (int i = 0; i < names.Length; i++)
        {
            byte[] key = Encoding.UTF8.GetBytes(names[i].ToUpperInvariant());
            CollectionAssert.AreEqual(new[] { i }, Match(lookup, key, hint: -1), names[i]);
        }
    }

    /// <summary>
    /// Verifies that a name beyond ASCII matches the key that decodes to it, ordinally or ignoring case, and that an ASCII
    /// key does not match it through a letter that only resembles one of its characters.
    /// </summary>
    [TestMethod]
    public void Match_WhenNameIsNotAscii_ShouldMatchTheDecodedKey()
    {
        string accented = U(0xC9) + "t" + U(0xE9);
        FlatNameLookup ordinal = CreateLookup(ignoreCase: false, accented, "Ete");
        FlatNameLookup ignoringCase = CreateLookup(ignoreCase: true, accented, "Ete");

        CollectionAssert.AreEqual(new[] { 0 }, Match(ordinal, Encoding.UTF8.GetBytes(accented), hint: 0));
        Assert.IsEmpty(Match(ordinal, Encoding.UTF8.GetBytes(accented.ToLowerInvariant()), hint: 0));
        CollectionAssert.AreEqual(new[] { 0 }, Match(ignoringCase, Encoding.UTF8.GetBytes(accented.ToLowerInvariant()), hint: 0));
        CollectionAssert.AreEqual(new[] { 1 }, Match(ignoringCase, "ETE"u8.ToArray(), hint: 0));
    }

    /// <summary>
    /// Verifies that a key that is not valid UTF-8 matches the name its decoding gives, each invalid sequence replaced by
    /// U+FFFD, as a key decoded to a string matched before.
    /// </summary>
    [TestMethod]
    public void Match_WhenKeyIsNotValidUtf8_ShouldMatchTheTextItDecodesTo()
    {
        FlatNameLookup lookup = CreateLookup(ignoreCase: true, U(0xFFFD), "a" + U(0xFFFD), "a");

        CollectionAssert.AreEqual(new[] { 0 }, Match(lookup, [0xFF], hint: 2));
        CollectionAssert.AreEqual(new[] { 1 }, Match(lookup, [0x41, 0xC3], hint: 2));
        Assert.IsEmpty(Match(lookup, [0x61, 0xFF, 0xFF], hint: 1));
    }

    /// <summary>
    /// Verifies that keys longer than the stack buffer a key is decoded into match, beyond ASCII and within it.
    /// </summary>
    [TestMethod]
    public void Match_WhenKeyIsLongerThanTheDecodeBuffer_ShouldMatch()
    {
        string accented = string.Concat(Enumerable.Repeat(U(0xE9), 100));
        string ascii = new('k', 300);
        FlatNameLookup lookup = CreateLookup(ignoreCase: true, accented, ascii);

        CollectionAssert.AreEqual(new[] { 0 }, Match(lookup, Encoding.UTF8.GetBytes(accented.ToUpperInvariant()), hint: 1));
        CollectionAssert.AreEqual(new[] { 1 }, Match(lookup, Encoding.UTF8.GetBytes(ascii.ToUpperInvariant()), hint: 0));
    }

    /// <summary>
    /// Verifies that the overload told a key is ASCII matches as the overload that checks it does.
    /// </summary>
    [TestMethod]
    public void Match_WhenKeyIsDeclaredAscii_ShouldMatchAsTheCheckingOverloadDoes()
    {
        FlatNameLookup lookup = CreateLookup(ignoreCase: true, "Name", "NAME", U(0xE9));
        byte[] key = "name"u8.ToArray();
        int[] declared = new int[lookup.Count];
        int[] checkedMatches = new int[lookup.Count];

        int declaredCount = lookup.Match(key, isAscii: true, hint: 1, declared);
        int checkedCount = lookup.Match(key, hint: 1, checkedMatches);

        CollectionAssert.AreEqual(checkedMatches[..checkedCount], declared[..declaredCount]);
        CollectionAssert.AreEqual(new[] { 0, 1 }, declared[..declaredCount]);
    }

    /// <summary>
    /// Verifies that, over seeded random sets of names with case variants and characters beyond ASCII and seeded keys
    /// drawn from them, the lookup matches every key, from every hint, to the members a scan of the names matches.
    /// </summary>
    [TestMethod]
    public void Match_WhenNamesAndKeysAreRandom_ShouldMatchAsAScanOfTheNamesDoes()
    {
        string[] alphabet = ["a", "A", "b", "B", "_", "@", "`", "[", "{", "1", U(0xE9), U(0xC9), U(0xDF), U(0x17F), U(0x131), U(0x130), U(0x212A), "k", "K", "s", "S", "i", "I"];
        var random = new Random(Seed);
        var failures = new List<string>();

        for (int set = 0; set < 400; set++)
        {
            bool ignoreCase = set % 2 == 0;
            string[] names = RandomNames(random, alphabet, 1 + random.Next(16));
            FlatNameLookup lookup = CreateLookup(ignoreCase, names);
            for (int k = 0; k < 24; k++)
            {
                byte[] key = RandomKey(random, alphabet, names);
                int[] expected = ScanNames(names, key, ignoreCase);
                for (int hint = -1; hint <= names.Length; hint++)
                {
                    int[] actual = Match(lookup, key, hint);
                    Array.Sort(actual);
                    if (!actual.AsSpan().SequenceEqual(expected))
                        failures.Add($"names [{string.Join(", ", names)}] ignoreCase {ignoreCase} key {Convert.ToHexString(key)} hint {hint}: [{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}]");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Draws a set of distinct names from an alphabet of short strings.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <param name="alphabet">The alphabet.</param>
    /// <param name="count">The number of names.</param>
    /// <returns>The names, distinct ordinally.</returns>
    private static string[] RandomNames(Random random, string[] alphabet, int count)
    {
        var names = new List<string>();
        while (names.Count < count)
        {
            string name = RandomWord(random, alphabet);
            if (!names.Contains(name, StringComparer.Ordinal))
                names.Add(name);
        }

        return [.. names];
    }

    /// <summary>
    /// Draws a key: a name with the case of some characters changed, a random word, or random bytes that may not be valid
    /// UTF-8.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <param name="alphabet">The alphabet of the random words.</param>
    /// <param name="names">The names.</param>
    /// <returns>The key's bytes.</returns>
    private static byte[] RandomKey(Random random, string[] alphabet, string[] names)
    {
        switch (random.Next(4))
        {
            case 0:
            case 1:
                char[] chars = names[random.Next(names.Length)].ToCharArray();
                for (int i = 0; i < chars.Length; i++)
                {
                    if (random.Next(2) == 0)
                        chars[i] = char.IsUpper(chars[i]) ? char.ToLowerInvariant(chars[i]) : char.ToUpperInvariant(chars[i]);
                }

                return Encoding.UTF8.GetBytes(chars);

            case 2:
                return Encoding.UTF8.GetBytes(RandomWord(random, alphabet));

            default:
                byte[] bytes = new byte[random.Next(1, 5)];
                random.NextBytes(bytes);
                return bytes;
        }
    }

    /// <summary>
    /// Draws a word of one to twelve strings from an alphabet.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <param name="alphabet">The alphabet.</param>
    /// <returns>The word.</returns>
    private static string RandomWord(Random random, string[] alphabet)
    {
        var builder = new StringBuilder();
        int length = 1 + random.Next(12);
        for (int i = 0; i < length; i++)
            builder.Append(alphabet[random.Next(alphabet.Length)]);

        return builder.ToString();
    }
}
