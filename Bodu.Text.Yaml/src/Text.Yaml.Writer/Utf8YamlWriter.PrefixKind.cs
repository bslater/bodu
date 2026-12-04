// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.PrefixKind.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Writer;

public ref partial struct Utf8YamlWriter
{
    /// <summary>
    /// Identifies what precedes a value on its line.
    /// </summary>
    internal enum PrefixKind : byte
    {
        /// <summary>
        /// Nothing: the value is the document root.
        /// </summary>
        Root,

        /// <summary>
        /// A sequence entry's dash.
        /// </summary>
        Entry,

        /// <summary>
        /// A mapping key written as an implicit key, followed by its value indicator.
        /// </summary>
        ImplicitKey,

        /// <summary>
        /// A mapping key too long for an implicit key, written as an explicit key on its own line, with the value
        /// indicator on the next.
        /// </summary>
        ExplicitKey,
    }
}
