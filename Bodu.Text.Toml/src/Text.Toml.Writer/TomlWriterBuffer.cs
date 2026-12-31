// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriterBuffer.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// A growable byte buffer that the serializer's writer renders a document into before it reaches the destination,
/// backed by an array it keeps between writes while the documents are small and by arrays rented from
/// <see cref="ArrayPool{T}.Shared" /> while they are not.
/// </summary>
/// <remarks>
/// <para>
/// The buffer is written through its own append members, and through <see cref="IBufferWriter{T}" /> by the canonical
/// writer that renders a buffered subtree into it. Unlike a destination, it also inserts bytes before ones already
/// written, which moves a table's late <c>key = value</c> lines in front of its sub-tables.
/// </para>
/// <para>
/// <see cref="Release" /> clears the bytes written and returns a rented array to the pool, so neither the buffer nor
/// the pool keeps the text of a document once its write has ended.
/// </para>
/// </remarks>
internal sealed class TomlWriterBuffer
    : IBufferWriter<byte>
{
    /// <summary>The size of the array the buffer keeps between writes, which holds most documents of a few members without renting.</summary>
    internal const int RetainedCapacity = 2048;

    /// <summary>The array kept between writes, or <see langword="null" /> until the first write needs it.</summary>
    private byte[]? _retained;

    /// <summary>The array being written: the retained array, a rented one, or empty before <see cref="Begin" />.</summary>
    private byte[] _array = [];

    /// <summary>Whether <see cref="_array" /> was rented from the pool and is returned to it on release.</summary>
    private bool _rented;

    /// <summary>The number of bytes written to <see cref="_array" />.</summary>
    private int _length;

    /// <summary>
    /// Gets the number of bytes written.
    /// </summary>
    /// <value>The length of the content.</value>
    internal int Length => _length;

    /// <summary>
    /// Gets the bytes written.
    /// </summary>
    /// <value>The content, as a span over the buffer's array.</value>
    internal ReadOnlySpan<byte> WrittenSpan => _array.AsSpan(0, _length);

    /// <summary>
    /// Gets a value indicating whether the buffer has an array to write to, from <see cref="Begin" />.
    /// </summary>
    /// <value><see langword="true" /> between <see cref="Begin" /> and <see cref="Release" />.</value>
    internal bool IsStarted => _array.Length > 0;

    /// <summary>
    /// Prepares the buffer for a document, taking an array of at least <paramref name="sizeHint" /> bytes.
    /// </summary>
    /// <param name="sizeHint">The expected size of the content, such as the size of the last document written.</param>
    internal void Begin(int sizeHint)
    {
        if (sizeHint > RetainedCapacity)
        {
            _array = ArrayPool<byte>.Shared.Rent(sizeHint);
            _rented = true;
        }
        else
        {
            _array = _retained ??= new byte[RetainedCapacity];
            _rented = false;
        }

        _length = 0;
    }

    /// <inheritdoc />
    public void Advance(int count) =>
        _length += count;

    /// <inheritdoc />
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        Reserve(Math.Max(sizeHint, 1));
        return _array.AsMemory(_length);
    }

    /// <inheritdoc />
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        Reserve(Math.Max(sizeHint, 1));
        return _array.AsSpan(_length);
    }

    /// <summary>
    /// Appends one byte.
    /// </summary>
    /// <param name="value">The byte to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Append(byte value)
    {
        int length = _length;
        byte[] array = _array;
        if ((uint)length < (uint)array.Length)
        {
            array[length] = value;
            _length = length + 1;
            return;
        }

        AppendSlow(value);
    }

    /// <summary>
    /// Appends bytes.
    /// </summary>
    /// <param name="bytes">The bytes to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Append(scoped ReadOnlySpan<byte> bytes)
    {
        if (_array.Length - _length < bytes.Length)
            Grow(bytes.Length);

        bytes.CopyTo(_array.AsSpan(_length));
        _length += bytes.Length;
    }

    /// <summary>
    /// Appends spaces.
    /// </summary>
    /// <param name="count">The number of spaces.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AppendSpaces(int count)
    {
        if (count == 0)
            return;

        Reserve(count)[..count].Fill((byte)' ');
        _length += count;
    }

    /// <summary>
    /// Returns the free space at the end of the content, at least <paramref name="count" /> bytes long, for the caller
    /// to fill and then pass to <see cref="Advance" />.
    /// </summary>
    /// <param name="count">The number of bytes required.</param>
    /// <returns>The free space.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<byte> Reserve(int count)
    {
        if (_array.Length - _length < count)
            Grow(count);

        return _array.AsSpan(_length);
    }

    /// <summary>
    /// Inserts bytes at an offset within the content, moving the bytes after it along, optionally followed by a line
    /// feed.
    /// </summary>
    /// <param name="offset">The offset at which the bytes are inserted.</param>
    /// <param name="bytes">The bytes to insert.</param>
    /// <param name="lineFeed">Whether a line feed follows the inserted bytes.</param>
    internal void Insert(int offset, scoped ReadOnlySpan<byte> bytes, bool lineFeed)
    {
        int count = bytes.Length + (lineFeed ? 1 : 0);
        if (_array.Length - _length < count)
            Grow(count);

        Span<byte> array = _array;
        array[offset.._length].CopyTo(array[(offset + count)..]);
        bytes.CopyTo(array[offset..]);
        if (lineFeed)
            array[offset + bytes.Length] = (byte)'\n';

        _length += count;
    }

    /// <summary>
    /// Discards the content after the specified length, clearing it.
    /// </summary>
    /// <param name="length">The length to keep.</param>
    internal void Truncate(int length)
    {
        _array.AsSpan(length, _length - length).Clear();
        _length = length;
    }

    /// <summary>
    /// Ends the buffer's use by a document: clears the bytes written, returns a rented array to the pool and keeps the
    /// retained one.
    /// </summary>
    internal void Release()
    {
        _array.AsSpan(0, _length).Clear();
        if (_rented)
            ArrayPool<byte>.Shared.Return(_array);

        _array = [];
        _rented = false;
        _length = 0;
    }

    /// <summary>
    /// Appends one byte once the array has been grown to hold it.
    /// </summary>
    /// <param name="value">The byte to append.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AppendSlow(byte value)
    {
        Grow(1);
        _array[_length++] = value;
    }

    /// <summary>
    /// Moves the content to an array with room for at least <paramref name="count" /> more bytes, rented from the pool,
    /// and releases the array it leaves.
    /// </summary>
    /// <param name="count">The number of bytes required beyond the content.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int count)
    {
        int required = checked(_length + count);
        int size = Math.Max(required, Math.Max(_array.Length * 2, RetainedCapacity));
        if ((uint)size > (uint)Array.MaxLength)
            size = Math.Max(required, Array.MaxLength);

        byte[] larger = ArrayPool<byte>.Shared.Rent(size);
        _array.AsSpan(0, _length).CopyTo(larger);

        _array.AsSpan(0, _length).Clear();
        if (_rented)
            ArrayPool<byte>.Shared.Return(_array);

        _array = larger;
        _rented = true;
    }
}
