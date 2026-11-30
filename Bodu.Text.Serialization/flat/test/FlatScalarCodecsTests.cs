// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecsTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for the typed codecs of <see cref="FlatScalarCodecs" />, compiled into the test project of each line
/// format that compiles them, which hold every codec to <see cref="InvariantScalarCodec" />, the string codec whose
/// results the codecs must reproduce.
/// </summary>
/// <remarks>
/// A codec may decline a text, which the binders then convert through the string codec, so a declined text is never a
/// failure; a value a codec parses, and a text it writes, must be exactly the string codec's.
/// </remarks>
[TestClass]
public sealed partial class FlatScalarCodecsTests
{
    /// <summary>The seed of the random values and texts, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>The number of failures a failed test lists in its message.</summary>
    private const int ReportedFailures = 12;

    /// <summary>The two policies the codecs serve.</summary>
    private static readonly InvariantScalarCodec.Policy[] s_policies =
        [InvariantScalarCodec.Policy.Configuration, InvariantScalarCodec.Policy.Delimited];

    /// <summary>
    /// The scalar types under test: every type the string codec maps, the sample enumerations, and the nullable form of
    /// every value type among them.
    /// </summary>
    private static readonly Type[] s_scalarTypes = CreateScalarTypes();

    /// <summary>Texts at the edges of the scalar grammars, and texts no grammar accepts.</summary>
    private static readonly string[] s_edgeTexts = CreateEdgeTexts();

    /// <summary>Texts of dates and times: the round-trip texts the formats write, and texts near them that the lenient parser reads, or rejects, its own way.</summary>
    private static readonly string[] s_dateTexts = CreateDateTexts();

    /// <summary>
    /// Gets the scalar types under test: every type the string codec maps, the sample enumerations, and the nullable form
    /// of every value type among them.
    /// </summary>
    internal static IReadOnlyList<Type> ScalarTypes => s_scalarTypes;

    /// <summary>
    /// Gets texts of dates and times, none of them empty or white space only: the round-trip texts the formats write,
    /// with no zone, with <c>Z</c> and with an offset, and texts near them that the invariant culture's lenient parser
    /// reads, or rejects, its own way.
    /// </summary>
    /// <value>The texts.</value>
    internal static IReadOnlyList<string> DateTexts => s_dateTexts;

    /// <summary>
    /// An enumeration over <see cref="int" /> with a negative member.
    /// </summary>
    private enum SampleMood
    {
        /// <summary>A negative member.</summary>
        Sad = -1,

        /// <summary>The zero member.</summary>
        Calm = 0,

        /// <summary>A positive member.</summary>
        Happy = 1,

        /// <summary>A second positive member.</summary>
        VeryHappy = 2,
    }

    /// <summary>
    /// A flags enumeration over <see cref="byte" />.
    /// </summary>
    [Flags]
    private enum SamplePermissions : byte
    {
        /// <summary>No flag.</summary>
        None = 0,

        /// <summary>The first flag.</summary>
        Read = 1,

        /// <summary>The second flag.</summary>
        Write = 2,

        /// <summary>The third flag.</summary>
        Execute = 4,
    }

    /// <summary>
    /// An enumeration over <see cref="ulong" /> with a member at its largest value.
    /// </summary>
    private enum SampleWide : ulong
    {
        /// <summary>The zero member.</summary>
        Zero = 0,

        /// <summary>The largest member.</summary>
        Max = ulong.MaxValue,
    }

    /// <summary>
    /// An enumeration over <see cref="sbyte" /> with members at both ends of its range.
    /// </summary>
    private enum SampleSigned : sbyte
    {
        /// <summary>The smallest member.</summary>
        Min = sbyte.MinValue,

        /// <summary>The zero member.</summary>
        Zero = 0,

        /// <summary>The largest member.</summary>
        Max = sbyte.MaxValue,
    }

    /// <summary>
    /// An enumeration whose names differ only in case, so that parsing a name while ignoring case gives the first of
    /// them, whichever is written.
    /// </summary>
    private enum SampleCased
    {
        /// <summary>The first spelling.</summary>
        Alpha = 1,

        /// <summary>The second spelling, of the same letters.</summary>
        ALPHA = 2,

        /// <summary>A name of other letters.</summary>
        Beta = 3,
    }

