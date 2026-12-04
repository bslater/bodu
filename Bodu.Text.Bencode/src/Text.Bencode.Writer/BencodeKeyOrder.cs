// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeKeyOrder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Bencode.Writer;

/// <summary>
/// Orders key text as canonical Bencode orders keys: by the bytes the writer encodes the text as, which is UTF-8 with
/// an unpaired surrogate encoded as U+FFFD.
/// </summary>
/// <remarks>
/// That order differs from ordinal UTF-16 order where a surrogate is involved: a character beyond the Basic
/// Multilingual Plane sorts after U+E000-U+FFFF in UTF-8 but before them in UTF-16, and an unpaired surrogate encodes
/// as U+FFFD, so two different texts can encode to the same key.
/// </remarks>
internal static class BencodeKeyOrder
{
    /// <summary>The length up to which a text is encoded on the stack to be compared.</summary>
    private const int StackEncodingLength = 256;

    /// <summary>
    /// Compares two key texts by the bytes the writer encodes them as.
    /// </summary>
    /// <param name="x">The first text.</param>
    /// <param name="y">The second text.</param>
    /// <returns>
    /// A negative number when the first text's key sorts before the second's, zero when the two encode to the same key,
    /// and a positive number when it sorts after.
    /// </returns>
    internal static int Compare(string x, string y)
    {
        int common = x.AsSpan().CommonPrefixLength(y);

        // Up to the first difference the texts encode to the same bytes, so that difference decides, as the difference
        // of two code points, unless a surrogate takes part in it or a surrogate pair could straddle it; then the two
        // texts are encoded and their bytes compared.
        bool decidesAsCodePoints = (common == 0 || !char.IsHighSurrogate(x[common - 1]))
            && (common == x.Length || !char.IsSurrogate(x[common]))
            && (common == y.Length || !char.IsSurrogate(y[common]));
        if (!decidesAsCodePoints)
            return CompareEncoded(x, y);

        if (common == x.Length)
            return common == y.Length ? 0 : -1;

        return common == y.Length ? 1 : x[common] - y[common];
    }

    /// <summary>
    /// Compares two key texts by encoding both and comparing their bytes.
    /// </summary>
    /// <param name="x">The first text.</param>
    /// <param name="y">The second text.</param>
    /// <returns>The order of the two encodings.</returns>
    private static int CompareEncoded(string x, string y)
    {
        int xCount = Encoding.UTF8.GetByteCount(x);
        int yCount = Encoding.UTF8.GetByteCount(y);
        byte[]? rented = xCount + yCount > StackEncodingLength ? ArrayPool<byte>.Shared.Rent(xCount + yCount) : null;
        Span<byte> buffer = rented is null ? stackalloc byte[StackEncodingLength] : rented;
        try
        {
            Span<byte> xBytes = buffer[..xCount];
            Span<byte> yBytes = buffer.Slice(xCount, yCount);
            _ = Encoding.UTF8.GetBytes(x, xBytes);
            _ = Encoding.UTF8.GetBytes(y, yBytes);
            return ((ReadOnlySpan<byte>)xBytes).SequenceCompareTo(yBytes);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
