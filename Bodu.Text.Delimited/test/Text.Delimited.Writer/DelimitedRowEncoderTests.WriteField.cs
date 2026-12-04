// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedRowEncoderTests.WriteField.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.Delimited.Writer;

public sealed partial class DelimitedRowEncoderTests
{
    /// <summary>
    /// Verifies that, in every dialect, before and after the first row, each field of up to two characters over the
    /// characters that matter to some dialect, alone in its row and first or last of two, is encoded exactly as the
    /// replaced rules write it.
    /// </summary>
    [TestMethod]
    public void WriteField_WhenFieldIsShortText_ShouldEncodeAsTheReplacedRulesWriteIt()
    {
        var rows = new List<string[]>();
        foreach (string field in CreateShortFields(2))
        {
            rows.Add([field]);
            rows.Add([field, "x"]);
            rows.Add(["x", field]);
        }

        List<string> failures = CheckRows(rows);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that, in every dialect, before and after the first row, seeded random rows of text fields are encoded
    /// exactly as the replaced rules write them.
    /// </summary>
    [TestMethod]
    public void WriteField_WhenRowsAreRandomText_ShouldEncodeAsTheReplacedRulesWriteThem()
    {
        List<string> failures = CheckRows(CreateRandomRows(1500));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that fields longer than the encoder's first buffer, plain and quoted, grow it and are encoded exactly as
    /// the replaced rules write them.
    /// </summary>
    [TestMethod]
    public void WriteField_WhenFieldsOutgrowTheBuffer_ShouldEncodeAsTheReplacedRulesWriteThem()
    {
        string[][] rows =
        [
            [new string('a', 5000)],
            [new string('"', 3000), "b"],
            [string.Concat(Enumerable.Repeat("\u00E9,", 800)), new string(' ', 1500)],
        ];

        List<string> failures = CheckRows(rows);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that, in every dialect, each text the typed codecs write as UTF-8 under the Delimited policy, encoded from
    /// its bytes, is encoded exactly as the same text encoded as text, alone in its row and first or last of two.
    /// </summary>
    [TestMethod]
    public void WriteField_WhenFieldIsWhatACodecWritesAsUtf8_ShouldEncodeAsTheTextIsEncoded()
    {
        var failures = new List<string>();
        foreach (Type type in FlatScalarCodecsTests.ScalarTypes)
        {
            FlatScalarKind kind = InvariantScalarCodec.Classify(type);
            if (kind is FlatScalarKind.String or FlatScalarKind.Char or FlatScalarKind.Enum or FlatScalarKind.Uri)
                continue;

            foreach (object? value in FlatScalarCodecsTests.CreateValues(type, 30))
            {
                string text = InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Delimited);
                byte[] utf8 = Encoding.UTF8.GetBytes(text);
                foreach (DelimitedWriterOptions options in s_dialects)
                {
                    for (int shape = 0; shape < 3; shape++)
                    {
                        byte[] fromBytes = EncodeMixedRow(utf8, shape, options);
                        byte[] fromText = EncodeRow(shape switch { 0 => [text], 1 => [text, "x"], _ => ["x", text] }, options, rowWritten: true);
                        if (!fromBytes.AsSpan().SequenceEqual(fromText))
                            failures.Add($"{type} {text} shape {shape} delimiter {options.EffectiveDelimiter}: {Encoding.UTF8.GetString(fromBytes)}, expected {Encoding.UTF8.GetString(fromText)}");
                    }
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that many more seeded random rows, and every field of up to three characters, are encoded exactly as the
    /// replaced rules write them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteField_WhenRowsAreRandomOrShort_ForAWideSweep_ShouldEncodeAsTheReplacedRulesWriteThem()
    {
        List<string[]> rows = CreateRandomRows(50_000);
        foreach (string field in CreateShortFields(3))
            rows.Add([field]);

        List<string> failures = CheckRows(rows);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Checks each row, in every dialect, before and after the first row, against the replaced rules.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckRows(IEnumerable<string[]> rows)
    {
        var failures = new List<string>();
        foreach (string[] row in rows)
        {
            foreach (DelimitedWriterOptions options in s_dialects)
            {
                foreach (bool rowWritten in (bool[])[false, true])
                {
                    byte[] actual = EncodeRow(row, options, rowWritten);
                    byte[] expected = DelimitedQuotingReference.RowBytes(row, options, rowWritten);
                    if (!actual.AsSpan().SequenceEqual(expected))
                        failures.Add($"[{string.Join(" | ", row.Select(static field => Convert.ToHexString(Encoding.UTF8.GetBytes(field))))}] delimiter {options.EffectiveDelimiter} rowWritten {rowWritten}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
                }
            }
        }

        return failures;
    }

    /// <summary>
    /// Encodes a row in which one field is given as ASCII bytes: alone, first of two, or last of two.
    /// </summary>
    /// <param name="ascii">The field's bytes.</param>
    /// <param name="shape">0 for the field alone, 1 for it first, 2 for it last.</param>
    /// <param name="options">The dialect.</param>
    /// <returns>The row's bytes.</returns>
    private static byte[] EncodeMixedRow(byte[] ascii, int shape, DelimitedWriterOptions options)
    {
        var encoder = new DelimitedRowEncoder(options);
        try
        {
            if (shape == 2)
                encoder.WriteField("x", isOnly: false, rowWritten: true);

            encoder.WriteField(ascii, isOnly: shape == 0);
            if (shape == 1)
                encoder.WriteField("x", isOnly: false, rowWritten: true);

            encoder.EndRow();
            return encoder.Written.ToArray();
        }
        finally
        {
            encoder.Dispose();
        }
    }
}
