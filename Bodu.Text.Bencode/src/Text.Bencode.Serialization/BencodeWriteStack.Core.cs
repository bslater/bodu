// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeWriteStack.Core.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode.Serialization;

internal readonly partial struct BencodeWriteStack
{
    /// <summary>
    /// The pooled record of a write's state, which every copy of the write state refers to.
    /// </summary>
    private sealed class Core
    {
        /// <summary>The record kept for the next write that begins on this thread, or <see langword="null" /> when none is kept.</summary>
        [ThreadStatic]
        private static Core? s_threadCache;

        /// <summary>The first failure recorded during the write, or <see langword="null" /> while none has occurred.</summary>
        private BencodeSerializationException? _failure;

        /// <summary>
        /// Gets a value indicating whether converters stop work: a failure has been recorded, or a speculative write
        /// abandoned.
        /// </summary>
        /// <value><see langword="true" /> when converters stop work.</value>
        internal bool IsStopped { get; private set; }

        /// <summary>
        /// Gets a value indicating whether a speculative write is in progress.
        /// </summary>
        /// <value><see langword="true" /> while a speculative write is in progress.</value>
        internal bool IsSpeculating { get; private set; }

        /// <summary>
        /// Gets a value indicating whether the speculative write in progress has been abandoned.
        /// </summary>
        /// <value><see langword="true" /> when the speculative write in progress has been abandoned.</value>
        internal bool IsSpeculationAbandoned { get; private set; }

        /// <summary>
        /// Gets or sets the state of the writer the write state is attached to, returned to its cache with this record.
        /// </summary>
        /// <value>The writer's state, or <see langword="null" /> before the write state is attached.</value>
        internal Utf8BencodeWriter.WriterState? Writer { get; set; }

        /// <summary>
        /// Takes the record cached for this thread, or creates one.
        /// </summary>
        /// <returns>A record with no failure recorded and no speculative write in progress.</returns>
        internal static Core Rent()
        {
            Core? core = s_threadCache;
            if (core is null)
                return new Core();

            s_threadCache = null;
            return core;
        }

        /// <summary>
        /// Records a failure, or, during a speculative write, abandons the write.
        /// </summary>
        /// <param name="message">The fully formatted, culture-aware failure message.</param>
        internal void SetFailure(string message)
        {
            if (IsSpeculating)
            {
                AbandonSpeculation();
                return;
            }

            _failure ??= new BencodeSerializationException(message);
            IsStopped = true;
        }

        /// <summary>
        /// Begins a speculative write.
        /// </summary>
        internal void BeginSpeculation()
        {
            Debug.Assert(!IsSpeculating && !IsStopped, "A speculative write begins only where converters write.");
            IsSpeculating = true;
        }

        /// <summary>
        /// Abandons the speculative write in progress.
        /// </summary>
        internal void AbandonSpeculation()
        {
            Debug.Assert(IsSpeculating, "Only a speculative write is abandoned.");
            IsSpeculationAbandoned = true;
            IsStopped = true;
        }

        /// <summary>
        /// Ends the speculative write in progress. A failure is never recorded during one, so converters stop only on a
        /// failure recorded before it, which no converter begins one after.
        /// </summary>
        internal void EndSpeculation()
        {
            IsSpeculating = false;
            IsSpeculationAbandoned = false;
            IsStopped = _failure is not null;
        }

        /// <summary>
        /// Ends the write: returns the record and the attached writer's state to their caches, then throws the recorded
        /// failure, if any.
        /// </summary>
        /// <exception cref="BencodeSerializationException">
        /// Thrown when a failure was recorded during the write.
        /// </exception>
        internal void ThrowIfFailed()
        {
            BencodeSerializationException? failure = _failure;
            Release();
            if (failure is not null)
                throw failure;
        }

        /// <summary>
        /// Clears the record, and the attached writer's state, and keeps them for the next write on this thread.
        /// </summary>
        /// <remarks>
        /// When the thread already keeps a record, as it does after a write nested in another has returned its own,
        /// this one is left to the garbage collector.
        /// </remarks>
        private void Release()
        {
            Writer?.Release();
            Writer = null;
            _failure = null;
            IsStopped = false;
            IsSpeculating = false;
            IsSpeculationAbandoned = false;
            s_threadCache ??= this;
        }
    }
}
