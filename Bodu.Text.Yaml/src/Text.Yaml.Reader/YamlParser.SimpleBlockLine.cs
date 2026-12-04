// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockLine.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// What a line of a document read in the simple block form holds, read from its bytes alone: whether it is blank, a
    /// mapping entry, a sequence item, the end of the document, or not in the simple block form, and where its key and
    /// value lie.
    /// </summary>
    private struct SimpleBlockLine
    {
        /// <summary>The line's kind: one of the <c>SimpleLine</c> kind constants.</summary>
        public int Kind;

        /// <summary>The line's flags: a combination of <see cref="SimpleLineMappingItem" />, <see cref="SimpleLineQuotedKey" /> and <see cref="SimpleLineSpecialValue" />.</summary>
        public int Flags;

        /// <summary>The byte offset at which the line begins.</summary>
        public int LineStart;

        /// <summary>The byte offset of the line's first byte that is not a space.</summary>
        public int Start;

        /// <summary>The byte offset of the line feed that ends the line, after the carriage return of a carriage return and line feed, or the source length.</summary>
        public int End;

        /// <summary>The byte offset of an entry's key, or of the key of the mapping an item begins: its first byte, or its opening quote.</summary>
        public int KeyStart;

        /// <summary>The byte offset just past a plain key's last byte that is not a space, or just past a quoted key's closing quote.</summary>
        public int KeyEnd;

        /// <summary>The byte offset of the value's first byte, an entry's or a scalar item's, or <see cref="End" /> when the value is on the lines that follow.</summary>
        public int ValueStart;

        /// <summary>The byte offset just past a plain value's last byte that is not a space.</summary>
        public int ValueEnd;

        /// <summary>Whether the document holds a carriage return, which the window reading then looks for before each line feed; set once for the document.</summary>
        public bool CarriageReturns;
    }
}
