// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DotEnvSerializerTests.Binding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Reflection;
using System.Text;

using Bodu.Text.DotEnv.Reader;
using Bodu.Text.DotEnv.Writer;
using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv;

/// <summary>
/// Contains the binding tests for <see cref="DotEnvSerializer" />, which bind a record's members as its entries are read
/// and write them through typed accessors: they hold every scalar type to the string codec, and the order of
/// construction, callbacks and setters, the exceptions, and nesting and concurrency to what the reflection path gave.
/// </summary>
public partial class DotEnvSerializerTests
{
    /// <summary>
    /// The document <see cref="NestingConfig" /> deserializes inside its callback, its value at an offset other than the
    /// outer value's, so that an outer member bound from the inner document's ranges would read the wrong bytes.
    /// </summary>
    private const string NestedDocument = "# the inner record\nValue=7\n";

    /// <summary>
    /// Verifies that the instance is created and its callbacks run around setters that run in member order, each member
    /// given the last of its entries, whatever order the document lists them in.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEntriesAreOutOfMemberOrder_ShouldSetMembersInMemberOrderBetweenTheCallbacks()
    {
        OrderLoggingConfig config = DotEnvSerializer.Deserialize<OrderLoggingConfig>("Third=2.5\nSecond=b\nFirst=1\nFirst=3\n");

        CollectionAssert.AreEqual(
            new[] { "ctor", "OnDeserializing", "First=3", "Second=b", "Third=2.5", "OnDeserialized" },
            config.GetLog().ToArray());
    }

    /// <summary>
    /// Verifies that a document malformed after an entry that names a member throws before the instance is created, so
    /// that no constructor, callback or setter runs.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTheDocumentIsMalformedAfterAMatchedKey_ShouldThrowBeforeCreatingTheInstance()
    {
        int before = OrderLoggingConfig.Constructed;

        _ = Assert.ThrowsExactly<DotEnvFormatException>(() =>
        {
            _ = DotEnvSerializer.Deserialize<OrderLoggingConfig>("First=1\nSecond=\"open\n");
        });

        Assert.AreEqual(before, OrderLoggingConfig.Constructed);
    }

