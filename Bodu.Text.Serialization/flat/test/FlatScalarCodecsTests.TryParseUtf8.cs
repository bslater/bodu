// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecsTests.TryParseUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatScalarCodecsTests
{
    /// <summary>
    /// Byte sequences that are not valid UTF-8: stray continuation bytes, truncated, overlong and surrogate sequences,
    /// code points beyond U+10FFFF, and long runs that a codec decodes through a rented buffer.
    /// </summary>
    private static readonly byte[][] s_invalidUtf8 =
    [
        [0xFF], [0x31, 0xFF], [0xFF, 0x31], [0xC3], [0x31, 0xC3], [0xC0, 0xAF], [0xC1, 0xBF], [0xE0, 0x80, 0xAF],
        [0xED, 0xA0, 0x80], [0xED, 0xBF, 0xBF], [0xF4, 0x90, 0x80, 0x80], [0xF8, 0x88, 0x80, 0x80, 0x80], [0x80], [0xBF, 0x31],
        [0x20, 0xFE, 0x20], [0x74, 0x72, 0x75, 0x65, 0xFF], [0x2D, 0xE2, 0x88], [0x09, 0xC2], [0xE2, 0x80],
        [.. Enumerable.Repeat((byte)0xFF, 200)], [.. Enumerable.Repeat((byte)0x31, 150), 0xFF], [.. Enumerable.Repeat((byte)0x20, 140), 0xC2],
    ];

    /// <summary>
    /// Verifies that every codec, under both policies, parses the UTF-8 encoding of each edge text exactly as it parses
    /// the text, and so as the string codec parses it.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsAnEdgeCase_ShouldParseAsTheTextParses()
    {
        byte[][] inputs = [.. s_edgeTexts.Select(static text => Encoding.UTF8.GetBytes(text))];

        List<string> failures = CheckEveryType(nameof(CheckParseUtf8), [inputs]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the codecs of <see cref="DateTime" /> and <see cref="DateTimeOffset" />, and of their nullable
    /// forms, under both policies, parse the UTF-8 encoding of each date text exactly as the invariant culture's lenient
    /// parser parses the text with <see cref="System.Globalization.DateTimeStyles.RoundtripKind" />, ticks, kind and
    /// offset included, and decline each text that parser rejects.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsADate_ShouldParseAsTheLenientParserParses()
    {
        List<string> failures =
        [
            .. CheckParseUtf8OfDates<DateTime>(), .. CheckParseUtf8OfDates<DateTime?>(),
            .. CheckParseUtf8OfDates<DateTimeOffset>(), .. CheckParseUtf8OfDates<DateTimeOffset?>(),
        ];

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec, under both policies, parses bytes that are not valid UTF-8 exactly as it parses the
    /// text they decode to, each invalid sequence replaced by U+FFFD, as the readers decode the values they return.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenBytesAreNotValidUtf8_ShouldParseAsTheDecodedTextParses()
    {
        List<string> failures = CheckEveryType(nameof(CheckParseUtf8), [s_invalidUtf8]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec, under both policies, parses each sequence of up to two bytes, valid UTF-8 or not,
    /// exactly as it parses the text the bytes decode to.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseUtf8_WhenBytesAreShort_ShouldParseAsTheDecodedTextParses()
    {
        var inputs = new List<byte[]> { Array.Empty<byte>() };
        for (int first = 0; first < 256; first++)
        {
            inputs.Add([(byte)first]);
            for (int second = 0; second < 256; second++)
                inputs.Add([(byte)first, (byte)second]);
        }

        List<string> failures = CheckEveryType(nameof(CheckParseUtf8), [inputs.ToArray()]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Checks that a codec parses each of a set of byte sequences exactly as it parses the text they decode to, and that
    /// a value it parses is the string codec's.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="inputs">The byte sequences.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckParseUtf8<T>(byte[][] inputs)
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (byte[] utf8 in inputs)
            {
                // A text of a time without a date parses to the current date, so a disagreement is checked again once,
                // in case the date changed between the parses.
                if (CheckParseUtf8Once(codec, utf8, policy) is not null && CheckParseUtf8Once(codec, utf8, policy) is { } failure)
                    failures.Add(failure);
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks that a date codec parses the UTF-8 encoding of each date text exactly as the lenient parser parses the
    /// text, and declines each text that parser rejects.
    /// </summary>
    /// <typeparam name="T">
    /// The scalar type of the codec: <see cref="DateTime" />, <see cref="DateTimeOffset" />, or a nullable form of one.
    /// </typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckParseUtf8OfDates<T>()
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (string text in s_dateTexts)
            {
                bool expectedParsed = TryParseDate(text, typeof(T), out object? expected);
                bool parsed = codec.TryParseUtf8(Encoding.UTF8.GetBytes(text), policy, out T value);
                if (parsed != expectedParsed || (expectedParsed && !AreSame(expected, value)))
                    failures.Add($"{typeof(T)} {policy} {Show(text)}: the bytes give {parsed} {ShowValue(value)}, the lenient parser {expectedParsed} {ShowValue(expected)}");
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks once that a codec parses a byte sequence exactly as it parses the text the bytes decode to, and that a value
    /// it parses is the string codec's.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="codec">The codec.</param>
    /// <param name="utf8">The bytes.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>A description of the disagreement, or <see langword="null" /> if there is none.</returns>
    private static string? CheckParseUtf8Once<T>(FlatScalarCodec<T> codec, byte[] utf8, InvariantScalarCodec.Policy policy)
    {
        string decoded = Encoding.UTF8.GetString(utf8);
        bool parsed = codec.TryParseUtf8(utf8, policy, out T value);
        bool parsedText = codec.TryParse(decoded.AsSpan(), policy, out T textValue);
        if (parsed != parsedText || (parsed && !AreSame(textValue, value)))
            return $"{typeof(T)} {policy} {Show(utf8)}: the bytes give {parsed} {ShowValue(value)}, the text {parsedText} {ShowValue(textValue)}";

        if (parsed && (!TryParseWithOracle(decoded, typeof(T), policy, out object? expected) || !AreSame(expected, value)))
            return $"{typeof(T)} {policy} {Show(utf8)}: the codec parses {ShowValue(value)}, the string codec {ShowValue(expected)}";

        return null;
    }

    /// <summary>
    /// Verifies that the codecs of every integer type of at most 64 bits, and of their nullable forms, read the
    /// plainest texts of integers from UTF-8, and texts near them, exactly as each type's own parser reads them with
    /// <see cref="NumberStyles.Integer" /> and the invariant culture: each type's ends and the values either side of
    /// them, every power of ten to 10^19 and the number before it, signs, leading zeros, and the forms the plain path
    /// leaves to the parser.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsAPlainInteger_ShouldParseAsTheTypesParserParses()
    {
        List<string> texts = CreatePlainIntegerTexts(500);
        List<string> failures =
        [
            .. CheckPlainNumbers<sbyte>(texts, NumberStyles.Integer), .. CheckPlainNumbers<byte>(texts, NumberStyles.Integer),
            .. CheckPlainNumbers<short>(texts, NumberStyles.Integer), .. CheckPlainNumbers<ushort>(texts, NumberStyles.Integer),
            .. CheckPlainNumbers<int>(texts, NumberStyles.Integer), .. CheckPlainNumbers<uint>(texts, NumberStyles.Integer),
            .. CheckPlainNumbers<long>(texts, NumberStyles.Integer), .. CheckPlainNumbers<ulong>(texts, NumberStyles.Integer),
        ];

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the codec of <see cref="double" />, and of its nullable form, reads the plainest texts of numbers
    /// from UTF-8, and texts near them, to exactly the bits <see cref="double" />'s own parser reads with
    /// <see cref="NumberStyles.Float" />, <see cref="NumberStyles.AllowThousands" /> and the invariant culture: either
    /// side of 2^53 and of 22 digits after the point, negative zero, the round-trip texts of seeded doubles, and the
    /// forms the plain path leaves to the parser.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsAPlainDouble_ShouldParseAsTheTypesParserParses()
    {
        List<string> failures = CheckPlainNumbers<double>(CreatePlainDoubleTexts(2000), NumberStyles.Float | NumberStyles.AllowThousands);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the codec of <see cref="double" /> reads many seeded decimal texts, with every number of digits
    /// to twenty-five on either side of the point, to exactly the bits the parser reads.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseUtf8_WhenTextIsAPlainDouble_ForAWideSweep_ShouldParseAsTheTypesParserParses()
    {
        List<string> failures = CheckPlainNumbers<double>(CreatePlainDoubleTexts(100_000), NumberStyles.Float | NumberStyles.AllowThousands);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the codec of an enumeration reads each of its names from UTF-8, in its own case and in others, and
    /// the texts near them, as <see cref="Enum.TryParse{TEnum}(ReadOnlySpan{char}, bool, out TEnum)" /> reads them when
    /// it ignores case, for an enumeration whose names differ only in case and for enumerations of thirty-two names,
    /// the most whose names are matched on their bytes, and of thirty-three, whose names are always parsed.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsTheNameOfAnEnumerationValue_ShouldParseAsTheEnumerationParserParses()
    {
        var failures = new List<string>();
        Type[] enums = [typeof(SampleCased), CreateEnumeration("FlatThirtyTwoNames", 32), CreateEnumeration("FlatThirtyThreeNames", 33)];
        MethodInfo check = typeof(FlatScalarCodecsTests).GetMethod(nameof(CheckEnumerationNames), BindingFlags.NonPublic | BindingFlags.Static)!;

        foreach (Type enumeration in enums)
        {
            // Each enumeration is read twice, so that the names the first read keeps serve the second.
            for (int pass = 0; pass < 2; pass++)
                failures.AddRange((List<string>)check.MakeGenericMethod(enumeration).Invoke(null, BindingFlags.DoNotWrapExceptions, null, null, CultureInfo.InvariantCulture)!);
        }

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Checks that the codec of an enumeration reads each of its names, in its own case, in small and capital letters,
    /// and with a byte added or dropped, from UTF-8 as the enumeration parser reads it when it ignores case.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckEnumerationNames<TEnum>()
        where TEnum : struct, Enum
    {
        FlatScalarCodec<TEnum> codec = GetCodec<TEnum>();
        var failures = new List<string>();
        foreach (string name in Enum.GetNames<TEnum>())
        {
            string[] texts = [name, name.ToLowerInvariant(), name.ToUpperInvariant(), " " + name, name + " ", name + "x", name[..^1], name + "," + name];
            foreach (string text in texts)
            {
                bool expectedParsed = Enum.TryParse(text.AsSpan(), ignoreCase: true, out TEnum expected);
                foreach (InvariantScalarCodec.Policy policy in s_policies)
                {
                    bool parsed = codec.TryParseUtf8(Encoding.UTF8.GetBytes(text), policy, out TEnum value);
                    if (parsed != expectedParsed || (parsed && !value.Equals(expected)))
                        failures.Add($"{typeof(TEnum).Name} {policy} {Show(text)}: the codec gives {parsed} {value}, the parser {expectedParsed} {expected}");
                }
            }
        }

        return failures;
    }

    /// <summary>
    /// Creates an enumeration over <see cref="int" /> of a number of names, <c>N00</c> on.
    /// </summary>
    /// <param name="name">The name of the enumeration.</param>
    /// <param name="count">The number of names.</param>
    /// <returns>The enumeration.</returns>
    private static Type CreateEnumeration(string name, int count)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
        EnumBuilder builder = assembly.DefineDynamicModule(name).DefineEnum(name, TypeAttributes.Public, typeof(int));
        for (int i = 0; i < count; i++)
            builder.DefineLiteral("N" + i.ToString("D2", CultureInfo.InvariantCulture), i);

        return builder.CreateType();
    }

    /// <summary>
    /// Checks that a number codec, and the codec of the number's nullable form, read each text from UTF-8 exactly as
    /// the type's own parser reads it.
    /// </summary>
    /// <typeparam name="T">The number type.</typeparam>
    /// <param name="texts">The texts.</param>
    /// <param name="styles">The styles the codec parses the type with.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckPlainNumbers<T>(List<string> texts, NumberStyles styles)
        where T : struct, INumberBase<T>
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        FlatScalarCodec<T?> nullableCodec = GetCodec<T?>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (string text in texts)
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(text);
                bool expectedParsed = T.TryParse(utf8, styles, CultureInfo.InvariantCulture, out T expected);
                bool parsed = codec.TryParseUtf8(utf8, policy, out T value);
                if (parsed != expectedParsed || (parsed && !AreSame(expected, value)))
                    failures.Add($"{typeof(T)} {policy} {Show(text)}: the codec gives {parsed} {ShowValue(value)}, the parser {expectedParsed} {ShowValue(expected)}");

                // An empty text, and under the delimited policy a blank one, is a missing value of the nullable form.
                if (text.Length == 0 || (policy == InvariantScalarCodec.Policy.Delimited && string.IsNullOrWhiteSpace(text)))
                    continue;

                bool nullableParsed = nullableCodec.TryParseUtf8(utf8, policy, out T? nullableValue);
                if (nullableParsed != expectedParsed || (nullableParsed && !AreSame(expected, nullableValue)))
                    failures.Add($"{typeof(T)}? {policy} {Show(text)}: the codec gives {nullableParsed} {ShowValue(nullableValue)}, the parser {expectedParsed} {ShowValue(expected)}");
            }
        }

        return failures;
    }

    /// <summary>
    /// Creates texts of integers: the ends of every integer type and the values either side of them, every power of ten
    /// to 10^19 and the number before it, signs, leading zeros, near misses, and seeded integers of one to twenty digits.
    /// </summary>
    /// <param name="randomCount">The number of seeded integers.</param>
    /// <returns>The texts.</returns>
    private static List<string> CreatePlainIntegerTexts(int randomCount)
    {
        var texts = new List<string>
        {
            string.Empty, "0", "-0", "00", "-00", "007", "-007", "1", "-1", "+1", "+0", " 1", "1 ", "1.0", "1e3", "-", "--1", "1-",
            "1,000", "0x10", "1_0", "١", "１", "999999999999999999", "-999999999999999999", "000000000000000001",
            "-000000000000000001", "0000000000000000001",
        };

        BigInteger[] ends =
        [
            sbyte.MinValue, sbyte.MaxValue, byte.MaxValue, short.MinValue, short.MaxValue, ushort.MaxValue, int.MinValue,
            int.MaxValue, uint.MaxValue, long.MinValue, long.MaxValue, ulong.MaxValue,
        ];

        foreach (BigInteger end in ends)
        {
            for (int delta = -1; delta <= 1; delta++)
                texts.Add((end + delta).ToString(CultureInfo.InvariantCulture));
        }

        BigInteger power = 1;
        for (int exponent = 0; exponent <= 19; exponent++)
        {
            texts.Add(power.ToString(CultureInfo.InvariantCulture));
            texts.Add("-" + power.ToString(CultureInfo.InvariantCulture));
            texts.Add((power - 1).ToString(CultureInfo.InvariantCulture));
            texts.Add("-" + (power - 1).ToString(CultureInfo.InvariantCulture));
            power *= 10;
        }

        var random = new Random(Seed);
        for (int i = 0; i < randomCount; i++)
        {
            int digits = 1 + random.Next(20);
            string number = string.Concat(Enumerable.Range(0, digits).Select(_ => (char)('0' + random.Next(10))));
            texts.Add(random.Next(3) == 0 ? "-" + number : number);
        }

        return texts;
    }

    /// <summary>
    /// Creates texts of floating-point numbers: either side of 2^53 and of 22 digits after the point, negative zero, the
    /// round-trip and fixed-point texts of seeded doubles, near misses, and seeded decimal texts with up to twenty-five
    /// digits on either side of the point.
    /// </summary>
    /// <param name="randomCount">The number of seeded texts of each kind.</param>
    /// <returns>The texts.</returns>
    private static List<string> CreatePlainDoubleTexts(int randomCount)
    {
        var texts = new List<string>
        {
            string.Empty, "0", "-0", "0.0", "-0.0", "00.00", "1.5", "-1.5", "87.125", "0.3125", "12.5", "0.1", "0.2", "0.3",
            "0.30000000000000004", "9007199254740991", "9007199254740992", "9007199254740993", "9007199254740994",
            "-9007199254740993", "900719925474099.2", "900719925474099.3", "0.9007199254740992", "0.9007199254740993",
            "0.0000000000000000000001", "0.00000000000000000000001", "1.0000000000000000000001", "123456789012345678",
            "1234567890123456789", "12345678901234567890", "18446744073709551615", "18446744073709551616", "1e22", "1E+22",
            "10000000000000000000000", "4.9e-324", "1.7976931348623157E+308", ".5", "5.", "1.2.3", "+1.5", " 1.5", "1.5 ",
            "1,000.5", "1_0.5", "NaN", "-NaN", "Infinity", "-Infinity", "∞", "1.5\0", "-", "-.5", "١.5",
        };

        var random = new Random(Seed);
        for (int i = 0; i < randomCount; i++)
        {
            double value = BitConverter.Int64BitsToDouble(random.NextInt64());
            texts.Add(value.ToString("R", CultureInfo.InvariantCulture));
            texts.Add((random.NextDouble() * Math.Pow(10, random.Next(-8, 16))).ToString("F" + random.Next(0, 12), CultureInfo.InvariantCulture));

            int whole = random.Next(1, 20);
            int fraction = random.Next(0, 26);
            string text = string.Concat(Enumerable.Range(0, whole).Select(_ => (char)('0' + random.Next(10))));
            if (fraction > 0)
                text += "." + string.Concat(Enumerable.Range(0, fraction).Select(_ => (char)('0' + random.Next(10))));

            texts.Add(random.Next(3) == 0 ? "-" + text : text);
        }

        return texts;
    }
}
