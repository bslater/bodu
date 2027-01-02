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
/// than analyzed and encoded each time.
/// </summary>
/// <remarks>
/// <para>
/// The form depends on the key's text alone, never on where it is written, so writing it is writing the text through
/// <see cref="Utf8YamlWriter.WritePropertyName(string)" />. A text holding an unpaired surrogate, which that method
/// rejects, has no encoded form.
/// </para>
/// <para>
/// A key created from its text by <see cref="TryCreate" /> never changes, and any number of writers share it. One
/// created empty belongs to one writer, which fills it through <see cref="Set" /> with each key it is given as UTF-8, a
/// plain one, and writes it before it fills it again.
/// </para>
/// </remarks>
internal sealed class YamlEncodedKey
{
    /// <summary>The fewest bytes the array of a key filled by <see cref="Set" /> holds, which most keys fit.</summary>
    private const int MinimumCapacity = 32;

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlEncodedKey" /> class.
    /// </summary>
    /// <param name="scalar">The formatted key.</param>
    private YamlEncodedKey(string scalar)
    {
        Scalar = scalar;
        Utf8 = Encoding.UTF8.GetBytes(scalar);
        Utf8Length = Utf8.Length;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlEncodedKey" /> class that holds no key until <see cref="Set" />
    /// gives it one.
    /// </summary>
    internal YamlEncodedKey()
    {
        Scalar = string.Empty;
        Utf8 = [];
    }

    /// <summary>
    /// Gets the formatted key: the text itself when it is safe to write plain, or its double-quoted, escaped form.
    /// </summary>
    /// <value>
    /// The formatted key, or the empty string for a key given by <see cref="Set" />, which fits an implicit key as the
    /// empty string does.
    /// </value>
    internal string Scalar { get; }

    /// <summary>
    /// Gets the array that begins with the formatted key's UTF-8 bytes.
    /// </summary>
    /// <value>The array, of which the first <see cref="Utf8Length" /> bytes are the key's.</value>
    internal byte[] Utf8 { get; private set; }

    /// <summary>
    /// Gets the number of UTF-8 bytes the formatted key takes.
    /// </summary>
    /// <value>The number of bytes of <see cref="Utf8" /> in use.</value>
    internal int Utf8Length { get; private set; }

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

    /// <summary>
    /// Replaces the key held with one given as the UTF-8 bytes of its formatted form, which are copied.
    /// </summary>
    /// <param name="utf8">
    /// The formatted key's bytes, no more of them than <see cref="YamlLimits.MaxImplicitKeyLength" />, so that the key
    /// fits an implicit key.
    /// </param>
    internal void Set(scoped ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length > Utf8.Length)
            Utf8 = new byte[Math.Max(utf8.Length, Math.Max(MinimumCapacity, Utf8.Length * 2))];

        utf8.CopyTo(Utf8);
        Utf8Length = utf8.Length;
    }
}
