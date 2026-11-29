// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Verifies that <see cref="JsonCompactWriter" /> writes each compact form exactly as writing the string its type's
/// <c>ToString(null, CultureInfo.InvariantCulture)</c> returns wrote it, which is what the converters did before.
/// </summary>
[TestClass]
public partial class JsonCompactWriterTests
{
    /// <summary>The seed of every random sweep, so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>
    /// The writer configurations every form is checked under: no encoder, the default and the relaxed encoders, an
    /// encoder that escapes every character, one that escapes none it need not, one that escapes the characters the
    /// forms are made of, indentation, and writing without validation.
    /// </summary>
    private static readonly (string Name, JsonWriterOptions Options)[] s_writerOptions = CreateWriterOptions();

    /// <summary>
    /// Asserts that <paramref name="actual" /> writes, under every writer configuration, exactly what
    /// <paramref name="expected" /> writes, or throws the same exception.
    /// </summary>
    /// <param name="expected">The reference write, the code the change replaced.</param>
    /// <param name="actual">The write under test.</param>
    /// <param name="label">The value written, named in a failure.</param>
    /// <remarks>
    /// Each write is made twice into an array, so that the state the writer is left in, which decides how the second
    /// value is separated and indented, is compared too.
    /// </remarks>
    internal static void AssertSameOutput(Action<Utf8JsonWriter> expected, Action<Utf8JsonWriter> actual, string label)
    {
        foreach ((string name, JsonWriterOptions options) in s_writerOptions)
        {
            (byte[]? expectedBytes, string? expectedError) = Write(options, expected);
            (byte[]? actualBytes, string? actualError) = Write(options, actual);

            if (expectedError is not null || actualError is not null)
            {
                Assert.AreEqual(expectedError, actualError, $"{label} under {name}");
                continue;
            }

            if (!expectedBytes!.AsSpan().SequenceEqual(actualBytes))
                Assert.Fail($"{label} under {name}: expected {Preview(expectedBytes!)}, actual {Preview(actualBytes!)}");
        }
    }

