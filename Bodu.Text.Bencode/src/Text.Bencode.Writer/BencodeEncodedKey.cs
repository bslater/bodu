// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeEncodedKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Text;

namespace Bodu.Text.Bencode.Writer;

/// <summary>
/// Holds a dictionary key encoded once as the writer writes it - its decimal length, a colon, and its UTF-8 bytes - so
/// that a key written for every instance of a type is copied rather than encoded each time.
/// </summary>
/// <remarks>
/// The bytes are those <see cref="Utf8BencodeWriter.WritePropertyName(string)" /> writes for the same text: an unpaired
/// surrogate is encoded as U+FFFD, so two names that differ only in their unpaired surrogates encode to the same key.
/// </remarks>
internal sealed class BencodeEncodedKey
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeEncodedKey" /> class.
    /// </summary>
    /// <param name="text">The key text.</param>
    internal BencodeEncodedKey(string text)
    {
        byte[] content = Encoding.UTF8.GetBytes(text);
        Span<byte> prefix = stackalloc byte[11];
        _ = Utf8Formatter.TryFormat(content.Length, prefix, out int digits);
        prefix[digits] = (byte)':';

        var bytes = new byte[digits + 1 + content.Length];
        prefix[..(digits + 1)].CopyTo(bytes);
        content.CopyTo(bytes, digits + 1);
        Bytes = bytes;
        ContentOffset = digits + 1;
    }

    /// <summary>
    /// Gets the key as the writer writes it: its length prefix followed by its bytes.
    /// </summary>
    /// <value>The encoded key.</value>
    internal byte[] Bytes { get; }

    /// <summary>
    /// Gets the offset of the key's bytes within <see cref="Bytes" />, just after the length prefix.
    /// </summary>
    /// <value>The length of the length prefix.</value>
    internal int ContentOffset { get; }

    /// <summary>
    /// Gets the key's UTF-8 bytes, without the length prefix, by which keys are ordered.
    /// </summary>
    /// <value>The key's bytes.</value>
    internal ReadOnlySpan<byte> Content => Bytes.AsSpan(ContentOffset);
}
