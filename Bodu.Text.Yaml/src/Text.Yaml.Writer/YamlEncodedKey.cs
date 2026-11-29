// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlEncodedKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Yaml.Writer;

/// <summary>
/// Holds a mapping key formatted once as the writer writes it - plain when that is safe, double-quoted and escaped
/// otherwise - with the UTF-8 bytes of that form, so that a key written for every instance of a type is copied rather
/// than analysed and encoded each time.
/// </summary>
/// <remarks>
/// The form depends on the key's text alone, never on where it is written, so writing it is writing the text through
/// <see cref="Utf8YamlWriter.WritePropertyName(string)" />. A text holding an unpaired surrogate, which that method
/// rejects, has no encoded form.
/// </remarks>
internal sealed class YamlEncodedKey
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YamlEncodedKey" /> class.
    /// </summary>
    /// <param name="scalar">The formatted key.</param>
    private YamlEncodedKey(string scalar)
    {
        Scalar = scalar;
        Utf8 = Encoding.UTF8.GetBytes(scalar);
    }

    /// <summary>
    /// Gets the formatted key: the text itself when it is safe to write plain, or its double-quoted, escaped form.
    /// </summary>
    /// <value>The formatted key.</value>
    internal string Scalar { get; }

    /// <summary>
    /// Gets the UTF-8 bytes of <see cref="Scalar" />.
    /// </summary>
    /// <value>The formatted key's bytes.</value>
    internal byte[] Utf8 { get; }

    /// <summary>
    /// Formats a key's text once as the writer writes it.
    /// </summary>
    /// <param name="text">The key text.</param>
    /// <returns>
    /// The encoded key, or <see langword="null" /> when <paramref name="text" /> holds an unpaired surrogate, which the
    /// writer rejects.
    /// </returns>
    internal static YamlEncodedKey? TryCreate(string text) =>
        Utf8YamlWriter.TryFormatStringScalar(text, out string? scalar) ? new YamlEncodedKey(scalar) : null;
}
