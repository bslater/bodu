// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedSerializerTests.Binding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Reflection;
using System.Text;

using Bodu.Text.Delimited.Reader;
using Bodu.Text.Delimited.Writer;
using Bodu.Text.Serialization;

namespace Bodu.Text.Delimited;

/// <summary>
/// Contains the binding tests for <see cref="DelimitedSerializer" />, which binds each record's members from the ranges of
/// its fields and encodes each record through typed accessors before writing it: they hold every scalar type to the
/// string codec, and the order of construction, callbacks and setters, the exceptions, the partial output, the streaming
/// writer and concurrency to what the reflection path gave.
/// </summary>
public partial class DelimitedSerializerTests
{
    /// <summary>
    /// Verifies that each record is created and its callbacks run around setters that run in member order, whatever
    /// order the header lists the columns in.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenColumnsAreOutOfMemberOrder_ShouldSetMembersInMemberOrderBetweenTheCallbacks()
    {
        List<OrderLoggingRecord> records = DelimitedSerializer.Deserialize<OrderLoggingRecord>("Third,Second,First\n2.5,b,3\n");

        Assert.HasCount(1, records);
        CollectionAssert.AreEqual(
            new[] { "ctor", "OnDeserializing", "First=3", "Second=b", "Third=2.5", "OnDeserialized" },
            records[0].GetLog().ToArray());
    }

    /// <summary>
    /// Verifies that a document whose later record is malformed throws before any record is created, so that no
    /// constructor, callback or setter runs.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenALaterRecordIsMalformed_ShouldThrowBeforeCreatingAnyRecord()
    {
        int before = OrderLoggingRecord.Constructed;

        _ = Assert.ThrowsExactly<DelimitedFormatException>(() =>
        {
            _ = DelimitedSerializer.Deserialize<OrderLoggingRecord>("First,Second\n1,a\n2,\"open\n");
        });

        Assert.AreEqual(before, OrderLoggingRecord.Constructed);
    }

