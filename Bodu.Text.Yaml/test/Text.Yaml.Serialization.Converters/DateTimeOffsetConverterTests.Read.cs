// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DateTimeOffsetConverterTests.Read.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml.Serialization.Converters;

public partial class DateTimeOffsetConverterTests
{
    /// <summary>
    /// Verifies that the converter reads the root scalar of each document exactly as it has always read it: a null
    /// scalar as the default value, and any other as the invariant culture's lenient parser reads the scalar's text with
    /// <see cref="DateTimeStyles.RoundtripKind" />, ticks and offset included, throwing the exception that parser throws,
    /// with its message, for a text it rejects.
    /// </summary>
    [TestMethod]
    public void Read_WhenScalarIsADateOrNearOne_ShouldReadAsTheLenientParserReads()
    {
        var failures = new List<string>();
        foreach (string document in DateTimeConverterTests.Documents)
        {
            string expected = DescribeRead(document, withConverter: false);
            string actual = DescribeRead(document, withConverter: true);
            if (actual != expected)
                failures.Add($"[{document}]: the converter gives {actual}, the lenient parser {expected}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that the converter reads a string scalar in the round-trip form, plain or quoted, from its UTF-8 bytes,
    /// allocating nothing, and reads the value, ticks and offset, the lenient parser gives its text.
    /// </summary>
    /// <param name="document">A document whose root scalar is in the round-trip form.</param>
    [TestMethod]
    [DataRow("2025-04-01T09:30:15.0000000+10:00")]
    [DataRow("'2026-02-03T04:05:06Z'")]
    [DataRow("\"2026-02-03T04:05:06.5-09:30\"")]
    public void Read_WhenScalarIsTheRoundTripForm_ShouldReadItWithoutAllocating(string document)
    {
        var converter = new DateTimeOffsetConverter();
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(document));
        _ = reader.Read();
        _ = converter.Read(ref reader, typeof(DateTimeOffset), s_options);

        long before = GC.GetAllocatedBytesForCurrentThread();
        DateTimeOffset value = converter.Read(ref reader, typeof(DateTimeOffset), s_options);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated, document);
        Assert.AreEqual(DescribeRead(document, withConverter: false), string.Create(CultureInfo.InvariantCulture, $"{value.Ticks} {value.Offset}"), document);
    }
}
