// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlReaderRowFlags.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Records structural markers about how a parsed node row was produced and where its text is held, used during
/// composition and when materializing the document object model.
/// </summary>
[Flags]
internal enum YamlReaderRowFlags : byte
{
    /// <summary>
    /// No marker.
    /// </summary>
    None = 0,

    /// <summary>
    /// The node is the value of a merge key: an entry whose key is the plain, untagged scalar <c>&lt;&lt;</c>, read
    /// while merge keys are expanded.
    /// </summary>
    MergeKey = 1,

    /// <summary>
    /// The mapping already holds a merge key, so a second one is rejected.
    /// </summary>
    HasMergeKey = 2,

    /// <summary>
    /// The text of the string scalar lies in the store's decoded-text buffer rather than in its source: the scalar's
    /// escapes, folds or line joins were decoded into it.
    /// </summary>
    TextDecoded = 4,

    /// <summary>
    /// The text of the row's key lies in the store's decoded-text buffer rather than in its source.
    /// </summary>
    KeyDecoded = 8,

    /// <summary>
    /// The mapping has more keys than a scan of its entries finds a duplicate among cheaply, so its keys are also held
    /// in the parse's key index.
    /// </summary>
    KeyIndexed = 16,
}
