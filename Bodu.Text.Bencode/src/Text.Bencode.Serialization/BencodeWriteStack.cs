// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeWriteStack.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode.Serialization;

/// <summary>
/// Carries the serializer's failure state across the recursive converter calls of a single write, so an over-deep graph
/// is reported cooperatively rather than by throwing from deep in the recursion.
/// </summary>
/// <remarks>
/// <para>
/// A container converter records an over-deep graph here and returns, instead of throwing from the deepest writer
/// frame. The single recorded failure is thrown once by <see cref="SerializerEngine.Serialize{T}" /> after control has
/// returned to the root, so the call stack unwinds through normal returns and cannot exhaust a constrained stack while
/// dispatching the exception.
/// </para>
/// <para>
/// Depth is intentionally <em>not</em> tracked here. The writer is the single owner of container depth (
/// <c>Utf8BencodeWriter.CurrentDepth</c>); a converter consults it directly before opening a container, mirroring how
/// <c>System.Text.Json</c>'s serializer reads <c>Utf8JsonWriter.CurrentDepth</c>. Unlike the TOML twin this carries no
/// path or reference state: <see cref="BencodeSerializationException" /> has no member path, and Bencode performs no
/// object-cycle detection.
/// </para>
/// <para>
/// The write state also delimits a speculative write: a value whose dictionaries the converters write with their keys
/// in canonical order, rather than in the order their members are declared, because they have shown that writing them
/// in that order runs no code of the caller's and changes nothing but the order. Anything the converters cannot show
/// that for - a failure among them - abandons the speculative write instead of being recorded, and the converter that
/// began it withdraws the value and writes it again in declaration order, which reproduces the failure exactly where it
/// arises.
/// </para>
/// <para>
/// The state is a value that refers to a pooled record, so creating one for a write allocates nothing once this thread
/// has returned a record: <see cref="ThrowIfFailed" />, which ends the write, returns the record and the attached
/// writer's state to their per-thread caches. A copy of the default value is not attached; it reports no failure and no
/// speculative write.
/// </para>
/// </remarks>
internal readonly partial struct BencodeWriteStack
{
    /// <summary>The pooled record of the write's state, or <see langword="null" /> for the default value, which is not attached to a write.</summary>
    private readonly Core? _core;

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeWriteStack" /> struct for a serializer write, taking the
    /// record of its state from this thread's cache when it holds one.
    /// </summary>
    public BencodeWriteStack()
    {
        _core = Core.Rent();
    }

    /// <summary>
    /// Gets a value indicating whether the state belongs to a serializer write, as opposed to the default value a
    /// writer used directly reports.
    /// </summary>
    /// <value><see langword="true" /> for the state of a serializer write; otherwise <see langword="false" />.</value>
    internal bool IsAttached => _core is not null;

    /// <summary>
    /// Gets a value indicating whether a failure has been recorded, or a speculative write abandoned, after which
    /// converters cooperatively stop work and unwind.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when a failure has been recorded or a speculative write abandoned; otherwise
    /// <see langword="false" />.
    /// </value>
    internal bool HasFailure => _core is { IsStopped: true };

    /// <summary>
    /// Gets a value indicating whether a speculative write is in progress.
    /// </summary>
    /// <value><see langword="true" /> while a speculative write is in progress.</value>
    internal bool IsSpeculating => _core is { IsSpeculating: true };

    /// <summary>
    /// Gets a value indicating whether the speculative write in progress has been abandoned.
    /// </summary>
    /// <value><see langword="true" /> when the speculative write in progress has been abandoned.</value>
    internal bool IsSpeculationAbandoned => _core is { IsSpeculationAbandoned: true };

    /// <summary>
    /// Records a failure. Only the first failure is retained; during a speculative write the failure abandons the write
    /// instead, to be reproduced when the value is written again in declaration order.
    /// </summary>
    /// <param name="message">The fully formatted, culture-aware failure message.</param>
    internal void SetFailure(string message) =>
        _core!.SetFailure(message);

    /// <summary>
    /// Throws the recorded failure, if any. Called once at the root of the write after control has safely returned.
    /// </summary>
    /// <exception cref="BencodeSerializationException">Thrown when a failure was recorded during the write.</exception>
    /// <remarks>
    /// The write has ended, so the record and the attached writer's state are returned to their per-thread caches
    /// first, cleared of every reference they held.
    /// </remarks>
    internal void ThrowIfFailed() =>
        _core?.ThrowIfFailed();

    /// <summary>
    /// Links the state of the writer this write state is attached to, so that the writer's state is returned to its
    /// cache when the write ends.
    /// </summary>
    /// <param name="writer">The writer's state.</param>
    internal void AttachWriter(Utf8BencodeWriter.WriterState writer)
    {
        if (_core is not null)
            _core.Writer = writer;
    }

    /// <summary>
    /// Begins a speculative write.
    /// </summary>
    internal void BeginSpeculation() =>
        _core!.BeginSpeculation();

    /// <summary>
    /// Ends the speculative write in progress, whether it completed or was abandoned.
    /// </summary>
    internal void EndSpeculation() =>
        _core!.EndSpeculation();

    /// <summary>
    /// Abandons the speculative write in progress, so the converters unwind and the value is written again in
    /// declaration order.
    /// </summary>
    internal void AbandonSpeculation() =>
        _core!.AbandonSpeculation();
}
