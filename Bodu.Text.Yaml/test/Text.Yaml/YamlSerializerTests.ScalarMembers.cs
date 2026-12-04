// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.ScalarMembers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies how members of the scalar types the library's converters write in one call of the writer - strings,
/// Booleans, doubles, integers of at most 64 bits, and the nullable forms of those value types - are written: at the
/// bounds of every type, when null, under every ignore condition, under a converter of the caller's for the type or
/// for the member, and with keys of every length, pinned to the text and the destination calls the serializer has
/// always written.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>The number of seeded values whose destination calls are pinned.</summary>
    private const int ScalarMemberSeedCount = 300;

    /// <summary>The digest of the transcripts of the seeded values written under every option set.</summary>
    private const string ScalarMemberTranscriptDigest = "7209C272B9FC2D97C794B9AD00AA02B8";

    /// <summary>
    /// Verifies that members holding the bounds of every directly written scalar type are written as they always have
    /// been.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenScalarMembersHoldTheirBounds_ShouldWriteThePinnedText()
    {
        string expected =
            "Text: \"\"\n" +
            "Int32: -2147483648\n" +
            "Int64: -9223372036854775808\n" +
            "Int16: -32768\n" +
            "SByte: -128\n" +
            "UInt32: 0\n" +
            "UInt16: 0\n" +
            "Byte: 0\n" +
            "Flag: false\n" +
            "Real: -.inf\n" +
            "MaybeInt32: -2147483648\n" +
            "MaybeInt64: -9223372036854775808\n" +
            "MaybeInt16: -32768\n" +
            "MaybeSByte: -128\n" +
            "MaybeUInt32: 0\n" +
            "MaybeUInt16: 0\n" +
            "MaybeByte: 0\n" +
            "MaybeFlag: true\n" +
            "MaybeReal: -1.7976931348623157E+308\n" +
            "UInt64: 0\n" +
            "Single: -3.4028234663852886E+38\n" +
            "Text: \"text: \\\"quoted\\\"\"\n" +
            "Int32: 2147483647\n" +
            "Int64: 9223372036854775807\n" +
            "Int16: 32767\n" +
            "SByte: 127\n" +
            "UInt32: 4294967295\n" +
            "UInt16: 65535\n" +
            "Byte: 255\n" +
            "Flag: true\n" +
            "Real: .nan\n" +
            "MaybeInt32: 2147483647\n" +
            "MaybeInt64: 9223372036854775807\n" +
            "MaybeInt16: 32767\n" +
            "MaybeSByte: 127\n" +
            "MaybeUInt32: 4294967295\n" +
            "MaybeUInt16: 65535\n" +
            "MaybeByte: 255\n" +
            "MaybeFlag: false\n" +
            "MaybeReal: 5E-324\n" +
            "UInt64: 18446744073709551615\n" +
            "Single: 3.4028234663852886E+38\n";

        Assert.AreEqual(expected, YamlSerializer.Serialize(ScalarMemberModel.Bounds(minimum: true)) + YamlSerializer.Serialize(ScalarMemberModel.Bounds(minimum: false)));
    }

    /// <summary>
    /// Verifies that nullable scalar members that are null are written as the null scalar, or omitted under the ignore
    /// conditions that omit a null.
    /// </summary>
    /// <param name="condition">The serializer-wide ignore condition.</param>
    /// <param name="expected">The text written.</param>
    [TestMethod]
    [DataRow(IgnoreCondition.Never, "Text: null\nInt32: 0\nInt64: 0\nInt16: 0\nSByte: 0\nUInt32: 0\nUInt16: 0\nByte: 0\nFlag: false\nReal: 0.0\nMaybeInt32: null\nMaybeInt64: null\nMaybeInt16: null\nMaybeSByte: null\nMaybeUInt32: null\nMaybeUInt16: null\nMaybeByte: null\nMaybeFlag: null\nMaybeReal: null\nUInt64: 0\nSingle: 0.0\n")]
    [DataRow(IgnoreCondition.WhenWritingNull, "Int32: 0\nInt64: 0\nInt16: 0\nSByte: 0\nUInt32: 0\nUInt16: 0\nByte: 0\nFlag: false\nReal: 0.0\nUInt64: 0\nSingle: 0.0\n")]
    [DataRow(IgnoreCondition.WhenWritingDefault, "{}\n")]
    public void Serialize_WhenNullableScalarMembersAreNull_ShouldWriteThePinnedText(IgnoreCondition condition, string expected)
    {
        var options = new YamlSerializerOptions { DefaultIgnoreCondition = condition };

        Assert.AreEqual(expected, YamlSerializer.Serialize(new ScalarMemberModel(), options));
    }

    /// <summary>
    /// Verifies that a converter of the caller's registered for each directly written scalar type writes the members of
    /// that type, nullable ones included, in place of the library's converter.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallerConvertersHandleTheScalarTypes_ShouldWriteThroughThem()
    {
        var options = new YamlSerializerOptions();
        foreach (YamlConverter converter in TaggingConverter.ForEveryScalarType())
            options.Converters.Add(converter);

        string actual = YamlSerializer.Serialize(ScalarMemberModel.Bounds(minimum: false), options);

        Assert.AreEqual(
            "Text: \"string text: \\\"quoted\\\"\"\n" +
            "Int32: int32 2147483647\n" +
            "Int64: int64 9223372036854775807\n" +
            "Int16: int16 32767\n" +
            "SByte: sbyte 127\n" +
            "UInt32: uint32 4294967295\n" +
            "UInt16: uint16 65535\n" +
            "Byte: byte 255\n" +
            "Flag: boolean True\n" +
            "Real: double NaN\n" +
            "MaybeInt32: int32 2147483647\n" +
            "MaybeInt64: int64 9223372036854775807\n" +
            "MaybeInt16: int16 32767\n" +
            "MaybeSByte: sbyte 127\n" +
            "MaybeUInt32: uint32 4294967295\n" +
            "MaybeUInt16: uint16 65535\n" +
            "MaybeByte: byte 255\n" +
            "MaybeFlag: boolean False\n" +
            "MaybeReal: double 5E-324\n" +
            "UInt64: 18446744073709551615\n" +
            "Single: 3.4028234663852886E+38\n",
            actual);
    }

    /// <summary>
    /// Verifies that a converter named on a member of a directly written scalar type writes that member, and only it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenScalarMemberNamesAConverter_ShouldWriteThroughIt()
    {
        var value = new AttributedScalarMembers { Tagged = 5, Plain = 5, TaggedText = "t", PlainText = "t" };

        Assert.AreEqual("Tagged: int32 5\nPlain: 5\nTaggedText: string t\nPlainText: t\n", YamlSerializer.Serialize(value));
    }

    /// <summary>
    /// Verifies that members whose keys are of every length a key is copied in, and beyond, are written under their
    /// keys.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberKeysAreOfEveryLength_ShouldWriteEachKey()
    {
        string expected = string.Concat(Enumerable.Range(1, KeyLengthMembers.Count).Select(length =>
            new string((char)('a' + ((length - 1) % 26)), length) + ": " + length.ToString(CultureInfo.InvariantCulture) + "\n"));

        Assert.AreEqual(expected, YamlSerializer.Serialize(KeyLengthMembers.Create()));
    }

    /// <summary>
    /// Verifies that members whose keys are of every length a key is copied in, and beyond, are written under their keys
    /// in objects nested in a sequence and in a mapping, at the indentation of each.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenNestedMemberKeysAreOfEveryLength_ShouldWriteThePinnedText()
    {
        var value = new KeyLengthHolder { Items = [KeyLengthMembers.Create(), KeyLengthMembers.Create()], Map = new() { ["m"] = KeyLengthMembers.Create() } };

        Assert.AreEqual(
            "Items:\n" +
            "  -\n" +
            "    a: 1\n" +
            "    bb: 2\n" +
            "    ccc: 3\n" +
            "    dddd: 4\n" +
            "    eeeee: 5\n" +
            "    ffffff: 6\n" +
            "    ggggggg: 7\n" +
            "    hhhhhhhh: 8\n" +
            "    iiiiiiiii: 9\n" +
            "    jjjjjjjjjj: 10\n" +
            "    kkkkkkkkkkk: 11\n" +
            "    llllllllllll: 12\n" +
            "    mmmmmmmmmmmmm: 13\n" +
            "    nnnnnnnnnnnnnn: 14\n" +
            "    ooooooooooooooo: 15\n" +
            "    pppppppppppppppp: 16\n" +
            "    qqqqqqqqqqqqqqqqq: 17\n" +
            "    rrrrrrrrrrrrrrrrrr: 18\n" +
            "    sssssssssssssssssss: 19\n" +
            "    tttttttttttttttttttt: 20\n" +
            "    uuuuuuuuuuuuuuuuuuuuu: 21\n" +
            "    vvvvvvvvvvvvvvvvvvvvvv: 22\n" +
            "    wwwwwwwwwwwwwwwwwwwwwww: 23\n" +
            "    xxxxxxxxxxxxxxxxxxxxxxxx: 24\n" +
            "    yyyyyyyyyyyyyyyyyyyyyyyyy: 25\n" +
            "    zzzzzzzzzzzzzzzzzzzzzzzzzz: 26\n" +
            "    aaaaaaaaaaaaaaaaaaaaaaaaaaa: 27\n" +
            "    bbbbbbbbbbbbbbbbbbbbbbbbbbbb: 28\n" +
            "    ccccccccccccccccccccccccccccc: 29\n" +
            "    dddddddddddddddddddddddddddddd: 30\n" +
            "    eeeeeeeeeeeeeeeeeeeeeeeeeeeeeee: 31\n" +
            "    ffffffffffffffffffffffffffffffff: 32\n" +
            "    ggggggggggggggggggggggggggggggggg: 33\n" +
            "    hhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhh: 34\n" +
            "    iiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiii: 35\n" +
            "  -\n" +
            "    a: 1\n" +
            "    bb: 2\n" +
            "    ccc: 3\n" +
            "    dddd: 4\n" +
            "    eeeee: 5\n" +
            "    ffffff: 6\n" +
            "    ggggggg: 7\n" +
            "    hhhhhhhh: 8\n" +
            "    iiiiiiiii: 9\n" +
            "    jjjjjjjjjj: 10\n" +
            "    kkkkkkkkkkk: 11\n" +
            "    llllllllllll: 12\n" +
            "    mmmmmmmmmmmmm: 13\n" +
            "    nnnnnnnnnnnnnn: 14\n" +
            "    ooooooooooooooo: 15\n" +
            "    pppppppppppppppp: 16\n" +
            "    qqqqqqqqqqqqqqqqq: 17\n" +
            "    rrrrrrrrrrrrrrrrrr: 18\n" +
            "    sssssssssssssssssss: 19\n" +
            "    tttttttttttttttttttt: 20\n" +
            "    uuuuuuuuuuuuuuuuuuuuu: 21\n" +
            "    vvvvvvvvvvvvvvvvvvvvvv: 22\n" +
            "    wwwwwwwwwwwwwwwwwwwwwww: 23\n" +
            "    xxxxxxxxxxxxxxxxxxxxxxxx: 24\n" +
            "    yyyyyyyyyyyyyyyyyyyyyyyyy: 25\n" +
            "    zzzzzzzzzzzzzzzzzzzzzzzzzz: 26\n" +
            "    aaaaaaaaaaaaaaaaaaaaaaaaaaa: 27\n" +
            "    bbbbbbbbbbbbbbbbbbbbbbbbbbbb: 28\n" +
            "    ccccccccccccccccccccccccccccc: 29\n" +
            "    dddddddddddddddddddddddddddddd: 30\n" +
            "    eeeeeeeeeeeeeeeeeeeeeeeeeeeeeee: 31\n" +
            "    ffffffffffffffffffffffffffffffff: 32\n" +
            "    ggggggggggggggggggggggggggggggggg: 33\n" +
            "    hhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhh: 34\n" +
            "    iiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiii: 35\n" +
            "Map:\n" +
            "  m:\n" +
            "    a: 1\n" +
            "    bb: 2\n" +
            "    ccc: 3\n" +
            "    dddd: 4\n" +
            "    eeeee: 5\n" +
            "    ffffff: 6\n" +
            "    ggggggg: 7\n" +
            "    hhhhhhhh: 8\n" +
            "    iiiiiiiii: 9\n" +
            "    jjjjjjjjjj: 10\n" +
            "    kkkkkkkkkkk: 11\n" +
            "    llllllllllll: 12\n" +
            "    mmmmmmmmmmmmm: 13\n" +
            "    nnnnnnnnnnnnnn: 14\n" +
            "    ooooooooooooooo: 15\n" +
            "    pppppppppppppppp: 16\n" +
            "    qqqqqqqqqqqqqqqqq: 17\n" +
            "    rrrrrrrrrrrrrrrrrr: 18\n" +
            "    sssssssssssssssssss: 19\n" +
            "    tttttttttttttttttttt: 20\n" +
            "    uuuuuuuuuuuuuuuuuuuuu: 21\n" +
            "    vvvvvvvvvvvvvvvvvvvvvv: 22\n" +
            "    wwwwwwwwwwwwwwwwwwwwwww: 23\n" +
            "    xxxxxxxxxxxxxxxxxxxxxxxx: 24\n" +
            "    yyyyyyyyyyyyyyyyyyyyyyyyy: 25\n" +
            "    zzzzzzzzzzzzzzzzzzzzzzzzzz: 26\n" +
            "    aaaaaaaaaaaaaaaaaaaaaaaaaaa: 27\n" +
            "    bbbbbbbbbbbbbbbbbbbbbbbbbbbb: 28\n" +
            "    ccccccccccccccccccccccccccccc: 29\n" +
            "    dddddddddddddddddddddddddddddd: 30\n" +
            "    eeeeeeeeeeeeeeeeeeeeeeeeeeeeeee: 31\n" +
            "    ffffffffffffffffffffffffffffffff: 32\n" +
            "    ggggggggggggggggggggggggggggggggg: 33\n" +
            "    hhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhh: 34\n" +
            "    iiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiii: 35\n",
            YamlSerializer.Serialize(value));
    }

    /// <summary>
    /// Verifies that seeded values of the scalar member model, written under every ignore condition and with and
    /// without converters of the caller's, make the destination calls and write the text they always have.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenSeededScalarMembersAreWritten_ShouldMakeThePinnedDestinationCalls()
    {
        YamlSerializerOptions[] optionSets =
        [
            new(),
            new() { DefaultIgnoreCondition = IgnoreCondition.WhenWritingNull },
            new() { DefaultIgnoreCondition = IgnoreCondition.WhenWritingDefault },
            new() { WriteEnumsAsStrings = false },
            new() { Converters = { TaggingConverter.ForEveryScalarType()[0], TaggingConverter.ForEveryScalarType()[5] } },
        ];

        var transcripts = new StringBuilder();
        for (int seed = 0; seed < ScalarMemberSeedCount; seed++)
        {
            ScalarMemberModel value = ScalarMemberModel.Seeded(seed);
            foreach (YamlSerializerOptions options in optionSets)
            {
                var destination = new CallRecordingBufferWriter();
                YamlSerializer.Serialize(destination, value, options);
                transcripts.Append(destination.Calls).Append('\n').Append(Encoding.UTF8.GetString(destination.WrittenSpan)).Append('\u0000');
            }
        }

        Assert.AreEqual(ScalarMemberTranscriptDigest, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(transcripts.ToString())))[..32]);
    }

    /// <summary>
    /// A model with a member of every directly written scalar type and of every nullable one, and of two scalar types
    /// that are written through their converters.
    /// </summary>
    private sealed class ScalarMemberModel
    {
        /// <summary>Gets or sets a string.</summary>
        /// <value>The text.</value>
        public string? Text { get; set; }

        /// <summary>Gets or sets a 32-bit integer.</summary>
        /// <value>The value.</value>
        public int Int32 { get; set; }

        /// <summary>Gets or sets a 64-bit integer.</summary>
        /// <value>The value.</value>
        public long Int64 { get; set; }

        /// <summary>Gets or sets a 16-bit integer.</summary>
        /// <value>The value.</value>
        public short Int16 { get; set; }

        /// <summary>Gets or sets a signed byte.</summary>
        /// <value>The value.</value>
        public sbyte SByte { get; set; }

        /// <summary>Gets or sets an unsigned 32-bit integer.</summary>
        /// <value>The value.</value>
        public uint UInt32 { get; set; }

        /// <summary>Gets or sets an unsigned 16-bit integer.</summary>
        /// <value>The value.</value>
        public ushort UInt16 { get; set; }

        /// <summary>Gets or sets a byte.</summary>
        /// <value>The value.</value>
        public byte Byte { get; set; }

        /// <summary>Gets or sets a Boolean.</summary>
        /// <value>The value.</value>
        public bool Flag { get; set; }

        /// <summary>Gets or sets a double.</summary>
        /// <value>The value.</value>
        public double Real { get; set; }

        /// <summary>Gets or sets a nullable 32-bit integer.</summary>
        /// <value>The value.</value>
        public int? MaybeInt32 { get; set; }

        /// <summary>Gets or sets a nullable 64-bit integer.</summary>
        /// <value>The value.</value>
        public long? MaybeInt64 { get; set; }

        /// <summary>Gets or sets a nullable 16-bit integer.</summary>
        /// <value>The value.</value>
        public short? MaybeInt16 { get; set; }

        /// <summary>Gets or sets a nullable signed byte.</summary>
        /// <value>The value.</value>
        public sbyte? MaybeSByte { get; set; }

        /// <summary>Gets or sets a nullable unsigned 32-bit integer.</summary>
        /// <value>The value.</value>
        public uint? MaybeUInt32 { get; set; }

        /// <summary>Gets or sets a nullable unsigned 16-bit integer.</summary>
        /// <value>The value.</value>
        public ushort? MaybeUInt16 { get; set; }

        /// <summary>Gets or sets a nullable byte.</summary>
        /// <value>The value.</value>
        public byte? MaybeByte { get; set; }

        /// <summary>Gets or sets a nullable Boolean.</summary>
        /// <value>The value.</value>
        public bool? MaybeFlag { get; set; }

        /// <summary>Gets or sets a nullable double.</summary>
        /// <value>The value.</value>
        public double? MaybeReal { get; set; }

        /// <summary>Gets or sets an unsigned 64-bit integer, written through its converter.</summary>
        /// <value>The value.</value>
        public ulong UInt64 { get; set; }

        /// <summary>Gets or sets a single-precision number, written through its converter.</summary>
        /// <value>The value.</value>
        public float Single { get; set; }

        /// <summary>
        /// Creates a model whose members hold the least or the greatest value of their types.
        /// </summary>
        /// <param name="minimum">Whether the members hold their least values rather than their greatest.</param>
        /// <returns>The model.</returns>
        public static ScalarMemberModel Bounds(bool minimum) =>
            new()
            {
                Text = minimum ? string.Empty : "text: \"quoted\"",
                Int32 = minimum ? int.MinValue : int.MaxValue,
                Int64 = minimum ? long.MinValue : long.MaxValue,
                Int16 = minimum ? short.MinValue : short.MaxValue,
                SByte = minimum ? sbyte.MinValue : sbyte.MaxValue,
                UInt32 = minimum ? uint.MinValue : uint.MaxValue,
                UInt16 = minimum ? ushort.MinValue : ushort.MaxValue,
                Byte = minimum ? byte.MinValue : byte.MaxValue,
                Flag = !minimum,
                Real = minimum ? double.NegativeInfinity : double.NaN,
                MaybeInt32 = minimum ? int.MinValue : int.MaxValue,
                MaybeInt64 = minimum ? long.MinValue : long.MaxValue,
                MaybeInt16 = minimum ? short.MinValue : short.MaxValue,
                MaybeSByte = minimum ? sbyte.MinValue : sbyte.MaxValue,
                MaybeUInt32 = minimum ? uint.MinValue : uint.MaxValue,
                MaybeUInt16 = minimum ? ushort.MinValue : ushort.MaxValue,
                MaybeByte = minimum ? byte.MinValue : byte.MaxValue,
                MaybeFlag = minimum,
                MaybeReal = minimum ? double.MinValue : double.Epsilon,
                UInt64 = minimum ? ulong.MinValue : ulong.MaxValue,
                Single = minimum ? float.MinValue : float.MaxValue,
            };

        /// <summary>
        /// Creates a model of seeded values, each member null, zero, a bound or a random value.
        /// </summary>
        /// <param name="seed">The seed.</param>
        /// <returns>The model.</returns>
        public static ScalarMemberModel Seeded(int seed)
        {
            var random = new Random(seed);
            return new ScalarMemberModel
            {
                Text = random.Next(5) switch { 0 => null, 1 => string.Empty, 2 => "x: y", 3 => "café", _ => "plain " + random.Next() },
                Int32 = Pick(random, 0, int.MinValue, int.MaxValue, random.Next(int.MinValue, int.MaxValue)),
                Int64 = Pick(random, 0, long.MinValue, long.MaxValue, random.NextInt64(long.MinValue, long.MaxValue)),
                Int16 = Pick(random, (short)0, short.MinValue, short.MaxValue, (short)random.Next(short.MinValue, short.MaxValue)),
                SByte = Pick(random, (sbyte)0, sbyte.MinValue, sbyte.MaxValue, (sbyte)random.Next(sbyte.MinValue, sbyte.MaxValue)),
                UInt32 = Pick(random, 0U, uint.MinValue, uint.MaxValue, (uint)random.NextInt64(0, uint.MaxValue)),
                UInt16 = Pick(random, (ushort)0, ushort.MinValue, ushort.MaxValue, (ushort)random.Next(ushort.MaxValue)),
                Byte = Pick(random, (byte)0, byte.MinValue, byte.MaxValue, (byte)random.Next(byte.MaxValue)),
                Flag = random.Next(2) == 0,
                Real = Pick(random, 0.0, double.NaN, double.PositiveInfinity, (random.NextDouble() - 0.5) * 1e9),
                MaybeInt32 = random.Next(3) == 0 ? null : Pick(random, 0, int.MinValue, int.MaxValue, random.Next()),
                MaybeInt64 = random.Next(3) == 0 ? null : Pick(random, 0, long.MinValue, long.MaxValue, random.NextInt64()),
                MaybeInt16 = random.Next(3) == 0 ? null : Pick(random, (short)0, short.MinValue, short.MaxValue, (short)random.Next(short.MaxValue)),
                MaybeSByte = random.Next(3) == 0 ? null : Pick(random, (sbyte)0, sbyte.MinValue, sbyte.MaxValue, (sbyte)random.Next(sbyte.MaxValue)),
                MaybeUInt32 = random.Next(3) == 0 ? null : Pick(random, 0U, uint.MinValue, uint.MaxValue, (uint)random.Next()),
                MaybeUInt16 = random.Next(3) == 0 ? null : Pick(random, (ushort)0, ushort.MinValue, ushort.MaxValue, (ushort)random.Next(ushort.MaxValue)),
                MaybeByte = random.Next(3) == 0 ? null : Pick(random, (byte)0, byte.MinValue, byte.MaxValue, (byte)random.Next(byte.MaxValue)),
                MaybeFlag = random.Next(3) == 0 ? null : random.Next(2) == 0,
                MaybeReal = random.Next(3) == 0 ? null : Pick(random, 0.0, -0.0, double.NegativeInfinity, random.NextDouble()),
                UInt64 = Pick(random, 0UL, ulong.MinValue, ulong.MaxValue, (ulong)random.NextInt64()),
                Single = Pick(random, 0f, float.NaN, float.MaxValue, (float)random.NextDouble()),
            };
        }

        /// <summary>
        /// Picks zero, one of two bounds, or a random value.
        /// </summary>
        /// <typeparam name="T">The type of the values.</typeparam>
        /// <param name="random">The random source.</param>
        /// <param name="zero">The zero value.</param>
        /// <param name="least">The least value.</param>
        /// <param name="greatest">The greatest value.</param>
        /// <param name="other">A random value.</param>
        /// <returns>The value picked.</returns>
        private static T Pick<T>(Random random, T zero, T least, T greatest, T other) =>
            random.Next(4) switch { 0 => zero, 1 => least, 2 => greatest, _ => other };
    }

    /// <summary>
    /// A model of two integer members and two string members, one of each naming a converter of the caller's.
    /// </summary>
    private sealed class AttributedScalarMembers
    {
        /// <summary>Gets or sets an integer written through the tagging converter.</summary>
        /// <value>The value.</value>
        [Converter(typeof(TaggingInt32Converter))]
        public int Tagged { get; set; }

        /// <summary>Gets or sets an integer written through the library's converter.</summary>
        /// <value>The value.</value>
        public int Plain { get; set; }

        /// <summary>Gets or sets a string written through the tagging converter.</summary>
        /// <value>The value.</value>
        [Converter(typeof(TaggingStringConverter))]
        public string? TaggedText { get; set; }

        /// <summary>Gets or sets a string written through the library's converter.</summary>
        /// <value>The value.</value>
        public string? PlainText { get; set; }
    }

    /// <summary>
    /// A model whose members' keys are one to thirty-five characters long, each member holding its key's length.
    /// </summary>
    private sealed class KeyLengthMembers
    {
        /// <summary>The number of members.</summary>
        public const int Count = 35;

        /// <summary>Gets or sets the member keyed by one character.</summary>
        /// <value>The value.</value>
        [PropertyName("a")]
        public int K01 { get; set; }

        /// <summary>Gets or sets the member keyed by two characters.</summary>
        /// <value>The value.</value>
        [PropertyName("bb")]
        public int K02 { get; set; }

        /// <summary>Gets or sets the member keyed by three characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ccc")]
        public int K03 { get; set; }

        /// <summary>Gets or sets the member keyed by four characters.</summary>
        /// <value>The value.</value>
        [PropertyName("dddd")]
        public int K04 { get; set; }

        /// <summary>Gets or sets the member keyed by five characters.</summary>
        /// <value>The value.</value>
        [PropertyName("eeeee")]
        public int K05 { get; set; }

        /// <summary>Gets or sets the member keyed by six characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ffffff")]
        public int K06 { get; set; }

        /// <summary>Gets or sets the member keyed by seven characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ggggggg")]
        public int K07 { get; set; }

        /// <summary>Gets or sets the member keyed by eight characters.</summary>
        /// <value>The value.</value>
        [PropertyName("hhhhhhhh")]
        public int K08 { get; set; }

        /// <summary>Gets or sets the member keyed by nine characters.</summary>
        /// <value>The value.</value>
        [PropertyName("iiiiiiiii")]
        public int K09 { get; set; }

        /// <summary>Gets or sets the member keyed by ten characters.</summary>
        /// <value>The value.</value>
        [PropertyName("jjjjjjjjjj")]
        public int K10 { get; set; }

        /// <summary>Gets or sets the member keyed by eleven characters.</summary>
        /// <value>The value.</value>
        [PropertyName("kkkkkkkkkkk")]
        public int K11 { get; set; }

        /// <summary>Gets or sets the member keyed by twelve characters.</summary>
        /// <value>The value.</value>
        [PropertyName("llllllllllll")]
        public int K12 { get; set; }

        /// <summary>Gets or sets the member keyed by thirteen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("mmmmmmmmmmmmm")]
        public int K13 { get; set; }

        /// <summary>Gets or sets the member keyed by fourteen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("nnnnnnnnnnnnnn")]
        public int K14 { get; set; }

        /// <summary>Gets or sets the member keyed by fifteen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ooooooooooooooo")]
        public int K15 { get; set; }

        /// <summary>Gets or sets the member keyed by sixteen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("pppppppppppppppp")]
        public int K16 { get; set; }

        /// <summary>Gets or sets the member keyed by seventeen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("qqqqqqqqqqqqqqqqq")]
        public int K17 { get; set; }

        /// <summary>Gets or sets the member keyed by eighteen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("rrrrrrrrrrrrrrrrrr")]
        public int K18 { get; set; }

        /// <summary>Gets or sets the member keyed by nineteen characters.</summary>
        /// <value>The value.</value>
        [PropertyName("sssssssssssssssssss")]
        public int K19 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty characters.</summary>
        /// <value>The value.</value>
        [PropertyName("tttttttttttttttttttt")]
        public int K20 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-one characters.</summary>
        /// <value>The value.</value>
        [PropertyName("uuuuuuuuuuuuuuuuuuuuu")]
        public int K21 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-two characters.</summary>
        /// <value>The value.</value>
        [PropertyName("vvvvvvvvvvvvvvvvvvvvvv")]
        public int K22 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-three characters.</summary>
        /// <value>The value.</value>
        [PropertyName("wwwwwwwwwwwwwwwwwwwwwww")]
        public int K23 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-four characters.</summary>
        /// <value>The value.</value>
        [PropertyName("xxxxxxxxxxxxxxxxxxxxxxxx")]
        public int K24 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-five characters.</summary>
        /// <value>The value.</value>
        [PropertyName("yyyyyyyyyyyyyyyyyyyyyyyyy")]
        public int K25 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-six characters.</summary>
        /// <value>The value.</value>
        [PropertyName("zzzzzzzzzzzzzzzzzzzzzzzzzz")]
        public int K26 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-seven characters.</summary>
        /// <value>The value.</value>
        [PropertyName("aaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        public int K27 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-eight characters.</summary>
        /// <value>The value.</value>
        [PropertyName("bbbbbbbbbbbbbbbbbbbbbbbbbbbb")]
        public int K28 { get; set; }

        /// <summary>Gets or sets the member keyed by twenty-nine characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ccccccccccccccccccccccccccccc")]
        public int K29 { get; set; }

        /// <summary>Gets or sets the member keyed by thirty characters.</summary>
        /// <value>The value.</value>
        [PropertyName("dddddddddddddddddddddddddddddd")]
        public int K30 { get; set; }

        /// <summary>Gets or sets the member keyed by thirty-one characters.</summary>
        /// <value>The value.</value>
        [PropertyName("eeeeeeeeeeeeeeeeeeeeeeeeeeeeeee")]
        public int K31 { get; set; }

        /// <summary>Gets or sets the member keyed by thirty-two characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ffffffffffffffffffffffffffffffff")]
        public int K32 { get; set; }

        /// <summary>Gets or sets the member keyed by thirty-three characters.</summary>
        /// <value>The value.</value>
        [PropertyName("ggggggggggggggggggggggggggggggggg")]
        public int K33 { get; set; }

        /// <summary>Gets or sets the member keyed by thirty-four characters.</summary>
        /// <value>The value.</value>
        [PropertyName("hhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhh")]
        public int K34 { get; set; }

        /// <summary>Gets or sets the member keyed by thirty-five characters.</summary>
        /// <value>The value.</value>
        [PropertyName("iiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiii")]
        public int K35 { get; set; }

        /// <summary>
        /// Creates a model whose members hold their keys' lengths.
        /// </summary>
        /// <returns>The model.</returns>
        public static KeyLengthMembers Create() =>
            new()
            {
                K01 = 1, K02 = 2, K03 = 3, K04 = 4, K05 = 5, K06 = 6, K07 = 7, K08 = 8, K09 = 9, K10 = 10, K11 = 11, K12 = 12,
                K13 = 13, K14 = 14, K15 = 15, K16 = 16, K17 = 17, K18 = 18, K19 = 19, K20 = 20, K21 = 21, K22 = 22, K23 = 23,
                K24 = 24, K25 = 25, K26 = 26, K27 = 27, K28 = 28, K29 = 29, K30 = 30, K31 = 31, K32 = 32, K33 = 33, K34 = 34,
                K35 = 35,
            };
    }

    /// <summary>
    /// A holder of key-length models in a sequence and in a mapping.
    /// </summary>
    private sealed class KeyLengthHolder
    {
        /// <summary>Gets or sets the models held in a sequence.</summary>
        /// <value>The models.</value>
        public List<KeyLengthMembers>? Items { get; set; }

        /// <summary>Gets or sets the models held in a mapping.</summary>
        /// <value>The models.</value>
        public Dictionary<string, KeyLengthMembers>? Map { get; set; }
    }

    /// <summary>
    /// Writes a value of a scalar type as the string of its type's name and its invariant text, so that a member
    /// written through it shows that it was.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    private class TaggingConverter<T>
        : YamlConverter<T>
    {
        /// <inheritdoc />
        public override T Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, T value, YamlSerializerOptions options) =>
            writer.WriteString(typeof(T).Name.ToLowerInvariant() + " " + Convert.ToString(value, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Creates the tagging converters of every directly written scalar type.
    /// </summary>
    private static class TaggingConverter
    {
        /// <summary>
        /// Creates a tagging converter for each directly written scalar type.
        /// </summary>
        /// <returns>The converters, the string's first and the 32-bit integer's sixth.</returns>
        public static YamlConverter[] ForEveryScalarType() =>
        [
            new TaggingConverter<string>(), new TaggingConverter<long>(), new TaggingConverter<short>(), new TaggingConverter<sbyte>(),
            new TaggingConverter<uint>(), new TaggingConverter<int>(), new TaggingConverter<ushort>(), new TaggingConverter<byte>(),
            new TaggingConverter<bool>(), new TaggingConverter<double>(),
        ];
    }

    /// <summary>
    /// The tagging converter of a 32-bit integer, named on a member.
    /// </summary>
    private sealed class TaggingInt32Converter
        : TaggingConverter<int>
    {
    }

    /// <summary>
    /// The tagging converter of a string, named on a member.
    /// </summary>
    private sealed class TaggingStringConverter
        : TaggingConverter<string>
    {
    }

    /// <summary>
    /// A destination that records every call made on it.
    /// </summary>
    private sealed class CallRecordingBufferWriter
        : IBufferWriter<byte>
    {
        /// <summary>The buffer the bytes are written to.</summary>
        private readonly ArrayBufferWriter<byte> _inner = new(16);

        /// <summary>
        /// Gets the calls made, in order: <c>G</c> and the size asked for each span, <c>M</c> for each memory, <c>A</c>
        /// and each count committed.
        /// </summary>
        /// <value>The calls.</value>
        public StringBuilder Calls { get; } = new();

        /// <summary>
        /// Gets the bytes committed.
        /// </summary>
        /// <value>The bytes.</value>
        public ReadOnlySpan<byte> WrittenSpan => _inner.WrittenSpan;

        /// <inheritdoc />
        public void Advance(int count)
        {
            Calls.Append('A').Append(count).Append(' ');
            _inner.Advance(count);
        }

        /// <inheritdoc />
        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            Calls.Append('M').Append(sizeHint).Append(' ');
            return _inner.GetMemory(sizeHint);
        }

        /// <inheritdoc />
        public Span<byte> GetSpan(int sizeHint = 0)
        {
            Calls.Append('G').Append(sizeHint).Append(' ');
            return _inner.GetSpan(sizeHint);
        }
    }
}
