// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecsTests.Format.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatScalarCodecsTests
{
    /// <summary>
    /// Verifies that every codec, under both policies, writes each edge value of its type, into the buffer the binders
    /// give it, as exactly the text the string codec writes.
    /// </summary>
    [TestMethod]
    public void Format_WhenValueIsAnEdgeCase_ShouldWriteWhatInvariantScalarCodecWrites()
    {
        List<string> failures = CheckEveryType(nameof(CheckFormat), 0, FlatMemberAccessor.Utf8BufferLength);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec whose text does not fit the buffer returns the text instead, exactly as the string codec
    /// writes it, for an empty buffer and for one of four bytes.
    /// </summary>
    /// <param name="bufferLength">The length of the buffer.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(4)]
    public void Format_WhenBufferIsTooShort_ShouldReturnWhatInvariantScalarCodecWrites(int bufferLength)
    {
        List<string> failures = CheckEveryType(nameof(CheckFormat), 0, bufferLength);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that a number too long for the binders' buffer, a <see cref="System.Numerics.BigInteger" /> of more than
    /// sixty-four digits, is returned as text rather than written to the buffer.
    /// </summary>
    [TestMethod]
    public void Format_WhenNumberIsLongerThanTheBuffer_ShouldReturnTheText()
    {
        System.Numerics.BigInteger value = -System.Numerics.BigInteger.Pow(7, 200);
        byte[] buffer = new byte[FlatMemberAccessor.Utf8BufferLength];

        FlatFormatResult result = GetCodec<System.Numerics.BigInteger>().Format(value, InvariantScalarCodec.Policy.Configuration, buffer, out int written, out string? text);

        Assert.AreEqual(FlatFormatResult.String, result);
        Assert.AreEqual(0, written);
        Assert.AreEqual(InvariantScalarCodec.Format(value, InvariantScalarCodec.Policy.Configuration), text);
    }

    /// <summary>
    /// Verifies that every codec, under both policies, writes each of a set of seeded random values of its type as
    /// exactly the text the string codec writes, into the binders' buffer and into one of eight bytes.
    /// </summary>
    /// <param name="bufferLength">The length of the buffer.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow(FlatMemberAccessor.Utf8BufferLength)]
    [DataRow(8)]
    public void Format_WhenValueIsRandom_ShouldWriteWhatInvariantScalarCodecWrites(int bufferLength)
    {
        List<string> failures = CheckEveryType(nameof(CheckFormat), 3000, bufferLength);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Checks that a codec writes each of its type's values as the string codec writes it: as UTF-8 in the buffer, or as
    /// the text itself when the codec returns text.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="randomCount">The number of random values beside the edge values.</param>
    /// <param name="bufferLength">The length of the buffer.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckFormat<T>(int randomCount, int bufferLength)
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        byte[] buffer = new byte[bufferLength];
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (object? boxed in CreateValues(typeof(T), randomCount))
            {
                string expected = InvariantScalarCodec.Format(boxed, kind, policy);
                FlatFormatResult result = codec.Format((T)boxed!, policy, buffer, out int written, out string? text);
                bool same = result switch
                {
                    FlatFormatResult.Utf8 => text is null && buffer.AsSpan(0, written).SequenceEqual(Encoding.UTF8.GetBytes(expected)),
                    FlatFormatResult.String => written == 0 && string.Equals(text, expected, StringComparison.Ordinal),
                    _ => false,
                };

                if (!same)
                {
                    string actual = result == FlatFormatResult.Utf8 ? Show(buffer.AsSpan(0, written).ToArray()) : ShowValue(text);
                    failures.Add($"{typeof(T)} {policy} {ShowValue(boxed)}: the codec gives {result} {actual}, the string codec {Show(expected)}");
                }
            }
        }

        return failures;
    }
}
