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
    /// reader shares it. It also keeps the keys each dictionary depth has read, which a read that permits unsorted keys
    /// but not duplicates uses.
    /// </remarks>
    private sealed class FrameStack
    {
        /// <summary>The number of frames the array beneath the top holds when it is first allocated.</summary>
        private const int InitialCapacity = 4;

        /// <summary>The frames beneath the top, the outermost first, of which the first <see cref="Count" /> - 1 are in use.</summary>
        private Frame[] _below = [];

        /// <summary>The keys each dictionary depth has read and those keys by hash, or <see langword="null" /> until a read needs them.</summary>
        private (List<(int Start, int Length)>? Keys, Dictionary<int, List<(int Start, int Length)>>? ByHash)[]? _seenKeys;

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
        /// Gets a reference to the keys the dictionary at a depth has read, creating the table of depths on first use.
        /// </summary>
        /// <param name="index">The dictionary's index in the stack, its depth less one.</param>
        /// <returns>
        /// The dictionary's list of keys and its keys by hash, either <see langword="null" /> until needed.
        /// </returns>
        internal ref (List<(int Start, int Length)>? Keys, Dictionary<int, List<(int Start, int Length)>>? ByHash) GetSeenKeys(int index)
        {
            (List<(int Start, int Length)>? Keys, Dictionary<int, List<(int Start, int Length)>>? ByHash)[] sets = _seenKeys ??= new (List<(int Start, int Length)>? Keys, Dictionary<int, List<(int Start, int Length)>>? ByHash)[Math.Max(InitialCapacity, index + 1)];
            if (index >= sets.Length)
            {
                Array.Resize(ref _seenKeys, Math.Max(index + 1, sets.Length * 2));
                sets = _seenKeys;
            }

            return ref sets[index];
        }
    }
}
