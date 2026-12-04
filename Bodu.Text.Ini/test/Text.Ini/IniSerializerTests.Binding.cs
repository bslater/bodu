// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniSerializerTests.Binding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Reflection;
using System.Text;

using Bodu.Text.Ini.Reader;
using Bodu.Text.Ini.Writer;
using Bodu.Text.Serialization;

namespace Bodu.Text.Ini;

/// <summary>
/// Contains the binding tests for <see cref="IniSerializer" />, which binds a record's members from the ranges of the
/// normalized document and writes them through typed accessors: they hold every scalar type to the string codec, and the
/// order of construction, callbacks and setters, the exceptions, the partial output, and nesting and concurrency to what
/// the reflection path gave.
/// </summary>
public partial class IniSerializerTests
{
    /// <summary>
    /// The document <see cref="NestingConfig" /> deserializes inside its callback, its value at an offset other than the
    /// outer value's, so that an outer member bound from the inner document's ranges would read the wrong bytes.
    /// </summary>
    private const string NestedDocument = "# the inner record\nValue=7\n";

    /// <summary>
    /// Verifies that the instance is created and its callbacks run around setters that run in member order, whatever
    /// order the document lists the keys in.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeysAreOutOfMemberOrder_ShouldSetMembersInMemberOrderBetweenTheCallbacks()
    {
        OrderLoggingConfig config = IniSerializer.Deserialize<OrderLoggingConfig>("Third=2.5\nSecond=b\nFirst=3\n");

        CollectionAssert.AreEqual(
            new[] { "ctor", "OnDeserializing", "First=3", "Second=b", "Third=2.5", "OnDeserialized" },
            config.GetLog().ToArray());
    }

    /// <summary>
    /// Verifies that a document malformed after a key that names a member throws before the instance is created, so
    /// that no constructor, callback or setter runs.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTheDocumentIsMalformedAfterAMatchedKey_ShouldThrowBeforeCreatingTheInstance()
    {
        int before = OrderLoggingConfig.Constructed;

        _ = Assert.ThrowsExactly<IniFormatException>(() =>
        {
            _ = IniSerializer.Deserialize<OrderLoggingConfig>("First=1\n[open\n");
        });

        Assert.AreEqual(before, OrderLoggingConfig.Constructed);
    }

