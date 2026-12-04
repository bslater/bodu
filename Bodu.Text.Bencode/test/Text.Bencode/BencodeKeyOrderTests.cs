// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeKeyOrderTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that <see cref="BencodeKeyOrder" /> orders key text as the writer orders keys: by the bytes it encodes the
/// text as.
/// </summary>
[TestClass]
public partial class BencodeKeyOrderTests
{
    /// <summary>
    /// Compares two texts by their UTF-8 encodings, unpaired surrogates encoded as U+FFFD, as the writer encodes keys:
    /// the oracle the comparison is held to.
    /// </summary>
    /// <param name="x">The first text.</param>
    /// <param name="y">The second text.</param>
    /// <returns>The sign of the comparison of the two encodings.</returns>
    private static int CompareEncodings(string x, string y) =>
        Math.Sign(Encoding.UTF8.GetBytes(x).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(y)));
}
