// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlText.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Refers to the UTF-8 text of a scalar or key in a parsed store: a span of its source, when the text is the source as
/// written, or of its decoded-text buffer, when escapes, folds or line joins had to be decoded.
/// </summary>
/// <remarks>
/// The source is valid UTF-8, and every decoded text is valid UTF-8 too, so two texts are equal as strings exactly when
/// their bytes are equal.
/// </remarks>
internal readonly struct YamlText
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YamlText" /> struct.
    /// </summary>
    /// <param name="start">The byte offset at which the text begins in its buffer.</param>
    /// <param name="length">The byte length of the text.</param>
    /// <param name="decoded">
    /// <see langword="true" /> when the text lies in the decoded-text buffer; <see langword="false" /> when it lies in
    /// the source.
    /// </param>
    public YamlText(int start, int length, bool decoded)
    {
        Start = start;
        Length = length;
        Decoded = decoded;
    }

    /// <summary>
    /// Gets the byte offset at which the text begins in its buffer.
    /// </summary>
    /// <value>The start offset.</value>
    public int Start { get; }

    /// <summary>
    /// Gets the byte length of the text.
    /// </summary>
    /// <value>The length, zero for empty text.</value>
    public int Length { get; }

    /// <summary>
    /// Gets a value indicating whether the text lies in the decoded-text buffer rather than in the source.
    /// </summary>
    /// <value><see langword="true" /> for decoded text; <see langword="false" /> for text read as written.</value>
    public bool Decoded { get; }
}
