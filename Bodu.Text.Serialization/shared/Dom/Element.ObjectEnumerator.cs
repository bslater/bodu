// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Element.ObjectEnumerator.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

// The read-only document's property enumerator, shared by Bencode and TOML, whose documents both expose the pairs of an
// object through FirstChildRow, NextPairRow, and CreateProperty. FormatDocument, FormatElement, and FormatProperty are
// each package's document, element, and property.
#if BENCODE || TOML
using System.Collections;

#if BENCODE
namespace Bodu.Text.Bencode.Document;

public readonly partial struct BencodeElement
{
    /// <summary>
    /// Enumerates the key/value pairs of an object <see cref="FormatElement" /> in stored order.
    /// </summary>
    /// <remarks>
    /// Each move steps to the next pair of the document's row index, past the whole of the current value's subtree,
    /// without producing the property; the property, its name included, is produced when <see cref="Current" /> is
    /// read. The enumerator is a mutable <see langword="struct" />; avoid copying it once enumeration has begun.
    /// </remarks>
#else
namespace Bodu.Text.Toml.Document;

public readonly partial struct TomlElement
{
    /// <summary>
    /// Enumerates the key/value pairs of a table <see cref="FormatElement" /> in stored order.
    /// </summary>
    /// <remarks>
    /// Each move steps to the next pair of the document's row index, past the whole of the current value's subtree,
    /// without producing the property; the property, its name included, is produced when <see cref="Current" /> is
    /// read. The enumerator is a mutable <see langword="struct" />; avoid copying it once enumeration has begun.
    /// </remarks>
#endif
    public struct ObjectEnumerator
        : IEnumerable<FormatProperty>, IEnumerator<FormatProperty>
    {
        /// <summary>The owning document.</summary>
        private readonly FormatDocument _document;

        /// <summary>The row index of the container being enumerated.</summary>
        private readonly int _containerIndex;

        /// <summary>The total number of key/value pairs in the container.</summary>
        private readonly int _count;

        /// <summary>The row index of the pair currently being yielded, or <c>-1</c> before the first move.</summary>
        private int _currentKeyRow;

        /// <summary>The row index where the next pair begins.</summary>
        private int _nextKeyRow;

        /// <summary>The number of pairs already yielded.</summary>
        private int _consumed;

        /// <summary>
        /// Initializes a new instance of the <see cref="ObjectEnumerator" /> struct.
        /// </summary>
        /// <param name="document">The owning document.</param>
        /// <param name="containerIndex">The row index of the container being enumerated.</param>
        /// <param name="count">The total number of key/value pairs in the container.</param>
        internal ObjectEnumerator(FormatDocument document, int containerIndex, int count)
        {
            _document = document;
            _containerIndex = containerIndex;
            _count = count;
            _currentKeyRow = -1;
            _nextKeyRow = document.FirstChildRow(containerIndex);
            _consumed = 0;
        }

        /// <summary>
        /// Gets the property at the enumerator's current position.
        /// </summary>
        /// <value>The current property.</value>
        public readonly FormatProperty Current =>
            _document.CreateProperty(_currentKeyRow);

        /// <summary>
        /// Gets the property at the enumerator's current position.
        /// </summary>
        /// <value>The current property, boxed.</value>
        readonly object IEnumerator.Current =>
            Current;

        /// <summary>
        /// Returns this enumerator, enabling <see langword="foreach" /> over the properties.
        /// </summary>
        /// <returns>This enumerator positioned before the first property.</returns>
        public readonly ObjectEnumerator GetEnumerator()
        {
            ObjectEnumerator copy = this;
            copy.Reset();
            return copy;
        }

        /// <summary>
        /// Returns this enumerator, enabling <see langword="foreach" /> over the properties.
        /// </summary>
        /// <returns>This enumerator positioned before the first property.</returns>
        readonly IEnumerator<FormatProperty> IEnumerable<FormatProperty>.GetEnumerator() =>
            GetEnumerator();

        /// <summary>
        /// Returns this enumerator, enabling <see langword="foreach" /> over the properties.
        /// </summary>
        /// <returns>This enumerator positioned before the first property.</returns>
        readonly IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        /// <summary>
        /// Advances the enumerator to the next property.
        /// </summary>
        /// <returns>
        /// <see langword="true" /> when the enumerator advanced to a further property; <see langword="false" /> when
        /// the last property had already been reached.
        /// </returns>
        public bool MoveNext()
        {
            if (_consumed >= _count)
                return false;

            _currentKeyRow = _nextKeyRow;
            _nextKeyRow = _document.NextPairRow(_currentKeyRow);
            _consumed++;
            return true;
        }

        /// <summary>
        /// Resets the enumerator to its initial position, before the first property.
        /// </summary>
        public void Reset()
        {
            _currentKeyRow = -1;
            _nextKeyRow = _document.FirstChildRow(_containerIndex);
            _consumed = 0;
        }

        /// <summary>
        /// Releases the resources used by the enumerator. This enumerator holds no resources to release.
        /// </summary>
        public readonly void Dispose()
        {
        }
    }
}
#endif
