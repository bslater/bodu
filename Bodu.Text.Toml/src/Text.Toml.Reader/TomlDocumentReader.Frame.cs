// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReader.Frame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

public ref partial struct TomlDocumentReader
{
    /// <summary>
    /// A traversal frame for one open container: the container row and the cursor's position within it.
    /// </summary>
    /// <remarks>
    /// The type is internal rather than private so that a <see cref="TomlDocumentBuilder" /> can keep a pooled reader's
    /// traversal stack between reads.
    /// </remarks>
    internal struct Frame
    {
        /// <summary>The row index of the container this frame walks.</summary>
        public int Container;

        /// <summary>The row index of the child currently being emitted, or <c>-1</c> before the first child.</summary>
        public int CurrentChild;

        /// <summary>For a table frame, whether the property name for <see cref="CurrentChild" /> has been emitted and its value is the next token to produce.</summary>
        public bool AwaitingValue;

        /// <summary>
        /// Initializes a new instance of the <see cref="Frame" /> struct positioned before the container's first child.
        /// </summary>
        /// <param name="container">The row index of the container the frame walks.</param>
        public Frame(int container)
        {
            Container = container;
            CurrentChild = -1;
            AwaitingValue = false;
        }
    }
}
