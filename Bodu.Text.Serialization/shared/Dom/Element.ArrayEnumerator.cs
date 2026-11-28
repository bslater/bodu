// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Element.ArrayEnumerator.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

// The read-only document's array enumerator, shared by the formats whose documents navigate a row index by first-child
// and next-sibling row: Bencode and TOML. FormatDocument and FormatElement are each package's document and element.
#if BENCODE || TOML
using System.Collections;

#if BENCODE
namespace Bodu.Text.Bencode.Document;

public readonly partial struct BencodeElement
#else
namespace Bodu.Text.Toml.Document;

public readonly partial struct TomlElement
#endif
{
    /// <summary>
    /// Enumerates the elements of an array <see cref="FormatElement" /> in order.
    /// </summary>
    /// <remarks>
    /// The enumerator steps from each element to the next sibling row of the document's row index, past the whole of
    /// the element's subtree, so that iteration costs one hop per element regardless of element complexity. It is a
    /// mutable <see langword="struct" />; avoid copying it once enumeration has begun.
    /// </remarks>
    public struct ArrayEnumerator
        : IEnumerable<FormatElement>, IEnumerator<FormatElement>
    {
        /// <summary>The owning document.</summary>
        private readonly FormatDocument _document;

        /// <summary>The row index of the array being enumerated.</summary>
        private readonly int _arrayIndex;

        /// <summary>The total number of elements in the array.</summary>
        private readonly int _count;

        /// <summary>The row index of the element currently being yielded, or <c>-1</c> before the first move.</summary>
        private int _currentRow;

        /// <summary>The number of elements already yielded.</summary>
        private int _consumed;

        /// <summary>
        /// Initializes a new instance of the <see cref="ArrayEnumerator" /> struct.
        /// </summary>
        /// <param name="document">The owning document.</param>
        /// <param name="arrayIndex">The row index of the array being enumerated.</param>
        /// <param name="count">The total number of elements in the array.</param>
        internal ArrayEnumerator(FormatDocument document, int arrayIndex, int count)
        {
            _document = document;
            _arrayIndex = arrayIndex;
            _count = count;
            _currentRow = -1;
            _consumed = 0;
        }

        /// <summary>
        /// Gets the element at the enumerator's current position.
        /// </summary>
        /// <value>The current element.</value>
        public readonly FormatElement Current =>
            new(_document, _currentRow);

        /// <summary>
        /// Gets the element at the enumerator's current position.
        /// </summary>
        /// <value>The current element, boxed.</value>
        readonly object IEnumerator.Current =>
            Current;

        /// <summary>
        /// Returns this enumerator, enabling <see langword="foreach" /> over the array.
        /// </summary>
        /// <returns>This enumerator positioned before the first element.</returns>
        public readonly ArrayEnumerator GetEnumerator()
        {
            ArrayEnumerator copy = this;
            copy.Reset();
            return copy;
        }

        /// <summary>
        /// Returns this enumerator, enabling <see langword="foreach" /> over the array.
        /// </summary>
        /// <returns>This enumerator positioned before the first element.</returns>
        readonly IEnumerator<FormatElement> IEnumerable<FormatElement>.GetEnumerator() =>
            GetEnumerator();

        /// <summary>
        /// Returns this enumerator, enabling <see langword="foreach" /> over the array.
        /// </summary>
        /// <returns>This enumerator positioned before the first element.</returns>
        readonly IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        /// <summary>
        /// Advances the enumerator to the next element of the array.
        /// </summary>
        /// <returns>
        /// <see langword="true" /> when the enumerator advanced to a further element; <see langword="false" /> when the
        /// end of the array was reached.
        /// </returns>
        public bool MoveNext()
        {
            if (_consumed >= _count)
                return false;

            _currentRow = _currentRow < 0
                ? _document.FirstChildRow(_arrayIndex)
                : _document.NextSiblingRow(_currentRow);
            _consumed++;
            return true;
        }

        /// <summary>
        /// Resets the enumerator to its initial position, before the first element.
        /// </summary>
        public void Reset()
        {
            _currentRow = -1;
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
