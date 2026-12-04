// ---------------------------------------------------------------------------------------------------------------
// <copyright file="RecordingBufferWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides a buffer writer that writes into an <see cref="ArrayBufferWriter{T}" /> and records each request for a
/// buffer and each advance, so that a test can hold a serializer to the calls it makes on a caller's buffer writer.
/// </summary>
internal sealed class RecordingBufferWriter : IBufferWriter<byte>
{
    /// <summary>The buffer writer the bytes are written to.</summary>
    private readonly ArrayBufferWriter<byte> _inner = new();

    /// <summary>
    /// Gets the calls made, in order, each as the member's name and its argument, such as <c>GetSpan(12)</c>.
    /// </summary>
    internal List<string> Calls { get; } = [];

    /// <summary>
    /// Gets the bytes written.
    /// </summary>
    internal ReadOnlySpan<byte> WrittenSpan => _inner.WrittenSpan;

    /// <inheritdoc />
    public void Advance(int count)
    {
        Calls.Add($"Advance({count})");
        _inner.Advance(count);
    }

    /// <inheritdoc />
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        Calls.Add($"GetMemory({sizeHint})");
        return _inner.GetMemory(sizeHint);
    }

    /// <inheritdoc />
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        Calls.Add($"GetSpan({sizeHint})");
        return _inner.GetSpan(sizeHint);
    }
}
