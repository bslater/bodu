// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DotEnvSerializer.ValueSlot.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.DotEnv;

public static partial class DotEnvSerializer
{
    /// <summary>
    /// Locates the value of the last entry whose key names a member, without decoding it: its raw bytes in the source,
    /// or, for a value that escape processing changed, its decoded text, which the reader has already made.
    /// </summary>
    /// <remarks>
    /// The default slot holds no value, so a member whose key the document lacks keeps a cleared slot.
    /// </remarks>
    private readonly struct ValueSlot
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ValueSlot" /> struct for a value read from the source.
        /// </summary>
        /// <param name="start">The offset of the value's first raw byte in the source.</param>
        /// <param name="length">The number of raw bytes.</param>
        /// <param name="decodedIndex">
        /// The index of the value's decoded text in the list of decoded values, or <c>-1</c> when its text is its raw
        /// bytes decoded.
        /// </param>
        internal ValueSlot(int start, int length, int decodedIndex)
        {
            IsSet = true;
            Start = start;
            Length = length;
            DecodedIndex = decodedIndex;
        }

        /// <summary>
        /// Gets a value indicating whether the slot holds a value.
        /// </summary>
        internal bool IsSet { get; }

        /// <summary>
        /// Gets the offset of the value's first raw byte in the source.
        /// </summary>
        internal int Start { get; }

        /// <summary>
        /// Gets the number of the value's raw bytes.
        /// </summary>
        internal int Length { get; }

        /// <summary>
        /// Gets the index of the value's decoded text in the list of decoded values, or <c>-1</c> when its text is its
        /// raw bytes decoded.
        /// </summary>
        internal int DecodedIndex { get; }
    }
}
