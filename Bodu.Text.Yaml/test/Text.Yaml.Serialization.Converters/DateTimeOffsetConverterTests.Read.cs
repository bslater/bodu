// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DateTimeOffsetConverterTests.Read.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Serialization.Converters;

public partial class DateTimeOffsetConverterTests
{
    /// <summary>
    /// Verifies that the converter reads the root scalar of each document exactly as it has always read it: a null
    /// scalar as the default value, and any other as the invariant culture's lenient parser reads the scalar's text with
    /// <see cref="System.Globalization.DateTimeStyles.RoundtripKind" />, ticks and offset included, throwing the
    /// exception that parser throws, with its message, for a text it rejects.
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
}