    /// <summary>
    /// Verifies that, for every scalar type, the field read from a record written for each edge and seeded value, and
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
    /// Verifies that, for every scalar type, records are written exactly as the replaced writer rules write the header
    /// and the string codec's text, by <c>Serialize</c> to a buffer writer and by the streaming <c>SerializeAsync</c> over
    /// an asynchronous sequence alike.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAMemberIsOfAnyScalarType_ShouldWriteWhatTheStringCodecWrites()
    {
        List<string> failures = CheckEveryScalarType(nameof(CheckSerializeScalar));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that a record of forty columns, listed in reverse, binds every member.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTheRecordHasFortyColumns_ShouldBindEveryMember()
    {
        int[] order = [.. Enumerable.Range(0, 40).Reverse()];
        string document = string.Join(',', order.Select(static i => $"M{i:00}")) + "\n" + string.Join(',', order.Select(static i => (i * 3).ToString(CultureInfo.InvariantCulture))) + "\n";

        List<FortyMemberRecord> records = DelimitedSerializer.Deserialize<FortyMemberRecord>(document);

        Assert.HasCount(1, records);
        foreach (PropertyInfo property in typeof(FortyMemberRecord).GetProperties())
            Assert.AreEqual(int.Parse(property.Name.AsSpan(1), CultureInfo.InvariantCulture) * 3, property.GetValue(records[0]), property.Name);
    }

    /// <summary>
    /// Verifies that concurrent deserializations of one type each bind their own document, each document laid out
    /// differently, so that one bound from another's ranges would read the wrong bytes.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCalledConcurrently_ShouldBindEachDocument()
    {
        var options = new DelimitedSerializerOptions();
        var results = new List<OrderLoggingRecord>[200];

        Parallel.For(0, results.Length, i => results[i] = DelimitedSerializer.Deserialize<OrderLoggingRecord>($"Second,First,Third\ns{i}{new string('p', i % 23)},{i},\n\"t{i}\",{i + 1},1.5\n", options));

        for (int i = 0; i < results.Length; i++)
        {
            Assert.HasCount(2, results[i]);
            Assert.AreEqual(i, results[i][0].First);
            Assert.AreEqual("s" + i.ToString(CultureInfo.InvariantCulture) + new string('p', i % 23), results[i][0].Second);
            Assert.IsNull(results[i][0].Third);
            Assert.AreEqual(i + 1, results[i][1].First);
            Assert.AreEqual(1.5, results[i][1].Third);
        }
    }

    /// <summary>
    /// Verifies that a getter that throws in the middle of a record stops the serialization with the exception
    /// reflection gives, after the records before it and with nothing of its own record written.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAGetterThrows_ShouldWriteNothingOfThatRecord()
    {
        var buffer = new ArrayBufferWriter<byte>();
        ThrowingGetterRecord[] records = [new() { First = 1, Second = 2 }, new() { First = 3, Second = 13 }, new() { First = 5, Second = 6 }];

        var ex = Assert.ThrowsExactly<TargetInvocationException>(() =>
        {
            DelimitedSerializer.Serialize(buffer, records);
        });

        Assert.AreEqual("First,Second\r\n1,2\r\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidOperationException>(ex.InnerException);
    }

    /// <summary>
    /// Runs a generic check once for every scalar type and gathers what each reports.
    /// </summary>
    /// <param name="check">The name of the generic check method, with one type parameter.</param>
    /// <returns>The failures every check reported.</returns>
    private static List<string> CheckEveryScalarType(string check)
    {
        MethodInfo method = typeof(DelimitedSerializerTests).GetMethod(check, BindingFlags.NonPublic | BindingFlags.Static)!;
        var failures = new List<string>();
        foreach (Type type in FlatScalarCodecsTests.ScalarTypes)
            failures.AddRange((List<string>)method.MakeGenericMethod(type).Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [], CultureInfo.InvariantCulture)!);

        return failures;
    }

    /// <summary>
    /// Reads back the text the reader returns for the single field of a document's single record.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The field's text, or <see langword="null" /> if the document holds no field.</returns>
    private static string? ReadField(byte[] document)
    {
        var reader = new Utf8DelimitedReader(document);
        string? value = null;
        while (reader.Read())
        {
            if (reader.TokenType == DelimitedTokenType.String)
                value = reader.GetString();
        }

        return value;
    }

    /// <summary>
    /// Checks that a record of one member of a scalar type binds, from records written for the type's values and for
    /// variants of them, what the string codec parses, or throws what its failure gave.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckDeserializeScalar<T>()
    {
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        byte[] header = DelimitedQuotingReference.RowBytes(["Value"], default, rowWritten: false);
        var failures = new List<string>();
        foreach (object? value in FlatScalarCodecsTests.CreateValues(typeof(T), 20))
        {
            string text = InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Delimited);
            foreach (string candidate in (string[])[text, " " + text + "\t", text + "x", "\u00A0", " "])
            {
                byte[] document = [.. header, .. DelimitedQuotingReference.RowBytes([candidate], default, rowWritten: true)];
                string read = ReadField(document)!;
                object? expected = null;
                Exception? expectedException = null;
                try
                {
                    expected = InvariantScalarCodec.Parse(read, typeof(T), InvariantScalarCodec.Policy.Delimited);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
                {
                    expectedException = ex;
                }

                string label = $"{typeof(T)} {FlatScalarCodecsTests.Show(read)}";
                try
                {
                    List<One<T>> records = DelimitedSerializer.Deserialize<One<T>>(document);
                    if (expectedException is not null)
                        failures.Add($"{label}: bound {FlatScalarCodecsTests.ShowValue(records[0].Value)}, expected {expectedException.GetType().Name}");
                    else if (records.Count != 1 || !FlatScalarCodecsTests.AreSame(expected, records[0].Value))
                        failures.Add($"{label}: bound {records.Count} record(s), expected {FlatScalarCodecsTests.ShowValue(expected)}");
                }
                catch (DelimitedSerializationException ex)
                {
                    string message = string.Format(CultureInfo.CurrentCulture, DelimitedResourceStrings.Format_Invalid_DelimitedValueConversion, "Value", typeof(T));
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
    /// Checks that records of one member of a scalar type are written, buffered and streamed, as the replaced writer
    /// rules write the header and the string codec's text.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckSerializeScalar<T>()
    {
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        List<object?> values = FlatScalarCodecsTests.CreateValues(typeof(T), 20);
        var records = values.Select(static value => new One<T> { Value = (T)value! }).ToList();

        var expected = new List<byte>(DelimitedQuotingReference.RowBytes(["Value"], default, rowWritten: false));
        foreach (object? value in values)
            expected.AddRange(DelimitedQuotingReference.RowBytes([InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Delimited)], default, rowWritten: true));

        var buffer = new ArrayBufferWriter<byte>();
        DelimitedSerializer.Serialize(buffer, records);
        using var stream = new MemoryStream();
        DelimitedSerializer.SerializeAsync(stream, ToSynchronousAsyncEnumerable(records)).AsTask().GetAwaiter().GetResult();

        var failures = new List<string>();
        if (!buffer.WrittenSpan.SequenceEqual(expected.ToArray()))
            failures.Add($"{typeof(T)} buffered: {Convert.ToHexString(buffer.WrittenSpan)}, expected {Convert.ToHexString(expected.ToArray())}");

        if (!stream.ToArray().AsSpan().SequenceEqual(expected.ToArray()))
            failures.Add($"{typeof(T)} streamed: {Convert.ToHexString(stream.ToArray())}, expected {Convert.ToHexString(expected.ToArray())}");

        return failures;
    }
}
