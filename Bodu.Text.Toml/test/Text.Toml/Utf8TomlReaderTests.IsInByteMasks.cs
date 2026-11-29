// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.IsInByteMasks.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="Utf8TomlReader.IsInByteMasks" /> and the masks the reader tests the first bytes of a scanned run
/// against: each pair holds exactly the bytes the vectorized search of the same run skips.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that each scanned run's masks hold exactly the bytes the TOML grammar lets the run pass over without a
    /// check of its own: every byte value, the bytes of 128 and more among them, is tested.
    /// </summary>
    /// <param name="run">The scanned run whose masks are tested.</param>
    [TestMethod]
    [DataRow("bare key")]
    [DataRow("basic string")]
    [DataRow("literal string")]
    [DataRow("comment")]
    public void IsInByteMasks_WhenGivenAScannedRunsMasks_ShouldHoldExactlyItsPlainBytes(string run)
    {
        (ulong low, ulong high, Func<int, bool> plain) = run switch
        {
            "bare key" => (Utf8TomlReader.BareKeyBytesLow, Utf8TomlReader.BareKeyBytesHigh, (Func<int, bool>)(b => b is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-')),
            "basic string" => (Utf8TomlReader.PlainBasicStringBytesLow, Utf8TomlReader.PlainBasicStringBytesHigh, b => IsPrintableOrTab(b) && b is not ('"' or '\\')),
            "literal string" => (Utf8TomlReader.PlainLiteralStringBytesLow, Utf8TomlReader.PlainLiteralStringBytesHigh, b => IsPrintableOrTab(b) && b != '\''),
            _ => (Utf8TomlReader.PlainCommentBytesLow, Utf8TomlReader.PlainCommentBytesHigh, IsPrintableOrTab),
        };

        for (int b = 0; b < 256; b++)
            Assert.AreEqual(plain(b), Utf8TomlReader.IsInByteMasks((byte)b, low, high), string.Create(CultureInfo.InvariantCulture, $"byte 0x{b:X2}"));
    }

    /// <summary>
    /// Indicates whether a byte is tab or a printable ASCII character, from the space to the tilde.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns><see langword="true" /> for tab and the bytes from 0x20 to 0x7E.</returns>
    private static bool IsPrintableOrTab(int b) =>
        b == '\t' || b is >= 0x20 and <= 0x7E;
}
