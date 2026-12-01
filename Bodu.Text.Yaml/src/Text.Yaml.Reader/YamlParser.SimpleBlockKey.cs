// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// A key of an open mapping of a document read in the simple block form: its hash and where its text lies, in the
    /// source or in the store's decoded text.
    /// </summary>
    private struct SimpleBlockKey
    {
        /// <summary>The hash of the key's bytes.</summary>
        public int Hash;

        /// <summary>The byte offset at which the key's text begins in its buffer.</summary>
        public int Start;

        /// <summary>The byte length of the key's text.</summary>
        public int Length;

        /// <summary>Indicates whether the key's text lies in the store's decoded text rather than in the source.</summary>
        public bool Decoded;
    }
}
