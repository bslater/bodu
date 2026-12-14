// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.Serialize.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="YamlSerializer.Serialize{TValue}(TValue, YamlSerializerOptions)" />: block emission, naming
/// policy and attributes, null omission, custom converters and their precedence over the built-in ones, and the runtime
/// type of a member declared as a base type.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>Verifies that a POCO serializes to block YAML.</summary>
    [TestMethod]
    public void Serialize_WhenPoco_ShouldEmitBlock()
    {
        string yaml = YamlSerializer.Serialize(new Person { Name = "Ada", Age = 36, Active = true });
        Assert.AreEqual("Name: Ada\nAge: 36\nActive: true\n", yaml);
    }

    /// <summary>Verifies that the naming policy and property-name and ignore attributes are honored.</summary>
    [TestMethod]
    public void Serialize_WhenNamingPolicyAndAttributes_ShouldApply()
    {
        var options = new YamlSerializerOptions { PropertyNamingPolicy = NamingPolicy.SnakeCaseLower };
        string yaml = YamlSerializer.Serialize(new Config { ServerHost = "h", ServerPort = 8080, Secret = "x" }, options);

        Assert.AreEqual("server_host: h\nport: 8080\n", yaml);
    }

    /// <summary>Verifies that null members are omitted when the serializer-wide default ignore condition requests it.</summary>
    [TestMethod]
    public void Serialize_WhenDefaultIgnoreConditionWhenWritingNull_ShouldOmit()
    {
        var options = new YamlSerializerOptions { DefaultIgnoreCondition = IgnoreCondition.WhenWritingNull };
        string yaml = YamlSerializer.Serialize(new Person { Name = null, Age = 5, Active = true }, options);
        Assert.AreEqual("Age: 5\nActive: true\n", yaml);
    }

    /// <summary>Verifies that a registered custom converter is used for its type.</summary>
    [TestMethod]
    public void Serialize_WhenCustomConverter_ShouldApply()
    {
        var options = new YamlSerializerOptions();
        options.Converters.Add(new UpperConverter());
        string yaml = YamlSerializer.Serialize("hello", options);
        Assert.AreEqual("HELLO\n", yaml);
    }

    /// <summary>
    /// Verifies that the <see cref="System.Buffers.IBufferWriter{T}" /> overload writes the same UTF-8 bytes as the
    /// string overload returns.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenBufferWriterDestination_ShouldWriteSameBytes()
    {
        var person = new Person { Name = "x", Age = 7, Active = true };
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();

        YamlSerializer.Serialize(buffer, person);

        Assert.AreEqual(YamlSerializer.Serialize(person), System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that the <see cref="System.Buffers.IBufferWriter{T}" /> overload throws
    /// <see cref="ArgumentNullException" /> with <c>ParamName</c> <c>destination</c> when the destination is
    /// <see langword="null" />.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenBufferWriterDestinationIsNull_ShouldThrowArgumentNullException()
    {
        var ex = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            YamlSerializer.Serialize((System.Buffers.IBufferWriter<byte>)null!, new Person { Name = "x" });
        });

        Assert.AreEqual("destination", ex.ParamName);
    }

    /// <summary>
    /// Verifies that a public field a derived type hides with <see langword="new" /> and a field of another type is
    /// written once, from the derived declaration, rather than failing as two members mapped to one key.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenFieldIsHiddenWithNew_ShouldWriteTheDerivedField()
    {
        string text = YamlSerializer.Serialize(new HiddenFieldDerivedModel(), new YamlSerializerOptions { IncludeFields = true });

        Assert.AreEqual("Value: derived\n", text);
    }

    /// <summary>
    /// Verifies that a property a derived type hides with <see langword="new" /> and a property of another type is
    /// written once, from the derived declaration.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenPropertyIsHiddenByAnotherType_ShouldWriteTheDerivedProperty()
    {
        string text = YamlSerializer.Serialize(new HiddenPropertyDerivedModel());

        Assert.AreEqual("Value: derived\n", text);
    }

    /// <summary>
    /// Verifies that a property hidden at each of two levels of derivation is written once, from the most derived
    /// declaration.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberIsHiddenTwoLevelsDown_ShouldWriteTheMostDerivedMember()
    {
        string text = YamlSerializer.Serialize(new HiddenTwiceDerivedModel());

        Assert.AreEqual("Value: derived\n", text);
    }

    /// <summary>
    /// Verifies that serializing a member whose type is the delegate <see cref="Action" /> throws
    /// <see cref="NotSupportedException" /> naming that type, rather than treating the delegate as an object of its own
    /// members.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberIsAnAction_ShouldThrowNotSupportedException()
    {
        var model = new ValueModel<Action> { Value = () => { } };

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = YamlSerializer.Serialize(model);
        });

        Assert.IsTrue(ex.Message.Contains(typeof(Action).ToString(), StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that serializing a member whose type is a generic delegate, <see cref="Func{TResult}" /> of
    /// <see cref="int" />, throws <see cref="NotSupportedException" /> naming that type.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberIsAFunc_ShouldThrowNotSupportedException()
    {
        var model = new ValueModel<Func<int>> { Value = () => 1 };

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = YamlSerializer.Serialize(model);
        });

        Assert.IsTrue(ex.Message.Contains(typeof(Func<int>).ToString(), StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that serializing a member whose type is the reflection type <see cref="Type" /> throws
    /// <see cref="NotSupportedException" /> naming that type.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMemberIsAType_ShouldThrowNotSupportedException()
    {
        var model = new ValueModel<Type> { Value = typeof(int) };

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = YamlSerializer.Serialize(model);
        });

        Assert.IsTrue(ex.Message.Contains(typeof(Type).ToString(), StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that a converter for <see cref="int" /> registered in <see cref="YamlSerializerOptions.Converters" />
    /// takes precedence over the built-in integer converter, so every <see cref="int" />, at the root and as a member,
    /// is written in its form.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenOptionsConverterTargetsBuiltInType_ShouldUseCustomConverter()
    {
        var options = new YamlSerializerOptions();
        options.Converters.Add(new MarkerInt32Converter());

        string root = YamlSerializer.Serialize(5, options);
        string member = YamlSerializer.Serialize(new Person { Name = "Ada", Age = 36, Active = true }, options);

        Assert.AreEqual("custom\n", root);
        Assert.AreEqual("Name: Ada\nAge: custom\nActive: true\n", member);
    }

    /// <summary>
    /// Verifies that a member declared as a base type but holding a derived instance is written with the members of
    /// the runtime type, the member only the derived type declares included.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDeclaredTypeIsBase_ShouldWriteRuntimeTypeMembers()
    {
        var holder = new DeclaredBaseHolder { Item = new RuntimeDerivedModel { Name = "Ada", Extra = 2 } };

        string yaml = YamlSerializer.Serialize(holder);

        using var document = YamlDocument.Parse(yaml);
        YamlElement item = document.RootElement.GetProperty("Item");
        Assert.AreEqual("Ada", item.GetProperty("Name").GetString(), yaml);
        Assert.AreEqual(2L, item.GetProperty("Extra").GetInt64(), yaml);
    }

    /// <summary>A custom converter that reads and writes a value as an uppercase string.</summary>
    private sealed class UpperConverter
        : YamlConverter<string>
    {
        public override string Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            reader.GetString().ToUpperInvariant();

        public override void Write(Utf8YamlWriter writer, string value, YamlSerializerOptions options) =>
            writer.WriteString(value.ToUpperInvariant());
    }

    /// <summary>
    /// Verifies that an absolute <see cref="Uri" /> member is written as a string scalar holding its original text,
    /// not as a mapping of the URI's properties.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenUriMemberIsAbsolute_ShouldWriteOriginalString()
    {
        string yaml = YamlSerializer.Serialize(new ValueModel<Uri> { Value = new Uri("https://example.com/a?b=c") });

        Assert.AreEqual("Value: https://example.com/a?b=c\n", yaml);
    }

    /// <summary>
    /// Verifies that a relative <see cref="Uri" /> member, whose absolute-only properties throw, is written as a string
    /// scalar holding its original text.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenUriMemberIsRelative_ShouldWriteOriginalString()
    {
        string yaml = YamlSerializer.Serialize(new ValueModel<Uri> { Value = new Uri("../docs/index.html#top", UriKind.Relative) });

        Assert.AreEqual("Value: ../docs/index.html#top\n", yaml);
    }

    /// <summary>
    /// Verifies that a <see cref="DateTime" /> of each kind, the ends of its range and a fraction of a second among
    /// them, is written as the string scalar its round-trip text is, at the root, as a member, as a nullable member
    /// and as a sequence element.
    /// </summary>
    /// <param name="ticks">The value's ticks.</param>
    /// <param name="kind">The value's kind.</param>
    [TestMethod]
    [DataRow(0L, DateTimeKind.Utc)]
    [DataRow(0L, DateTimeKind.Local)]
    [DataRow(0L, DateTimeKind.Unspecified)]
    [DataRow(638_123_456_789_012_345L, DateTimeKind.Utc)]
    [DataRow(638_123_456_789_012_345L, DateTimeKind.Local)]
    [DataRow(638_123_456_789_012_345L, DateTimeKind.Unspecified)]
    [DataRow(3_155_378_975_999_999_999L, DateTimeKind.Utc)]
    [DataRow(3_155_378_975_999_999_999L, DateTimeKind.Local)]
    [DataRow(3_155_378_975_999_999_999L, DateTimeKind.Unspecified)]
    public void Serialize_WhenDateTime_ShouldWriteRoundTripTextAsStringScalar(long ticks, DateTimeKind kind)
    {
        AssertWritesTextAsStringScalar(new DateTime(ticks, kind), static value => value.ToString("o", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Verifies that a <see cref="DateTimeOffset" /> of each sign of offset, whole hours, half and quarter hours and
    /// the widest offsets among them, at the ends of its range and with a fraction of a second, is written as the
    /// string scalar its round-trip text is, at the root, as a member, as a nullable member and as a sequence element.
    /// </summary>
    /// <param name="ticks">The value's ticks, in its own offset.</param>
    /// <param name="offsetMinutes">The value's offset from UTC, in minutes.</param>
    [TestMethod]
    [DataRow(0L, 0)]
    [DataRow(0L, -840)]
    [DataRow(0L, -1)]
    [DataRow(638_123_456_789_012_345L, 0)]
    [DataRow(638_123_456_789_012_345L, 600)]
    [DataRow(638_123_456_789_012_345L, -570)]
    [DataRow(638_123_456_789_012_345L, 345)]
    [DataRow(638_123_456_789_012_345L, 840)]
    [DataRow(638_123_456_789_012_345L, -840)]
    [DataRow(3_155_378_975_999_999_999L, 0)]
    [DataRow(3_155_378_975_999_999_999L, 840)]
    public void Serialize_WhenDateTimeOffset_ShouldWriteRoundTripTextAsStringScalar(long ticks, int offsetMinutes)
    {
        AssertWritesTextAsStringScalar(new DateTimeOffset(ticks, TimeSpan.FromMinutes(offsetMinutes)), static value => value.ToString("o", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Verifies that a <see cref="TimeSpan" /> with and without whole days, of either sign, with a fraction of a second
    /// and at the ends of its range, is written as the string scalar its constant-format text is, at the root, as a
    /// member, as a nullable member and as a sequence element: double-quoted when it reads as a YAML 1.1 sexagesimal
    /// number or begins with a sign, plain otherwise.
    /// </summary>
    /// <param name="ticks">The value's ticks.</param>
    [TestMethod]
    [DataRow(0L)]
    [DataRow(1L)]
    [DataRow(54_000_000_000L)]
    [DataRow(-10_000_000L)]
    [DataRow(864_000_000_000L)]
    [DataRow(864_000_000_001L)]
    [DataRow(-2_160_000_000_000L)]
    [DataRow(long.MaxValue)]
    [DataRow(long.MinValue)]
    public void Serialize_WhenTimeSpan_ShouldWriteConstantTextAsStringScalar(long ticks)
    {
        AssertWritesTextAsStringScalar(new TimeSpan(ticks), static value => value.ToString());
    }

    /// <summary>
    /// Verifies that seeded values of <see cref="DateTime" /> of every kind, <see cref="DateTimeOffset" /> with offsets
    /// in whole minutes across the permitted range, and <see cref="TimeSpan" /> across its range, are written as the
    /// string scalars their text is, at the root, as members, as nullable members and as sequence elements.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Serialize_WhenSeededTemporalValues_ShouldWriteTheirTextAsStringScalars()
    {
        var random = new Random(20261130);
        long margin = TimeSpan.TicksPerHour * 14;
        for (int i = 0; i < 2_000; i++)
        {
            long ticks = random.NextInt64(0, DateTime.MaxValue.Ticks + 1);
            var kind = (DateTimeKind)random.Next(3);
            AssertWritesTextAsStringScalar(new DateTime(ticks, kind), static value => value.ToString("o", CultureInfo.InvariantCulture));

            long offsetTicks = random.NextInt64(margin, DateTime.MaxValue.Ticks - margin);
            AssertWritesTextAsStringScalar(
                new DateTimeOffset(offsetTicks, TimeSpan.FromMinutes(random.Next(-840, 841))),
                static value => value.ToString("o", CultureInfo.InvariantCulture));

            long spanTicks = random.Next(4) switch
            {
                0 => random.NextInt64(long.MinValue, long.MaxValue),
                1 => random.NextInt64(-TimeSpan.TicksPerDay, TimeSpan.TicksPerDay),
                2 => random.NextInt64(-TimeSpan.TicksPerDay * 3, TimeSpan.TicksPerDay * 3) / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond,
                _ => random.NextInt64(0, TimeSpan.TicksPerDay * 400),
            };
            AssertWritesTextAsStringScalar(new TimeSpan(spanTicks), static value => value.ToString());
        }
    }

    /// <summary>
    /// Verifies that a <see cref="char" /> is written as the string scalar its one-character text is, at the root, as a
    /// member, as a nullable member and as a sequence element: plain, double-quoted for an indicator, a digit, white
    /// space or a control, and escaped.
    /// </summary>
    /// <param name="code">The character's code.</param>
    [TestMethod]
    [DataRow((int)'a')]
    [DataRow((int)'Z')]
    [DataRow((int)'1')]
    [DataRow((int)':')]
    [DataRow((int)'#')]
    [DataRow((int)'-')]
    [DataRow((int)'~')]
    [DataRow((int)'y')]
    [DataRow((int)'n')]
    [DataRow((int)' ')]
    [DataRow((int)'"')]
    [DataRow((int)'\\')]
    [DataRow((int)'\n')]
    [DataRow(0)]
    [DataRow(0x7F)]
    [DataRow(0x85)]
    [DataRow(0xA0)]
    [DataRow(0xE9)]
    [DataRow(0xFFFF)]
    public void Serialize_WhenChar_ShouldWriteItsTextAsStringScalar(int code)
    {
        AssertWritesTextAsStringScalar((char)code, static value => value.ToString());
    }

    /// <summary>
    /// Verifies that a <see cref="char" /> that is a surrogate, which no UTF-8 encoding carries alone, is refused with
    /// <see cref="ArgumentException" /> naming the <c>value</c> parameter.
    /// </summary>
    /// <param name="code">The surrogate's code.</param>
    [TestMethod]
    [DataRow(0xD800)]
    [DataRow(0xDBFF)]
    [DataRow(0xDC00)]
    [DataRow(0xDFFF)]
    public void Serialize_WhenCharIsSurrogate_ShouldThrowArgumentException(int code)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = YamlSerializer.Serialize(new MemberHolder<char> { A = (char)code });
        });

        Assert.AreEqual("value", exception.ParamName);
    }

    /// <summary>
    /// Verifies that a <see cref="Guid" /> is written as the string scalar its hyphenated text is, at the root, as a
    /// member, as a nullable member and as a sequence element, whether its text begins with a digit or a letter.
    /// </summary>
    /// <param name="text">The value's hyphenated text.</param>
    [TestMethod]
    [DataRow("00000000-0000-0000-0000-000000000000")]
    [DataRow("12345678-1234-1234-1234-123456789012")]
    [DataRow("1e123456-1234-1234-1234-123456789abc")]
    [DataRow("6f9619ff-8b86-d011-b42d-00cf4fc964ff")]
    [DataRow("ffffffff-ffff-ffff-ffff-ffffffffffff")]
    public void Serialize_WhenGuid_ShouldWriteItsTextAsStringScalar(string text)
    {
        AssertWritesTextAsStringScalar(Guid.Parse(text), static value => value.ToString());
    }

    /// <summary>
    /// Verifies that a <see cref="decimal" /> is written as the string scalar its invariant text is, at the root, as a
    /// member, as a nullable member and as a sequence element: the ends of its range, whole numbers, fractions and the
    /// finest scale.
    /// </summary>
    /// <param name="text">The value's invariant text.</param>
    [TestMethod]
    [DataRow("0")]
    [DataRow("1")]
    [DataRow("-1")]
    [DataRow("0.3")]
    [DataRow("1.50")]
    [DataRow("-0.0000000000000000000000000001")]
    [DataRow("79228162514264337593543950335")]
    [DataRow("-79228162514264337593543950335")]
    [DataRow("7.9228162514264337593543950335")]
    public void Serialize_WhenDecimal_ShouldWriteItsTextAsStringScalar(string text)
    {
        AssertWritesTextAsStringScalar(decimal.Parse(text, CultureInfo.InvariantCulture), static value => value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Verifies that seeded values of <see cref="char" />, <see cref="Guid" /> and <see cref="decimal" /> are written as
    /// the string scalars their text is, at the root, as members, as nullable members and as sequence elements.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Serialize_WhenSeededCharGuidAndDecimalValues_ShouldWriteTheirTextAsStringScalars()
    {
        var random = new Random(20261201);
        for (int i = 0; i < 2_000; i++)
        {
            var character = (char)random.Next(0, 0x10000);
            if (!char.IsSurrogate(character))
                AssertWritesTextAsStringScalar(character, static value => value.ToString());

            var guid = new Guid(random.Next(), (short)random.Next(), (short)random.Next(), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            AssertWritesTextAsStringScalar(guid, static value => value.ToString());

            var number = new decimal(random.Next(), random.Next(), random.Next(), random.Next(2) == 0, (byte)random.Next(29));
            AssertWritesTextAsStringScalar(number, static value => value.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Verifies that serializing a value written as one plain scalar to a destination that returns an empty span,
    /// whatever size it is asked for, throws the <see cref="ArgumentException" /> a copy to a destination too short
    /// throws, and commits nothing, for a string, a character, a <see cref="Guid" />, a <see cref="TimeSpan" />, dates,
    /// an enumeration member, Booleans and null.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDestinationReturnsAnEmptySpan_ShouldThrowTheCopysArgumentException()
    {
        var expected = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            "x"u8.CopyTo(Span<byte>.Empty);
        });

        AssertEmptyDestinationFailsAsACopyDoes("hello world", expected);
        AssertEmptyDestinationFailsAsACopyDoes('x', expected);
        AssertEmptyDestinationFailsAsACopyDoes(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), expected);
        AssertEmptyDestinationFailsAsACopyDoes(new TimeSpan(1, 2, 3, 4), expected);
        AssertEmptyDestinationFailsAsACopyDoes(new DateTime(2026, 11, 30, 23, 15, 0, DateTimeKind.Utc), expected);
        AssertEmptyDestinationFailsAsACopyDoes(new DateTimeOffset(2026, 11, 30, 23, 15, 0, TimeSpan.FromHours(10)), expected);
        AssertEmptyDestinationFailsAsACopyDoes(Status.Archived, expected);
        AssertEmptyDestinationFailsAsACopyDoes(true, expected);
        AssertEmptyDestinationFailsAsACopyDoes(false, expected);
        AssertEmptyDestinationFailsAsACopyDoes<string?>(null, expected);
    }

    /// <summary>
    /// Asserts that serializing a value to a destination that returns an empty span whatever size is asked for throws
    /// an exception with the message and parameter name of the one a copy to a destination too short throws, and
    /// commits nothing.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="expected">The exception a copy to a destination too short throws.</param>
    private static void AssertEmptyDestinationFailsAsACopyDoes<T>(T value, ArgumentException expected)
    {
        var destination = new ShortSpanBufferWriter();
        string label = value?.ToString() ?? "null";

        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            YamlSerializer.Serialize(destination, value);
        });

        Assert.AreEqual(expected.Message, ex.Message, label);
        Assert.AreEqual(expected.ParamName, ex.ParamName, label);
        Assert.AreEqual(0, destination.Committed, label);
    }

    /// <summary>
    /// Asserts that a value is written as the string scalar <see cref="YamlScalarReference" /> formats its text as, at
    /// the root, as a member, as a nullable member and as both elements of a sequence.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="text">Produces the text the value's converter writes.</param>
    private static void AssertWritesTextAsStringScalar<T>(T value, Func<T, string> text)
        where T : struct
    {
        string scalar = YamlScalarReference.Format(text(value));
        string label = text(value);

        Assert.AreEqual(scalar + "\n", YamlSerializer.Serialize(value), label);
        Assert.AreEqual("A: " + scalar + "\n", YamlSerializer.Serialize(new MemberHolder<T> { A = value }), label);
        Assert.AreEqual("A: " + scalar + "\n", YamlSerializer.Serialize(new MemberHolder<T?> { A = value }), label);
        Assert.AreEqual("- " + scalar + "\n- " + scalar + "\n", YamlSerializer.Serialize(new List<T> { value, value }), label);
    }

    /// <summary>A custom converter that writes every <see cref="int" /> as the plain scalar <c>custom</c>.</summary>
    private sealed class MarkerInt32Converter
        : YamlConverter<int>
    {
        /// <inheritdoc />
        /// <exception cref="NotSupportedException">Always; the tests only write through this converter.</exception>
        public override int Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, int value, YamlSerializerOptions options) =>
            writer.WriteString("custom");
    }

    /// <summary>A base model declared as the type of a member.</summary>
    private class DeclaredBaseModel
    {
        /// <summary>Gets or sets the name.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }
    }

    /// <summary>A model derived from <see cref="DeclaredBaseModel" /> with a member of its own.</summary>
    private sealed class RuntimeDerivedModel
        : DeclaredBaseModel
    {
        /// <summary>Gets or sets the member only the derived type declares.</summary>
        /// <value>The extra value.</value>
        public int Extra { get; set; }
    }

    /// <summary>A model whose member is declared as <see cref="DeclaredBaseModel" />.</summary>
    private sealed class DeclaredBaseHolder
    {
        /// <summary>Gets or sets the item, declared as the base type.</summary>
        /// <value>The item.</value>
        public DeclaredBaseModel? Item { get; set; }
    }

    /// <summary>
    /// A destination that breaks the <see cref="IBufferWriter{T}" /> contract by returning an empty span whatever size
    /// is asked for, and counts the bytes committed to it.
    /// </summary>
    private sealed class ShortSpanBufferWriter
        : IBufferWriter<byte>
    {
        /// <summary>Gets the number of bytes committed.</summary>
        /// <value>The sum of the counts passed to <see cref="Advance" />.</value>
        public int Committed { get; private set; }

        /// <inheritdoc />
        public void Advance(int count) =>
            Committed += count;

        /// <inheritdoc />
        public Memory<byte> GetMemory(int sizeHint = 0) =>
            Memory<byte>.Empty;

        /// <inheritdoc />
        public Span<byte> GetSpan(int sizeHint = 0) =>
            Span<byte>.Empty;
    }

    /// <summary>
    /// Verifies that a member whose registered converter claims its type through a converter base of another type, so
    /// that it has no typed form for that type, writes its value through the converter and its
    /// <see langword="null" /> as the null scalar.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenRegisteredConverterClaimsMemberTypeThroughAnotherType_ShouldWriteValuesThroughItAndNullAsTheNullScalar()
    {
        var options = new YamlSerializerOptions();
        options.Converters.Add(new LabelAsObjectConverter());

        string yaml = YamlSerializer.Serialize(new LabelHolder { First = new Label("a"), Second = null }, options);

        Assert.AreEqual("First: label-a\nSecond: null\n", yaml);
    }

    /// <summary>
    /// Verifies that a member whose wire name, as a naming policy gives it, holds an unpaired surrogate, which has no
    /// encoded form, is written by its name and rejected, as the writer rejects such a key.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenNamingPolicyGivesWireNameWithUnpairedSurrogate_ShouldThrowArgumentException()
    {
        var options = new YamlSerializerOptions { PropertyNamingPolicy = new LoneSurrogateSuffixPolicy() };

        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = YamlSerializer.Serialize(new UnpairedSurrogateNameModel { Value = 1 }, options);
        });

        Assert.AreEqual("name", ex.ParamName);
    }

    /// <summary>
    /// A label, written by <see cref="LabelAsObjectConverter" />.
    /// </summary>
    private sealed class Label
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Label" /> class.
        /// </summary>
        /// <param name="text">The label text.</param>
        public Label(string text)
        {
            Text = text;
        }

        /// <summary>Gets the label text.</summary>
        /// <value>The text.</value>
        public string Text { get; }
    }

    /// <summary>A model of two labels, the second of which may be <see langword="null" />.</summary>
    private sealed class LabelHolder
    {
        /// <summary>Gets or sets the first label.</summary>
        /// <value>The first label.</value>
        public Label? First { get; set; }

        /// <summary>Gets or sets the second label.</summary>
        /// <value>The second label.</value>
        public Label? Second { get; set; }
    }

    /// <summary>
    /// A model of one member, which <see cref="LoneSurrogateSuffixPolicy" /> names with an unpaired surrogate.
    /// </summary>
    /// <remarks>
    /// The name comes from a naming policy because a <see cref="PropertyNameAttribute" /> cannot carry one: the
    /// compiler stores an attribute's string argument as UTF-8, which replaces the surrogate.
    /// </remarks>
    private sealed class UnpairedSurrogateNameModel
    {
        /// <summary>Gets or sets the value.</summary>
        /// <value>The value.</value>
        public int Value { get; set; }
    }

    /// <summary>
    /// A converter of <see cref="object" /> that claims <see cref="Label" /> alone and writes it as a prefixed string,
    /// so it has no typed form for the type it converts.
    /// </summary>
    private sealed class LabelAsObjectConverter
        : YamlConverter<object>
    {
        /// <inheritdoc />
        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert == typeof(Label);

        /// <inheritdoc />
        public override object Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            new Label(reader.GetString()!);

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, object value, YamlSerializerOptions options) =>
            writer.WriteString("label-" + ((Label)value).Text);
    }
}