    /// <summary>
    /// Asserts that writing <paramref name="value" /> with <paramref name="write" /> writes exactly what writing the
    /// string <paramref name="value" />'s <c>ToString(null, CultureInfo.InvariantCulture)</c> returns wrote.
    /// </summary>
    /// <typeparam name="TValue">The type of the value.</typeparam>
    /// <param name="value">The value to write.</param>
    /// <param name="write">The compact writer under test.</param>
    internal static void AssertWritesTextOfToString<TValue>(TValue value, Action<Utf8JsonWriter, TValue> write)
        where TValue : IFormattable =>
        AssertSameOutput(
            writer => writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture)),
            writer => write(writer, value),
            $"{typeof(TValue).Name} {Describe(value)}");

    /// <summary>
    /// Asserts that <paramref name="tryFormat" /> formats the <c>ToString</c> text of <paramref name="value" /> into a
    /// destination of every length from zero to two more than the text's, succeeding exactly when the text fits and
    /// writing nothing it reports otherwise.
    /// </summary>
    /// <param name="value">The value whose compact form is formatted.</param>
    /// <param name="tryFormat">
    /// The formatter under test, given a destination and returning whether it succeeded and the characters it wrote.
    /// </param>
    internal static void AssertTryFormatSucceedsOnlyWhenTheTextFits(IFormattable value, Func<char[], (bool Formatted, int Written)> tryFormat)
    {
        string expected = value.ToString(null, CultureInfo.InvariantCulture);
        for (int length = 0; length <= expected.Length + 2; length++)
        {
            char[] destination = new char[length];
            (bool formatted, int written) = tryFormat(destination);

            Assert.AreEqual(length >= expected.Length, formatted, $"{expected} into {length} characters");
            Assert.AreEqual(formatted ? expected : string.Empty, new string(destination, 0, written), $"{expected} into {length} characters");
        }
    }

    /// <summary>
    /// Returns serializer options with the converters registered under <see cref="NumericsJsonPolicy.Compact" />, one
    /// for the encoder and indentation of each writer configuration.
    /// </summary>
    /// <returns>The options.</returns>
    internal static JsonSerializerOptions[] CompactSerializerOptions() =>
        s_writerOptions
            .Select(setup => new JsonSerializerOptions { Encoder = setup.Options.Encoder, WriteIndented = setup.Options.Indented }.AddNumericsJsonConverters(NumericsJsonPolicy.Compact))
            .ToArray();

    /// <summary>
    /// Returns a short description of <paramref name="value" /> for a failure message.
    /// </summary>
    /// <param name="value">The value to describe.</param>
    /// <returns>The value's invariant text, shortened when it is long, or the exception formatting it throws.</returns>
    internal static string Describe(IFormattable value)
    {
        try
        {
            string text = value.ToString(null, CultureInfo.InvariantCulture);
            return text.Length <= 200 ? text : $"{text[..100]}...({text.Length} characters)";
        }
        catch (Exception ex)
        {
            return $"(ToString throws {ex.GetType().Name})";
        }
    }

    /// <summary>
    /// Returns integers that exercise the edges of formatting: zero, small values, powers of two and of ten and their
    /// neighbors, and the extremes of every built-in integer type.
    /// </summary>
    /// <returns>The integers, each with its negation.</returns>
    internal static BigInteger[] IntegerEdges()
    {
        var values = new HashSet<BigInteger> { 0, 1, 2, 3, 7, 9, 10, 11, 99, 100, 101, 12345, 65535, 65536 };
        for (int bits = 7; bits <= 128; bits++)
        {
            BigInteger power = BigInteger.One << bits;
            values.Add(power);
            values.Add(power - 1);
            values.Add(power + 1);
        }

        for (int digits = 1; digits <= 39; digits++)
        {
            BigInteger power = BigInteger.Pow(10, digits);
            values.Add(power);
            values.Add(power - 1);
            values.Add(power + 1);
        }

        return [.. values, .. values.Select(value => -value)];
    }

    /// <summary>
    /// Returns the distinct values of <typeparamref name="T" /> that <paramref name="integers" /> saturate to.
    /// </summary>
    /// <typeparam name="T">The integer type.</typeparam>
    /// <param name="integers">The integers to convert.</param>
    /// <returns>The values, each once.</returns>
    internal static T[] Saturate<T>(IEnumerable<BigInteger> integers)
        where T : INumberBase<T> =>
        integers.Select(T.CreateSaturating).Distinct().ToArray();

    /// <summary>
    /// Returns integers whose invariant text is around <see cref="JsonCompactWriter.StackBufferLength" /> characters
    /// long, and far longer, with every sign.
    /// </summary>
    /// <returns>The integers.</returns>
    internal static BigInteger[] LongIntegers()
    {
        var values = new List<BigInteger>();
        for (int digits = 55; digits <= 140; digits++)
        {
            BigInteger power = BigInteger.Pow(10, digits - 1);
            values.Add(power);
            values.Add((power * 10) - 1);
            values.Add(-power);
            values.Add(1 - (power * 10));
        }

        for (int bits = 180; bits <= 470; bits++)
        {
            values.Add(BigInteger.One << bits);
            values.Add(-(BigInteger.One << bits));
        }

        values.Add(BigInteger.Pow(7, 5000));
        values.Add(-BigInteger.Pow(3, 20000));
        return [.. values];
    }

    /// <summary>
    /// Returns seeded random integers of up to <paramref name="maxBytes" /> bytes, of either sign.
    /// </summary>
    /// <param name="random">The source of randomness.</param>
    /// <param name="count">The number of integers.</param>
    /// <param name="maxBytes">The largest number of bytes in an integer's two's complement form.</param>
    /// <returns>The integers.</returns>
    internal static BigInteger[] RandomIntegers(Random random, int count, int maxBytes)
    {
        var values = new BigInteger[count];
        for (int i = 0; i < count; i++)
        {
            byte[] bytes = new byte[random.Next(1, maxBytes + 1)];
            random.NextBytes(bytes);
            values[i] = new BigInteger(bytes);
        }

        return values;
    }

    /// <summary>
    /// Returns floating-point values that exercise the edges of formatting: signed zeros, the infinities, NaN, the
    /// extremes, the smallest subnormal, values formatted with an exponent, and values that need every digit.
    /// </summary>
    /// <typeparam name="T">The floating-point type.</typeparam>
    /// <returns>The values, some more than once: removing duplicates would merge the two zeros, which compare equal.</returns>
    internal static T[] FloatingPointEdges<T>()
        where T : IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        double[] doubles = [0.1, 1.0 / 3, 2.0 / 3, 1e15, 1e16, 1e17, 1e21, 1e-5, 1e-6, 1e-7, 123456789012345678, 0.30000000000000004, 65504, 6.1e-5];
        var values = new List<T>
        {
            T.Zero, T.NegativeZero, T.One, T.NegativeOne, T.NaN, T.PositiveInfinity, T.NegativeInfinity, T.MaxValue,
            T.MinValue, T.Epsilon, -T.Epsilon, T.Pi, T.E,
        };
        foreach (double value in doubles)
        {
            values.Add(T.CreateTruncating(value));
            values.Add(T.CreateTruncating(-value));
        }

        return [.. values];
    }

    /// <summary>
    /// Returns seeded random <see cref="double" /> values drawn from every bit pattern, NaNs and subnormals among them.
    /// </summary>
    /// <param name="random">The source of randomness.</param>
    /// <param name="count">The number of values.</param>
    /// <returns>The values.</returns>
    internal static double[] RandomDoubles(Random random, int count)
    {
        var values = new double[count];
        for (int i = 0; i < count; i++)
            values[i] = BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue));

        return values;
    }

    /// <summary>
    /// Returns <see cref="decimal" /> values that exercise the edges of formatting: signed zeros at several scales, the
    /// extremes, and the smallest values of each scale.
    /// </summary>
    /// <returns>The values.</returns>
    internal static decimal[] DecimalEdges()
    {
        var values = new List<decimal> { 0m, 1m, -1m, 1.0m, 1.00m, 0.5m, -0.5m, decimal.MaxValue, decimal.MinValue, 79228162514264337593543950.335m };
        for (byte scale = 0; scale <= 28; scale++)
        {
            values.Add(new decimal(0, 0, 0, false, scale));
            values.Add(new decimal(0, 0, 0, true, scale));
            values.Add(new decimal(1, 0, 0, true, scale));
            values.Add(new decimal(-1, -1, -1, true, scale));
        }

        return [.. values];
    }

    /// <summary>
    /// Returns seeded random <see cref="decimal" /> values with random scales and signs.
    /// </summary>
    /// <param name="random">The source of randomness.</param>
    /// <param name="count">The number of values.</param>
    /// <returns>The values.</returns>
    internal static decimal[] RandomDecimals(Random random, int count)
    {
        var values = new decimal[count];
        for (int i = 0; i < count; i++)
            values[i] = new decimal(random.Next(), random.Next(), random.Next(), random.Next(2) == 0, (byte)random.Next(29));

        return values;
    }

    /// <summary>
    /// Returns <see cref="NFloat" /> values from the <see cref="double" /> edges.
    /// </summary>
    /// <returns>The values.</returns>
    internal static NFloat[] NFloatEdges() =>
        [.. FloatingPointEdges<double>().Select(value => new NFloat(value)), .. FloatingPointEdges<NFloat>()];

    /// <summary>
    /// Creates the writer configurations of <see cref="s_writerOptions" />.
    /// </summary>
    /// <returns>The named configurations.</returns>
    private static (string Name, JsonWriterOptions Options)[] CreateWriterOptions()
    {
        var formCharacters = new TextEncoderSettings(UnicodeRanges.All);
        formCharacters.ForbidCharacters('/', '[', ']', '(', ')', ',', ';', '<', '>', '-', '+', '.', '0', '5', '9', 'E', 'I', 'N', ' ', '∅', '∞');

        return
        [
            ("no encoder", default),
            ("the default encoder", new JsonWriterOptions { Encoder = JavaScriptEncoder.Default }),
            ("the relaxed encoder", new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
            ("an encoder that escapes every character", new JsonWriterOptions { Encoder = JavaScriptEncoder.Create(UnicodeRanges.None) }),
            ("an encoder that allows every range", new JsonWriterOptions { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) }),
            ("an encoder that escapes the forms' characters", new JsonWriterOptions { Encoder = JavaScriptEncoder.Create(formCharacters) }),
            ("indentation", new JsonWriterOptions { Indented = true }),
            ("no validation", new JsonWriterOptions { SkipValidation = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
        ];
    }

    /// <summary>
    /// Writes <paramref name="write" />'s value twice into an array under <paramref name="options" />.
    /// </summary>
    /// <param name="options">The writer configuration.</param>
    /// <param name="write">The write.</param>
    /// <returns>The bytes written, or the type and message of the exception thrown.</returns>
    private static (byte[]? Bytes, string? Error) Write(JsonWriterOptions options, Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        try
        {
            using var writer = new Utf8JsonWriter(buffer, options);
            writer.WriteStartArray();
            write(writer);
            write(writer);
            writer.WriteEndArray();
            writer.Flush();
            return (buffer.WrittenSpan.ToArray(), null);
        }
        catch (Exception ex)
        {
            return (null, $"{ex.GetType().FullName}: {ex.Message}");
        }
    }

    /// <summary>
    /// Returns the start of <paramref name="bytes" /> as text, for a failure message.
    /// </summary>
    /// <param name="bytes">The bytes written.</param>
    /// <returns>The text, shortened when it is long.</returns>
    private static string Preview(byte[] bytes)
    {
        string text = Encoding.UTF8.GetString(bytes);
        return text.Length <= 300 ? text : $"{text[..300]}...({bytes.Length} bytes)";
    }
}
