// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.Layout.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    // A document with a layout is written as one without, and its text then written again in the layout, so nothing the
    // writer does before a document ends depends on whether it has one.
    private sealed partial class State
    {
        /// <summary>The buffer that text is written again in, the whole document in its layout or one value in its style, which a writer with neither never makes.</summary>
        private TomlWriterBuffer? _restyled;

        /// <summary>
        /// Writes the rendered document to the destination in a layout.
        /// </summary>
        /// <param name="layout">The layout.</param>
        private void CommitLayout(TomlLayout layout)
        {
            // A layout usually adds to a document, so an eighth more than its length saves most of them a second buffer.
            TomlWriterBuffer restyled = _restyled ??= new TomlWriterBuffer();
            restyled.Begin(_document.Length + (_document.Length >> 3));
            try
            {
                TomlLayoutWriter.Write(_document.WrittenSpan, layout, restyled);
                Commit(restyled);
            }
            finally
            {
                restyled.Release();
            }
        }

        /// <summary>
        /// Renders a document buffered as a tree, and writes it to the destination in the layout.
        /// </summary>
        /// <param name="root">The root table.</param>
        internal void CommitTree(TomlTableWriterNode root)
        {
            _document.Begin(_documentHint);
            try
            {
                var emitter = new TomlUtf8Emitter(_document);
                TomlCanonicalWriter.WriteDocument(ref emitter, root);
                emitter.Complete();
                CommitDocument();
                _documentHint = _document.Length;
            }
            finally
            {
                _document.Release();
            }
        }
    }
}