    /// <summary>
    /// Verifies that, for every scalar type, the value read from an entry for each edge and seeded value, and for
    /// variants the typed codecs decline, binds exactly the value the string codec parses from the text the reader
    /// returns, or throws the exception the string codec's failure gave, its message and inner exception included.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAMemberIsOfAnyScalarType_ShouldBindWhatTheStringCodecParses()
    {
        List<string> failures = CheckEveryScalarType(nameof(CheckDeserializeScalar));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that, for every scalar type and ignore condition, a record is written exactly as the writer writes the
    /// string codec's text, a skipped value not at all, and a value the writer refuses throws as it did, after its key.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAMemberIsOfAnyScalarType_ShouldWriteWhatTheStringCodecWrites()
    {
        List<string> failures = CheckEveryScalarType(nameof(CheckSerializeScalar));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that a type of more members than the binders keep on the stack binds every member.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTheTypeHasMoreMembersThanTheStackHolds_ShouldBindEveryMember()
    {
        string document = string.Concat(Enumerable.Range(0, 40).Reverse().Select(static i => $"M{i:00}={i * 3}\n"));

        FortyMemberConfig config = IniSerializer.Deserialize<FortyMemberConfig>(document);

        PropertyInfo[] properties = typeof(FortyMemberConfig).GetProperties();
        Assert.HasCount(40, properties);
        foreach (PropertyInfo property in properties)
            Assert.AreEqual(int.Parse(property.Name.AsSpan(1), CultureInfo.InvariantCulture) * 3, property.GetValue(config), property.Name);
    }

    /// <summary>
    /// Verifies that a deserialization run from inside another's deserializing callback, after the outer document is
    /// read and before its members are set, binds both records, on a thread that already holds the storage a table keeps.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCalledFromACallbackOfAnother_ShouldBindBothRecords()
    {
        _ = IniSerializer.Deserialize<One<int>>(NestedDocument);

        NestingConfig config = IniSerializer.Deserialize<NestingConfig>("Outer=5\n");
        One<int>? inner = config.GetInner();

        Assert.AreEqual(5, config.Outer);
        Assert.IsNotNull(inner);
        Assert.AreEqual(7, inner.Value);
    }

    /// <summary>
    /// Verifies that concurrent deserializations of one type each bind their own document, each document laid out
    /// differently, so that one bound from another's ranges would read the wrong bytes.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCalledConcurrently_ShouldBindEachDocument()
    {
        var options = new IniSerializerOptions();
        var results = new OrderLoggingConfig[200];

        Parallel.For(0, results.Length, i => results[i] = IniSerializer.Deserialize<OrderLoggingConfig>($"; {new string('x', i % 23)}\nSecond=s{i}\nFirst={i}\nThird=\n", options));

        for (int i = 0; i < results.Length; i++)
        {
            Assert.AreEqual(i, results[i].First);
            Assert.AreEqual("s" + i.ToString(CultureInfo.InvariantCulture), results[i].Second);
            Assert.IsNull(results[i].Third);
        }
    }

    /// <summary>
    /// Verifies that a member whose name is not a key throws, wrapping the writer's exception, before any of its entry is
    /// written, after the entries of the members before it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAMemberNameIsNotAKey_ShouldThrowBeforeWritingItsEntry()
    {
        var buffer = new ArrayBufferWriter<byte>();

        var ex = Assert.ThrowsExactly<IniSerializationException>(() =>
        {
            IniSerializer.Serialize(buffer, new UnwritableNameConfig());
        });

        Assert.AreEqual("A=1\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Op_Invalid_IniUnwritableKey, string.Empty, "not=key"), ex.Message);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<ArgumentException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a value the writer refuses throws, wrapping the writer's exception, after its key is written.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAValueIsNotWritable_ShouldThrowAfterWritingItsKey()
    {
        var buffer = new ArrayBufferWriter<byte>();

        var ex = Assert.ThrowsExactly<IniSerializationException>(() =>
        {
            IniSerializer.Serialize(buffer, new One<string> { Value = " padded" });
        });

        Assert.AreEqual("Value=", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Op_Invalid_IniUnwritableValue, string.Empty, "Value"), ex.Message);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<ArgumentException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a string member holding any ASCII character, or a character beyond ASCII, at the start, in the middle
    /// or at the end of a value of each length either side of the vector widths, as a global key and in a section, is
    /// written exactly as the writer's public members write it, and that a value the writer refuses throws the writer's
    /// exception, wrapped, after the entry's key.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAStringMemberHoldsAnyCharacterAtAnyPosition_ShouldWriteAsTheWritersMembersWriteIt()
    {
        var failures = new List<string>();
        foreach (string value in PlacedCharacterTexts.Create())
        {
            foreach (string section in (string[])[string.Empty, "Section"])
            {
                var expected = new ArrayBufferWriter<byte>();
                ArgumentException? refusal = WriteEntryThroughWriter(expected, section, value);
                string expectedOutcome = refusal is null
                    ? "written"
                    : $"{string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Op_Invalid_IniUnwritableValue, section, "Value")} / {refusal.Message}";

                var buffer = new ArrayBufferWriter<byte>();
                string outcome = "written";
                try
                {
                    if (section.Length == 0)
                        IniSerializer.Serialize(buffer, new One<string> { Value = value });
                    else
                        IniSerializer.Serialize(buffer, new OneInSection<string> { Section = new One<string> { Value = value } });
                }
                catch (IniSerializationException ex) when (ex.InnerException?.GetType() == typeof(ArgumentException))
                {
                    outcome = $"{ex.Message} / {ex.InnerException.Message}";
                }

                if (!buffer.WrittenSpan.SequenceEqual(expected.WrittenSpan) || outcome != expectedOutcome)
                    failures.Add($"[{section}] {FlatScalarCodecsTests.Show(value)}: {Convert.ToHexString(buffer.WrittenSpan)} {outcome}, expected {Convert.ToHexString(expected.WrittenSpan)} {expectedOutcome}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that a global string member asks a caller's buffer writer for a buffer of exactly the entry's length once,
    /// and advances it by that length once, whatever characters a writable value holds, and that a value the writer
    /// refuses asks for and advances by its key alone.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAStringMemberIsWritten_ShouldAskTheBufferWriterForTheEntryOnce()
    {
        var failures = new List<string>();
        foreach (string value in PlacedCharacterTexts.Create())
        {
            var destination = new RecordingBufferWriter();
            bool refused = false;
            try
            {
                IniSerializer.Serialize(destination, new One<string> { Value = value });
            }
            catch (IniSerializationException ex) when (ex.InnerException?.GetType() == typeof(ArgumentException))
            {
                refused = true;
            }

            int length = destination.WrittenSpan.Length;
            string calls = string.Join(", ", destination.Calls);
            string expected = refused ? "GetSpan(6), Advance(6)" : $"GetSpan({length}), Advance({length})";
            if (calls != expected || refused == Utf8IniWriter.IsWritableValue(value))
                failures.Add($"{FlatScalarCodecsTests.Show(value)}: {calls}, refused {refused}, expected {expected}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Writes one <c>Value</c> entry, in a section or as a global key, through the writer's public members.
    /// </summary>
    /// <param name="destination">The buffer the entry is written to.</param>
    /// <param name="section">The name of the section, or an empty string for a global key.</param>
    /// <param name="value">The value.</param>
    /// <returns>
    /// The writer's exception when it refuses the value, after the section header and the key are written; otherwise
    /// <see langword="null" />.
    /// </returns>
    private static ArgumentException? WriteEntryThroughWriter(ArrayBufferWriter<byte> destination, string section, string value)
    {
        var writer = new Utf8IniWriter(destination);
        if (section.Length > 0)
            writer.WriteSectionHeader(section);

        writer.WritePropertyName("Value");
        ArgumentException? refusal = null;
        try
        {
            writer.WriteString(value);
        }
        catch (ArgumentException ex)
        {
            refusal = ex;
        }

        writer.Flush();
        return refusal;
    }

    /// <summary>
    /// Runs a generic check once for every scalar type and gathers what each reports.
    /// </summary>
    /// <param name="check">The name of the generic check method, with one type parameter.</param>
    /// <returns>The failures every check reported.</returns>
    private static List<string> CheckEveryScalarType(string check)
    {
        MethodInfo method = typeof(IniSerializerTests).GetMethod(check, BindingFlags.NonPublic | BindingFlags.Static)!;
        var failures = new List<string>();
        foreach (Type type in FlatScalarCodecsTests.ScalarTypes)
            failures.AddRange((List<string>)method.MakeGenericMethod(type).Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [], CultureInfo.InvariantCulture)!);

        return failures;
    }

    /// <summary>
    /// Reads back the text the reader returns for the single value of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The value's text.</returns>
    private static string ReadValue(byte[] document)
    {
        var reader = new Utf8IniReader(document);
        string? value = null;
        while (reader.Read())
        {
            if (reader.TokenType == IniTokenType.String)
                value = reader.GetString();
        }

        return value!;
    }

    /// <summary>
    /// Checks that a record of one member of a scalar type binds, from entries for the type's values and for variants of
    /// them, what the string codec parses, or throws what its failure gave.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckDeserializeScalar<T>()
    {
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        var failures = new List<string>();
        foreach (object? value in FlatScalarCodecsTests.CreateValues(typeof(T), 20))
        {
            string text = InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Configuration);
            foreach (string candidate in (string[])[text, " " + text + "\t", text + "x", "\"" + text])
            {
                if (candidate.AsSpan().ContainsAny('\r', '\n'))
                    continue;

                byte[] document = Encoding.UTF8.GetBytes("Value=" + candidate + "\n");
                string read = ReadValue(document);
                object? expected = null;
                Exception? expectedException = null;
                try
                {
                    expected = InvariantScalarCodec.Parse(read, typeof(T), InvariantScalarCodec.Policy.Configuration);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
                {
                    expectedException = ex;
                }

                string label = $"{typeof(T)} {FlatScalarCodecsTests.Show(read)}";
                try
                {
                    One<T> record = IniSerializer.Deserialize<One<T>>(document);
                    if (expectedException is not null)
                        failures.Add($"{label}: bound {FlatScalarCodecsTests.ShowValue(record.Value)}, expected {expectedException.GetType().Name}");
                    else if (!FlatScalarCodecsTests.AreSame(expected, record.Value))
                        failures.Add($"{label}: bound {FlatScalarCodecsTests.ShowValue(record.Value)}, expected {FlatScalarCodecsTests.ShowValue(expected)}");
                }
                catch (IniSerializationException ex)
                {
                    string message = string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Format_Invalid_IniValueConversion, "Value", typeof(T));
                    if (expectedException is null)
                        failures.Add($"{label}: threw {ex.Message}, expected {FlatScalarCodecsTests.ShowValue(expected)}");
                    else if (ex.Message != message || ex.InnerException?.GetType() != expectedException.GetType() || ex.InnerException.Message != expectedException.Message)
                        failures.Add($"{label}: threw {ex.Message} / {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}, expected {message} / {expectedException.GetType().Name}: {expectedException.Message}");
                }
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks that a record of one member of a scalar type is written, under every ignore condition, as the writer writes
    /// the string codec's text, not at all when the value is skipped, and with the writer's exception after its key when
    /// the writer refuses the text.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckSerializeScalar<T>()
    {
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        var failures = new List<string>();
        foreach (IgnoreCondition condition in Enum.GetValues<IgnoreCondition>())
        {
            var options = new IniSerializerOptions { DefaultIgnoreCondition = condition };
            foreach (object? value in FlatScalarCodecsTests.CreateValues(typeof(T), 20))
            {
                string text = InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Configuration);
                bool skipped = FlatBinding.ShouldSkipOnWrite(value, typeof(T), memberCondition: null, condition);
                bool writable = Utf8IniWriter.IsWritableValue(text);
                string expected = skipped ? string.Empty : writable ? "Value=" + text + "\n" : "Value=";
                var buffer = new ArrayBufferWriter<byte>();
                string outcome = "written";
                try
                {
                    IniSerializer.Serialize(buffer, new One<T> { Value = (T)value! }, options);
                }
                catch (IniSerializationException ex) when (ex.InnerException is ArgumentException)
                {
                    outcome = ex.Message;
                }

                string expectedOutcome = skipped || writable
                    ? "written"
                    : string.Format(CultureInfo.CurrentCulture, IniResourceStrings.Op_Invalid_IniUnwritableValue, string.Empty, "Value");
                if (!buffer.WrittenSpan.SequenceEqual(Encoding.UTF8.GetBytes(expected)) || outcome != expectedOutcome)
                    failures.Add($"{typeof(T)} {condition} {FlatScalarCodecsTests.ShowValue(value)}: {Convert.ToHexString(buffer.WrittenSpan)} {outcome}, expected {FlatScalarCodecsTests.Show(expected)} {expectedOutcome}");
            }
        }

        return failures;
    }
}
