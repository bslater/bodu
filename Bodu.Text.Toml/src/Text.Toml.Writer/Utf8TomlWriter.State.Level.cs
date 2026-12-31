// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.Level.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    private sealed partial class State
    {
        /// <summary>
        /// Tracks one open container of a rendered document.
        /// </summary>
        /// <remarks>
        /// A level of a kind that writes into the late buffer, or that holds keys, records where its part of the shared
        /// stacks begins; the levels open above it use the stacks after that point and release them as they close, so
        /// each level's part is at the end of its stack whenever the level is the innermost one.
        /// </remarks>
        private struct Level
        {
            /// <summary>What the container is.</summary>
            public LevelKind Kind;

            /// <summary>For an inline container, whether it is written to the late buffer rather than the document.</summary>
            public bool Late;

            /// <summary>For an inline container, whether it is the value of a table's <c>key = value</c> line, which ends with it.</summary>
            public bool EndsLine;

            /// <summary>For a table, whether it holds a key that did not come from its <see cref="Keys" />, after which every key written to it is checked against the others.</summary>
            public bool Untrusted;

            /// <summary>For a table, whether its keys are also held in the level's key set, for a constant-time check.</summary>
            public bool HasKeySet;

            /// <summary>For an inline container that is the value of a line, the offset of the line in the buffer it is written to.</summary>
            public int LineStart;

            /// <summary>For an inline table, the entries written; for an inline array or an array of tables, the elements written.</summary>
            public int Count;

            /// <summary>For a table, the offset in the document at which its first section begins, or -1 while it has none.</summary>
            public int SectionStart;

            /// <summary>For a table, the offset in the late buffer at which its late lines begin, or -1 while it has none.</summary>
            public int LateStart;

            /// <summary>The offset in the segment stack of the encoded key the level adds to the header path, or -1 when it adds none.</summary>
            public int SegmentStart;

            /// <summary>The length of the encoded key at <see cref="SegmentStart" />.</summary>
            public int SegmentLength;

            /// <summary>The length the segment stack had when the level opened, restored when it closes.</summary>
            public int SegmentRestore;

            /// <summary>For a table, the index in the key stack of its first key held there.</summary>
            public int KeyStart;

            /// <summary>For a table, the number of its keys held in the key stack: those not taken from <see cref="Keys" /> at the first 64 of its indexes.</summary>
            public int KeyStackCount;

            /// <summary>For a table, the number of keys written to it, however each is held.</summary>
            public int KeyCount;

            /// <summary>For a table, the index in <see cref="Keys" /> from which the next key its object converter writes is looked for.</summary>
            public int KeyCursor;

            /// <summary>For a table, the keys taken from the first 64 indexes of <see cref="Keys" />, one bit per index, which are not held in the key stack.</summary>
            public ulong TrustedKeys;

            /// <summary>For a table opened by an object converter, the keys the converter writes to it; otherwise <see langword="null" />.</summary>
            public TomlPropertyKeys? Keys;

            /// <summary>For a section or a member array opened under a key taken from its table's keys, one more than the key's index there; otherwise zero.</summary>
            public int KeyIndex;

            /// <summary>For a section or a member array, its key text when <see cref="KeyIndex" /> is zero; otherwise <see langword="null" />.</summary>
            public string? Key;

            /// <summary>For a buffered level, the frame building its part of the value tree.</summary>
            public Frame? Buffered;
        }
    }
}
