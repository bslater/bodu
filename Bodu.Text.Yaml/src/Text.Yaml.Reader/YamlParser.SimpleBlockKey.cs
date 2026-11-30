// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// A key of an open mapping of a document read in the simple block form: its hash and where its text lies in the
    /// source.
    /// </summary>
    private struct SimpleBlockKey
    {
        /// <summary>The hash of the key's bytes.</summary>
        public int Hash;

        /// <summary>The byte offset in the source at which the key begins.</summary>
        public int Start;

        /// <summary>The byte length of the key.</summary>
        public int Length;
    }
}
