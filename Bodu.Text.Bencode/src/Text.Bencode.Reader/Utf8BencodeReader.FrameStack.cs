// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReader.FrameStack.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Reader;

public ref partial struct Utf8BencodeReader
{
    /// <summary>
    /// Holds the frames of the open containers: the innermost in <see cref="Top" />, which every token reads and most
    /// update, and the frames beneath it in an array that is allocated only once the containers nest.
    /// </summary>
    /// <remarks>
    /// The stack is a reference type held by the reader, as the list of frames it replaces was, so that a copy of the
    /// reader shares it. It also keeps the seen-key set of each dictionary depth, which a read that permits unsorted
    /// keys but not duplicates uses; the dictionaries that open in turn at one depth reuse that depth's set.
    /// </remarks>
    private sealed class FrameStack
    {
        /// <summary>The number of frames the array beneath the top holds when it is first allocated.</summary>
        private const int InitialCapacity = 4;

        /// <summary>The frames beneath the top, the outermost first, of which the first <see cref="Count" /> - 1 are in use.</summary>
        private Frame[] _below = [];

        /// <summary>The seen-key set of each dictionary depth, or <see langword="null" /> until a read needs one.</summary>
        private SeenKeySet?[]? _seenKeys;

        /// <summary>The innermost open container's frame, valid while <see cref="Count" /> is above zero.</summary>
        private Frame _top;

        /// <summary>The number of open containers.</summary>
        private int _count;

        /// <summary>
        /// Gets the number of open containers.
        /// </summary>
        /// <value>The nesting depth, where zero is the document root.</value>
        internal int Count => _count;

        /// <summary>
        /// Gets a reference to the innermost open container's frame.
        /// </summary>
        /// <value>The top frame, which is valid while <see cref="Count" /> is above zero.</value>
        internal ref Frame Top => ref _top;

        /// <summary>
        /// Opens a container, making its new frame the top.
        /// </summary>
        /// <param name="isDict">Whether the container is a dictionary.</param>
        internal void Push(bool isDict)
        {
            if (_count > 0)
            {
                if (_count > _below.Length)
                    Array.Resize(ref _below, Math.Max(InitialCapacity, _below.Length * 2));

                _below[_count - 1] = _top;
            }

            _top = new Frame(isDict);
            _count++;
        }

        /// <summary>
        /// Closes the innermost container, making the frame beneath it the top.
        /// </summary>
        internal void Pop()
        {
            _count--;
            if (_count > 0)
                _top = _below[_count - 1];
        }

        /// <summary>
        /// Gets the seen-key set of the dictionary at a depth, creating it on first use.
        /// </summary>
        /// <param name="index">The dictionary's index in the stack, its depth less one.</param>
        /// <param name="clear">Whether the dictionary is reading its first key, so that the set starts afresh.</param>
        /// <returns>The set of the keys the dictionary has read.</returns>
        internal SeenKeySet GetSeenKeys(int index, bool clear)
        {
            SeenKeySet?[] sets = _seenKeys ??= new SeenKeySet?[Math.Max(InitialCapacity, index + 1)];
            if (index >= sets.Length)
            {
                Array.Resize(ref _seenKeys, Math.Max(index + 1, sets.Length * 2));
                sets = _seenKeys;
            }

            SeenKeySet set = sets[index] ??= new SeenKeySet();
            if (clear)
                set.Clear();

            return set;
        }
    }
}