    /// <summary>
    /// Runs a generic check once for every scalar type under test and gathers what each reports.
    /// </summary>
    /// <param name="check">The name of the generic check method, with one type parameter.</param>
    /// <param name="arguments">The arguments of the check.</param>
    /// <returns>The failures every check reported.</returns>
    private static List<string> CheckEveryType(string check, params object[] arguments)
    {
        MethodInfo method = typeof(FlatScalarCodecsTests).GetMethod(check, BindingFlags.NonPublic | BindingFlags.Static)!;
        var failures = new List<string>();
        foreach (Type type in s_scalarTypes)
        {
            var reported = (List<string>)method.MakeGenericMethod(type)
                .Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, arguments, CultureInfo.InvariantCulture)!;
            failures.AddRange(reported);
        }

        return failures;
    }

    /// <summary>
    /// Gets the codec of a scalar type, as a member of that type is given it.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>The codec.</returns>
    private static FlatScalarCodec<T> GetCodec<T>() =>
        FlatScalarCodecs.Get<T>(InvariantScalarCodec.Classify(typeof(T)));

    /// <summary>
    /// Parses a text through the string codec, as the binders' slow path does.
    /// </summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="type">The target type.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="value">The value parsed, or a description of the exception the string codec threw.</param>
    /// <returns><see langword="true" /> if the string codec parsed the text; otherwise, <see langword="false" />.</returns>
    private static bool TryParseWithOracle(string text, Type type, InvariantScalarCodec.Policy policy, out object? value)
    {
        try
        {
            value = InvariantScalarCodec.Parse(text, type, policy);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            value = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Parses a date text as the codecs of <see cref="DateTime" /> and <see cref="DateTimeOffset" /> have always parsed
    /// it: with the invariant culture's lenient parser and <see cref="DateTimeStyles.RoundtripKind" />.
    /// </summary>
    /// <param name="text">The text, which is not empty or white space only.</param>
    /// <param name="type">
    /// The target type: <see cref="DateTime" />, <see cref="DateTimeOffset" />, or a nullable form of one.
    /// </param>
    /// <param name="value">The value parsed, boxed as the type the nullable type makes nullable.</param>
    /// <returns><see langword="true" /> if the lenient parser parsed the text; otherwise, <see langword="false" />.</returns>
    internal static bool TryParseDate(string text, Type type, out object? value)
    {
        if ((Nullable.GetUnderlyingType(type) ?? type) == typeof(DateTime))
        {
            bool parsed = DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dateTime);
            value = dateTime;
            return parsed;
        }

        bool parsedOffset = DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset dateTimeOffset);
        value = dateTimeOffset;
        return parsedOffset;
    }

    /// <summary>
    /// Determines whether two values are the same scalar, comparing what equality overlooks: the bits of a binary
    /// floating-point number, the scale of a decimal, the kind of a date and time, and the offset of an instant.
    /// </summary>
    /// <param name="expected">The expected value.</param>
    /// <param name="actual">The actual value.</param>
    /// <returns><see langword="true" /> if the values are the same; otherwise, <see langword="false" />.</returns>
    internal static bool AreSame(object? expected, object? actual) =>
        (expected, actual) switch
        {
            (null, null) => true,
            (double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b),
            (float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b),
            (Half a, Half b) => BitConverter.HalfToInt16Bits(a) == BitConverter.HalfToInt16Bits(b),
            (decimal a, decimal b) => decimal.GetBits(a).AsSpan().SequenceEqual(decimal.GetBits(b)),
            (DateTime a, DateTime b) => a.Ticks == b.Ticks && a.Kind == b.Kind,
            (DateTimeOffset a, DateTimeOffset b) => a.Ticks == b.Ticks && a.Offset == b.Offset,
            _ => expected?.GetType() == actual?.GetType() && Equals(expected, actual),
        };

    /// <summary>
    /// Describes a text for a failure message, each character outside printable ASCII written as its code point.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The description.</returns>
    internal static string Show(string text)
    {
        var builder = new StringBuilder("\"");
        foreach (char c in text)
        {
            if (c is >= ' ' and <= '~')
                builder.Append(c);
            else
                builder.Append("<U+").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture)).Append('>');
        }

        return builder.Append('"').ToString();
    }

    /// <summary>
    /// Describes a byte sequence for a failure message, in hexadecimal.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The description.</returns>
    private static string Show(byte[] bytes) =>
        "[" + Convert.ToHexString(bytes) + "]";

    /// <summary>
    /// Describes a value for a failure message.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The description.</returns>
    internal static string ShowValue(object? value) =>
        value switch
        {
            null => "null",
            string text => Show(text),
            char c => "'" + Show(c.ToString()) + "'",
            DateTime instant => instant.ToString("O", CultureInfo.InvariantCulture) + " " + instant.Kind,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) + " (" + value.GetType().Name + ")",
            _ => value.ToString() ?? string.Empty,
        };

    /// <summary>
    /// Summarizes a list of failures for an assertion message: their number and the first few.
    /// </summary>
    /// <param name="failures">The failures.</param>
    /// <returns>The summary.</returns>
    private static string Summarize(List<string> failures) =>
        failures.Count + " failure(s) on .NET " + Environment.Version + ":" + Environment.NewLine
        + string.Join(Environment.NewLine, failures.Take(ReportedFailures));

    /// <summary>
    /// Creates a string of UTF-16 code units, so that the tests' sources name each character outside ASCII by its value.
    /// </summary>
    /// <param name="units">The code units.</param>
    /// <returns>The string.</returns>
    private static string U(params int[] units) =>
        new(units.Select(static unit => (char)unit).ToArray());

    /// <summary>
    /// Creates the scalar types under test.
    /// </summary>
    /// <returns>The types.</returns>
    private static Type[] CreateScalarTypes()
    {
        Type[] types =
        [
            .. InvariantScalarCodec.ScalarTypes.OrderBy(static type => type.FullName, StringComparer.Ordinal),
            typeof(SampleMood), typeof(SamplePermissions), typeof(SampleWide), typeof(SampleSigned), typeof(SampleCased),
        ];

        return [.. types, .. types.Where(static type => type.IsValueType).Select(static type => typeof(Nullable<>).MakeGenericType(type))];
    }

    /// <summary>
    /// Creates the edge texts.
    /// </summary>
    /// <returns>The texts.</returns>
    private static string[] CreateEdgeTexts()
    {
        string[] ascii =
        [
            string.Empty, " ", "  ", "\t", "\r\n", "\v\f", "\0", "0", "-0", "+0", "00", "1", "-1", "+1", " 1", "1 ", "\t1\n", "1\0",
            "\01", "1\0\0", "1 \0", "- 1", "1,000", "1,0", ",1", "1.5", "-1.5", "1.", ".5", ".", "-", "+", "1e3", "1E+3", "1e-3",
            "e3", "1e", "0x10", "1_000", "(1)", "1-", "$1", "Infinity", "-Infinity", "+Infinity", "infinity", "INFINITY", "NaN",
            "nan", "-NaN", "true", "True", "TRUE", " true ", "false", "False", "\0true", "true\0", "yes", "t", "1/2/2003",
            "2/1/2003 4:05:06 PM", "2003-02-01", "2003-02-01T04:05:06", "2003-02-01T04:05:06Z", "2003-02-01T04:05:06.1234567Z",
            "2003-02-01T04:05:06.1234567+10:00", "2003-02-01T04:05:06.1234567-00:30", "2003-02-01 04:05:06Z",
            "9999-12-31T23:59:59.9999999", "0001-01-01T00:00:00.0000000+14:00", "2003-02-30", "Sat, 01 Feb 2003 04:05:06 GMT",
            "04:05", "04:05:06", "23:59:59.9999999", "24:00", "1.02:03:04.5", "-1.02:03:04.5", "1:2:3", "10675199.02:48:05.4775807",
            "10675199.02:48:05.4775808", "-10675199.02:48:05.4775808", "00000000-0000-0000-0000-000000000000",
            "{00000000-0000-0000-0000-000000000001}", "(00000000-0000-0000-0000-000000000002)", "000000000000000000000000000000ff",
            "{0x00000000,0x0000,0x0000,{0x00,0x00,0x00,0x00,0x00,0x00,0x00,0x03}}", "Calm", "calm", "CALM", " Happy ", "Happy,Sad",
            "Happy, Sad", "Read, Write", "read,execute", "Max", "max", "Min", "Zero", "1, 2", "Unknown", "Alpha", "ALPHA", "alpha",
            "aLpHa", "Beta", "Alpha,Beta", "-3", "127", "128",
            "-128", "-129", "255", "256", "32767", "32768", "-32769", "65504", "65519", "65520", "65535", "65536", "2147483647",
            "2147483648", "-2147483649", "4294967295", "4294967296", "9223372036854775807", "9223372036854775808",
            "-9223372036854775809", "18446744073709551615", "18446744073709551616", "170141183460469231731687303715884105727",
            "170141183460469231731687303715884105728", "340282366920938463463374607431768211455",
            "340282366920938463463374607431768211456", "3.4028235E+38", "3.5E+38", "1.7976931348623157E+308", "1.8E+308",
            "4.9E-324", "1E-400", "79228162514264337593543950335", "79228162514264337593543950336",
            "0.0000000000000000000000000001", "0.00000000000000000000000000001", "1.00", "-0.0", "a", "ab",
            "http://example.com/a b?c=d", "rel/path", "file:///tmp/x", "//host", "?", "#",
        ];

        string[] other =
        [
            U(0xA0), U(0xA0) + "1", "1" + U(0xA0), U(0x2028), U(0x85), U(0x85) + "1", U(0xFEFF) + "1", U(0x661), U(0xFF11),
            U(0x221E), "-" + U(0x221E), U(0x2212) + "1", U(0xE9), "Calm" + U(0x301), U(0xFFFD), U(0xD800), U(0xDC00),
            U(0xD83D, 0xDE00), "1" + U(0x200B), U(0x3000) + "1", U(0x130), U(0x131), U(0x212A),
        ];

        string[] longer =
        [
            new string('7', 150), " " + new string('0', 140) + "1", new string(' ', 200), new string('\t', 129) + "true",
            string.Concat(Enumerable.Repeat("Happy,", 30)) + "Sad", new string(' ', 130) + U(0xA0), U(0xE9) + new string('1', 140),
        ];

        return [.. ascii, .. other, .. longer];
    }

    /// <summary>
    /// Creates the date texts.
    /// </summary>
    /// <returns>The texts.</returns>
    private static string[] CreateDateTexts()
    {
        string[] stems =
        [
            "2025-04-01T09:30:15", "2026-02-03T04:05:06.1", "2026-02-03T04:05:06.12", "2026-02-03T04:05:06.123",
            "2026-02-03T04:05:06.1234", "2026-02-03T04:05:06.12345", "2026-02-03T04:05:06.123456", "2026-02-03T04:05:06.1234567",
            "2026-02-03T04:05:06.0000000", "2026-02-03T04:05:06.9999999", "2026-02-03T04:05:06.12345678",
            "2024-02-29T23:59:59.9999999", "2023-02-28T00:00:00", "2000-02-29T12:00:00", "2400-02-29T12:00:00",
            "0002-01-01T00:00:00", "0050-06-15T12:00:00", "0999-12-31T23:59:59", "9998-12-31T23:59:59.9999999",
            "0001-01-01T00:00:00", "9999-12-31T23:59:59.9999999",
        ];

        string[] zones = ["", "Z", "+00:00", "-00:00", "+10:00", "-09:30", "+05:45", "+14:00", "-14:00"];

        string[] other =
        [
            "1900-02-29T00:00:00", "2023-02-29T00:00:00Z", "2100-02-29T00:00:00", "2026-04-31T04:05:06", "2026-13-03T04:05:06",
            "2026-00-10T04:05:06", "2026-02-00T04:05:06", "0000-01-01T00:00:00", "2026-02-03T24:00:00", "2026-02-03T23:60:00",
            "2026-02-03T23:59:60Z", "2026-02-03t04:05:06Z", "2026-02-03T04:05:06z", "2026-02-03 04:05:06Z",
            "2026-02-03T04:05:06+14:01", "2026-02-03T04:05:06+15:00", "2026-02-03T04:05:06+10:60", "2026-02-03T04:05:06+1000",
            "2026-02-03T04:05:06+10", "2026-02-03T04:05:06+10:00:00", "2026-02-03T04:05:06.", "2026-02-03T04:05:06,5Z",
            "2026-02-03T04:05:06.5.5", "2026-02-03T04:05:06Z+10:00", "2026-02-03T04:05", "2026-02-03T4:05:06", "2026-2-03T04:05:06",
            "26-02-03T04:05:06", "+2026-02-03T04:05:06", "2026-02-03", "2026-02-03T04:05:06 Z", " 2026-02-03T04:05:06Z",
            "2026-02-03T04:05:06Z ", "2026/02/03T04:05:06", "2026-02-03T04:05:06" + U(0x2212) + "05:00", U(0xFF12) + "026-02-03T04:05:06",
            U(0x662) + "026-02-03T04:05:06", "2026-02-03T04:05:06" + U(0xFF3A), "2026-02-03T04:05:06" + U(0xA0), "Sat, 01 Feb 2003 04:05:06 GMT",
        ];

        return [.. stems.SelectMany(stem => zones.Select(zone => stem + zone)), .. other];
    }

    /// <summary>
    /// Creates every text of up to four characters over alphabets that the scalar grammars share: each character of
    /// ASCII and a few beyond it, pairs over a larger alphabet, and triples and quadruples over smaller ones.
    /// </summary>
    /// <returns>The texts.</returns>
    private static string[] CreateShortTexts()
    {
        var texts = new List<string> { string.Empty };
        for (int c = 0; c < 0x80; c++)
            texts.Add(((char)c).ToString());

        foreach (int c in new[] { 0x85, 0xA0, 0xE9, 0x130, 0x131, 0x212A, 0x2028, 0x3000, 0xFEFF, 0x661, 0xFF11, 0xFFFD, 0xD800, 0xDC00 })
            texts.Add(((char)c).ToString());

        AddCombinations(texts, "019-+.,eExaAfFnNtTiI:/Z\t\0 " + U(0xA0), 2);
        AddCombinations(texts, "01-+.,e:\t a" + U(0xA0), 3);
        AddCombinations(texts, "01-.,: e", 4);
        return [.. texts];
    }

    /// <summary>
    /// Creates random texts of up to 24 characters, drawn mostly from the characters the scalar grammars read.
    /// </summary>
    /// <param name="count">The number of texts.</param>
    /// <returns>The texts.</returns>
    private static string[] CreateRandomTexts(int count)
    {
        var random = new Random(Seed);
        string[] texts = new string[count];
        for (int i = 0; i < texts.Length; i++)
            texts[i] = RandomText(random, 24);

        return texts;
    }

    /// <summary>
    /// Adds every text of a given length over an alphabet.
    /// </summary>
    /// <param name="texts">The list the texts are added to.</param>
    /// <param name="alphabet">The alphabet.</param>
    /// <param name="length">The length of each text.</param>
    private static void AddCombinations(List<string> texts, string alphabet, int length)
    {
        char[] chars = new char[length];
        int total = 1;
        for (int i = 0; i < length; i++)
            total *= alphabet.Length;

        for (int n = 0; n < total; n++)
        {
            int rest = n;
            for (int i = 0; i < length; i++)
            {
                chars[i] = alphabet[rest % alphabet.Length];
                rest /= alphabet.Length;
            }

            texts.Add(new string(chars));
        }
    }

    /// <summary>
    /// Creates a random text: mostly characters of the scalar grammars, with controls, characters beyond ASCII, and
    /// lone surrogates among them.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <param name="maxLength">The greatest length of the text.</param>
    /// <returns>The text.</returns>
    private static string RandomText(Random random, int maxLength)
    {
        const string Symbols = "0123456789+-.,eE:/ TZtrufalsxXnNIy_()$\t";
        char[] chars = new char[random.Next(maxLength + 1)];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = random.Next(10) switch
            {
                0 => (char)random.Next(0x80),
                1 => (char)random.Next(0x80, 0x10000),
                _ => Symbols[random.Next(Symbols.Length)],
            };
        }

        return new string(chars);
    }

    /// <summary>
    /// Creates values of a scalar type for the format tests: the type's edge values and random values drawn from a
    /// generator seeded by the type, and for a nullable type also <see langword="null" />.
    /// </summary>
    /// <param name="type">The scalar type.</param>
    /// <param name="randomCount">The number of random values.</param>
    /// <returns>The values, boxed.</returns>
    internal static List<object?> CreateValues(Type type, int randomCount)
    {
        var values = new List<object?>();
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            values.Add(null);
            values.AddRange(CreateValues(underlying, randomCount));
            return values;
        }

        var random = new Random(Seed + Array.IndexOf(s_scalarTypes, type));
        if (type.IsEnum)
        {
            foreach (object value in Enum.GetValues(type))
                values.Add(value);

            for (int i = 0; i < randomCount; i++)
                values.Add(Enum.ToObject(type, random.Next(4) == 0 ? random.Next(-3, 10) : random.NextInt64(long.MinValue, long.MaxValue)));

            return values;
        }

        values.AddRange(EdgeValues(type));
        for (int i = 0; i < randomCount; i++)
            values.Add(RandomValue(type, random));

        return values;
    }

    /// <summary>
    /// Gets the edge values of a scalar type: the ends of its range, zeros and units, and the values a format treats
    /// specially.
    /// </summary>
    /// <param name="type">The scalar type, not nullable and not an enumeration.</param>
    /// <returns>The values, boxed.</returns>
    private static object?[] EdgeValues(Type type)
    {
        if (type == typeof(string))
            return [null, string.Empty, " ", "a", "line\nfeed", "x=y", U(0xE9), U(0xD800), U(0xD83D, 0xDE00), new string('w', 100)];

        if (type == typeof(bool))
            return [false, true];

        if (type == typeof(char))
            return ['\0', ' ', 'a', '"', (char)0x7F, (char)0x80, (char)0xE9, (char)0xD800, (char)0xFFFF];

        if (type == typeof(sbyte))
            return [sbyte.MinValue, (sbyte)-1, (sbyte)0, (sbyte)1, sbyte.MaxValue];

        if (type == typeof(byte))
            return [byte.MinValue, (byte)1, byte.MaxValue];

        if (type == typeof(short))
            return [short.MinValue, (short)-1, (short)0, short.MaxValue];

        if (type == typeof(ushort))
            return [ushort.MinValue, ushort.MaxValue];

        if (type == typeof(int))
            return [int.MinValue, -1, 0, 1, int.MaxValue];

        if (type == typeof(uint))
            return [uint.MinValue, uint.MaxValue];

        if (type == typeof(long))
            return [long.MinValue, -1L, 0L, long.MaxValue];

        if (type == typeof(ulong))
            return [ulong.MinValue, ulong.MaxValue];

        if (type == typeof(float))
        {
            return
            [
                0f, -0f, 1f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, float.MinValue,
                float.Epsilon, 1e20f, 0.1f, 16777217f,
            ];
        }

        if (type == typeof(double))
        {
            return
            [
                0.0, -0.0, 1.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.MinValue,
                double.Epsilon, 1e20, 1e21, 1e-7, 0.1, 123456789.125,
            ];
        }

        if (type == typeof(decimal))
            return [0m, 0.00m, -0.0m, 1m, -1m, decimal.MaxValue, decimal.MinValue, 0.1m, 1.2345678901234567890123456789m];

        if (type == typeof(nint))
            return [nint.MinValue, (nint)(-1), (nint)0, nint.MaxValue];

        if (type == typeof(nuint))
            return [nuint.MinValue, nuint.MaxValue];

        if (type == typeof(Int128))
            return [Int128.MinValue, Int128.NegativeOne, Int128.Zero, Int128.MaxValue];

        if (type == typeof(UInt128))
            return [UInt128.MinValue, UInt128.MaxValue];

        if (type == typeof(Half))
        {
            return
            [
                Half.Zero, Half.NegativeZero, Half.One, Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity, Half.MaxValue,
                Half.MinValue, Half.Epsilon,
            ];
        }

        if (type == typeof(BigInteger))
            return [BigInteger.Zero, BigInteger.MinusOne, BigInteger.Pow(2, 64), -BigInteger.Pow(7, 200)];

        if (type == typeof(Guid))
            return [Guid.Empty, new Guid("0f8fad5b-d9cb-469f-a165-70867728950e")];

        if (type == typeof(DateTime))
        {
            return
            [
                DateTime.MinValue, DateTime.MaxValue, DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc),
                DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc), DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Local),
                new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddTicks(1234567), new DateTime(2026, 7, 8, 9, 10, 11, DateTimeKind.Local),
            ];
        }

        if (type == typeof(DateTimeOffset))
        {
            return
            [
                DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new DateTimeOffset(2025, 4, 1, 9, 30, 15, TimeSpan.FromHours(10)),
                new DateTimeOffset(2025, 4, 1, 9, 30, 15, TimeSpan.FromMinutes(-30)).AddTicks(1),
            ];
        }

        if (type == typeof(DateOnly))
            return [DateOnly.MinValue, DateOnly.MaxValue, new DateOnly(2024, 2, 29)];

        if (type == typeof(TimeOnly))
            return [TimeOnly.MinValue, TimeOnly.MaxValue, new TimeOnly(12, 0)];

        if (type == typeof(TimeSpan))
            return [TimeSpan.MinValue, TimeSpan.MaxValue, TimeSpan.Zero, TimeSpan.FromTicks(-1), new TimeSpan(1, 2, 3, 4, 5)];

        if (type == typeof(Uri))
        {
            return
            [
                null, new Uri("http://example.com/a b?c=d"), new Uri("rel/path", UriKind.Relative), new Uri("file:///tmp/x y"),
                new Uri("http://" + U(0xFC) + "n.example/" + U(0xF6)), new Uri("mailto:a@b.c"),
            ];
        }

        throw new ArgumentOutOfRangeException(nameof(type));
    }

    /// <summary>
    /// Creates a random value of a scalar type.
    /// </summary>
    /// <param name="type">The scalar type, not nullable and not an enumeration.</param>
    /// <param name="random">The random generator.</param>
    /// <returns>The value, boxed.</returns>
    private static object RandomValue(Type type, Random random)
    {
        if (type == typeof(string))
            return RandomText(random, 12);

        if (type == typeof(bool))
            return random.Next(2) == 0;

        if (type == typeof(char))
            return (char)random.Next(0x10000);

        if (type == typeof(sbyte))
            return (sbyte)random.Next();

        if (type == typeof(byte))
            return (byte)random.Next();

        if (type == typeof(short))
            return (short)random.Next();

        if (type == typeof(ushort))
            return (ushort)random.Next();

        if (type == typeof(int))
            return random.Next(int.MinValue, int.MaxValue);

        if (type == typeof(uint))
            return (uint)random.NextInt64();

        if (type == typeof(long))
            return NextLong(random);

        if (type == typeof(ulong))
            return (ulong)NextLong(random);

        if (type == typeof(float))
            return BitConverter.Int32BitsToSingle(random.Next(int.MinValue, int.MaxValue));

        if (type == typeof(double))
            return BitConverter.Int64BitsToDouble(NextLong(random));

        if (type == typeof(decimal))
        {
            return new decimal(
                random.Next(int.MinValue, int.MaxValue), random.Next(int.MinValue, int.MaxValue), random.Next(int.MinValue, int.MaxValue), random.Next(2) == 0, (byte)random.Next(29));
        }

        if (type == typeof(nint))
            return (nint)NextLong(random);

        if (type == typeof(nuint))
            return (nuint)(ulong)NextLong(random);

        if (type == typeof(Int128))
            return new Int128((ulong)NextLong(random), (ulong)NextLong(random));

        if (type == typeof(UInt128))
            return new UInt128((ulong)NextLong(random), (ulong)NextLong(random));

        if (type == typeof(Half))
            return BitConverter.Int16BitsToHalf((short)random.Next());

        if (type == typeof(BigInteger))
        {
            return random.Next(3) switch
            {
                0 => new BigInteger(NextLong(random)),
                1 => BigInteger.Pow(-7, random.Next(200)),
                _ => new BigInteger(NextLong(random)) * NextLong(random) * NextLong(random),
            };
        }

        if (type == typeof(Guid))
        {
            byte[] bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        }

        if (type == typeof(DateTime))
            return new DateTime(random.NextInt64(DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks + 1), (DateTimeKind)random.Next(3));

        if (type == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(
                random.NextInt64(DateTime.MinValue.Ticks + TimeSpan.TicksPerDay, DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay), TimeSpan.FromMinutes(random.Next(-840, 841)));
        }

        if (type == typeof(DateOnly))
            return DateOnly.FromDayNumber(random.Next(DateOnly.MaxValue.DayNumber + 1));

        if (type == typeof(TimeOnly))
            return new TimeOnly(random.NextInt64(TimeOnly.MaxValue.Ticks + 1));

        if (type == typeof(TimeSpan))
            return new TimeSpan(NextLong(random));

        if (type == typeof(Uri))
            return EdgeValues(type)[1 + random.Next(5)]!;

        throw new ArgumentOutOfRangeException(nameof(type));
    }

    /// <summary>
    /// Draws a random <see cref="long" /> from its whole range.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <returns>The value.</returns>
    private static long NextLong(Random random) =>
        random.NextInt64(long.MinValue, long.MaxValue);
}