    /// <summary>
    /// Verifies that, for every scalar type, the value read from an entry written for each edge and seeded value, and
    /// for variants the typed codecs decline, binds exactly the value the string codec parses from the text the reader
    /// returns, or throws the exception the string codec's failure gave, its message and inner exception included.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAMemberIsOfAnyScalarType_ShouldBindWhatTheStringCodecParses()
    {
        List<string> failures = CheckEveryScalarType(nameof(CheckDeserializeScalar));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that, for every scalar type and ignore condition, with the <c>export</c> prefix and without it, a record
    /// is written exactly as the writer writes the string codec's text, and a skipped value not at all.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Serialize_WhenAMemberIsOfAnyScalarType_ShouldWriteWhatTheStringCodecWrites(bool export)
    {
        List<string> failures = CheckEveryScalarType(nameof(CheckSerializeScalar), export);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that a type of more members than the binders keep on the stack binds every member.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTheTypeHasMoreMembersThanTheStackHolds_ShouldBindEveryMember()
    {
        string document = string.Concat(Enumerable.Range(0, 40).Reverse().Select(static i => $"M{i:00}={i * 3}\n"));

        FortyMemberConfig config = DotEnvSerializer.Deserialize<FortyMemberConfig>(document);

        PropertyInfo[] properties = typeof(FortyMemberConfig).GetProperties();
        Assert.HasCount(40, properties);
        foreach (PropertyInfo property in properties)
            Assert.AreEqual(int.Parse(property.Name.AsSpan(1), CultureInfo.InvariantCulture) * 3, property.GetValue(config), property.Name);
    }

    /// <summary>
    /// Verifies that a deserialization run from inside another's deserializing callback, after the outer document is
    /// read and before its members are set, binds both records.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCalledFromACallbackOfAnother_ShouldBindBothRecords()
    {
        NestingConfig config = DotEnvSerializer.Deserialize<NestingConfig>("Outer=5\n");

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
        var options = new DotEnvSerializerOptions();
        var results = new OrderLoggingConfig[200];

        Parallel.For(0, results.Length, i => results[i] = DotEnvSerializer.Deserialize<OrderLoggingConfig>($"# {new string('x', i % 23)}\nSecond=s{i}\nFirst={i}\nThird=\n", options));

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

        var ex = Assert.ThrowsExactly<DotEnvSerializationException>(() =>
        {
            DotEnvSerializer.Serialize(buffer, new UnwritableNameConfig());
        });

        Assert.AreEqual("A=1\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Op_Invalid_DotEnvUnwritableKey, "not a key"), ex.Message);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<ArgumentException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a string member holding any ASCII character, or a character beyond ASCII, at the start, in the middle
    /// or at the end of a value of each length either side of the vector widths, is written, with the <c>export</c>
    /// prefix and without it, exactly as the writer's public members write the value.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Serialize_WhenAStringMemberHoldsAnyCharacterAtAnyPosition_ShouldWriteAsTheWritersMembersWriteIt(bool export)
    {
        var options = new DotEnvSerializerOptions { WriteExportPrefix = export };
        var failures = new List<string>();
        foreach (string value in PlacedCharacterTexts.Create())
        {
            byte[] expected = WriteEntry("Value", value, export);
            var buffer = new ArrayBufferWriter<byte>();

            DotEnvSerializer.Serialize(buffer, new One<string> { Value = value }, options);

            if (!buffer.WrittenSpan.SequenceEqual(expected))
                failures.Add($"{FlatScalarCodecsTests.Show(value)}: {Convert.ToHexString(buffer.WrittenSpan)}, expected {Convert.ToHexString(expected)}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that a string member whose value is written unquoted, with the <c>export</c> prefix and without it, asks
    /// a caller's buffer writer for a buffer of exactly the entry's length once, and advances it by that length once,
    /// whatever characters the value holds.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Serialize_WhenAStringMemberIsWrittenUnquoted_ShouldAskTheBufferWriterForTheEntryOnce(bool export)
    {
        var options = new DotEnvSerializerOptions { WriteExportPrefix = export };
        var failures = new List<string>();
        foreach (string value in PlacedCharacterTexts.Create().Where(static value => !DotEnvQuotingReference.NeedsQuoting(value)))
        {
            var destination = new RecordingBufferWriter();

            DotEnvSerializer.Serialize(destination, new One<string> { Value = value }, options);

            int length = destination.WrittenSpan.Length;
            string calls = string.Join(", ", destination.Calls);
            if (calls != $"GetSpan({length}), Advance({length})")
                failures.Add($"{FlatScalarCodecsTests.Show(value)}: {calls}, expected one request and one advance of {length} bytes");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Runs a generic check once for every scalar type and gathers what each reports.
    /// </summary>
    /// <param name="check">The name of the generic check method, with one type parameter.</param>
    /// <param name="arguments">The arguments of the check.</param>
    /// <returns>The failures every check reported.</returns>
    private static List<string> CheckEveryScalarType(string check, params object[] arguments)
    {
        MethodInfo method = typeof(DotEnvSerializerTests).GetMethod(check, BindingFlags.NonPublic | BindingFlags.Static)!;
        var failures = new List<string>();
        foreach (Type type in FlatScalarCodecsTests.ScalarTypes)
            failures.AddRange((List<string>)method.MakeGenericMethod(type).Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, arguments, CultureInfo.InvariantCulture)!);

        return failures;
    }

    /// <summary>
    /// Writes one entry through the writer's public members.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    /// <returns>The entry's bytes.</returns>
    private static byte[] WriteEntry(string key, string value, bool export = false)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8DotEnvWriter(buffer, new DotEnvWriterOptions { WriteExportPrefix = export });
        writer.WritePropertyName(key);
        writer.WriteString(value);
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Reads back the text the reader returns for the single value of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The value's text.</returns>
    private static string ReadValue(byte[] document)
    {
        var reader = new Utf8DotEnvReader(document);
        string? value = null;
        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.String)
                value = reader.GetString();
        }

        return value!;
    }

    /// <summary>
    /// Checks that a record of one member of a scalar type binds, from entries written for the type's values and for
    /// variants of them, what the string codec parses, or throws what its failure gave.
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
                byte[] document = WriteEntry("Value", candidate);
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
                    One<T> record = DotEnvSerializer.Deserialize<One<T>>(document);
                    if (expectedException is not null)
                        failures.Add($"{label}: bound {FlatScalarCodecsTests.ShowValue(record.Value)}, expected {expectedException.GetType().Name}");
                    else if (!FlatScalarCodecsTests.AreSame(expected, record.Value))
                        failures.Add($"{label}: bound {FlatScalarCodecsTests.ShowValue(record.Value)}, expected {FlatScalarCodecsTests.ShowValue(expected)}");
                }
                catch (DotEnvSerializationException ex)
                {
                    string message = string.Format(CultureInfo.CurrentCulture, DotEnvResourceStrings.Format_Invalid_DotEnvValueConversion, "Value", typeof(T));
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
    /// the string codec's text, or not at all when the value is skipped.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckSerializeScalar<T>(bool export)
    {
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        var failures = new List<string>();
        foreach (IgnoreCondition condition in Enum.GetValues<IgnoreCondition>())
        {
            var options = new DotEnvSerializerOptions { DefaultIgnoreCondition = condition, WriteExportPrefix = export };
            foreach (object? value in FlatScalarCodecsTests.CreateValues(typeof(T), 20))
            {
                string expected = FlatBinding.ShouldSkipOnWrite(value, typeof(T), memberCondition: null, condition)
                    ? string.Empty
                    : Encoding.UTF8.GetString(WriteEntry("Value", InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Configuration), export));
                string actual = DotEnvSerializer.Serialize(new One<T> { Value = (T)value! }, options);
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                    failures.Add($"{typeof(T)} {condition} {FlatScalarCodecsTests.ShowValue(value)}: {FlatScalarCodecsTests.Show(actual)}, expected {FlatScalarCodecsTests.Show(expected)}");
            }
        }

        return failures;
    }
}
