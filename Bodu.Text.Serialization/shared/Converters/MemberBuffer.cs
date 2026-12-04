// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberBuffer.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
using Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
using Bodu.Text.Yaml.Serialization.Metadata;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Holds the values an object converter reads for the members of one object until they are bound to an instance, each
/// value as its member's own type: a value of a type that holds no references as its bytes, any other value as a
/// reference, together with whether each member was read.
/// </summary>
/// <remarks>
/// <para>
/// An object's members are read in document order and assigned afterwards in declaration order, so their values must be
/// held in between. Holding a value-type value as its bytes, rather than in a box, lets the member be read through its
/// converter's typed <c>Read</c> and assigned through its typed setter without allocating.
/// </para>
/// <para>
/// <see cref="Rent" /> lends a buffer from the <see cref="Pool" /> of the current thread, which keeps one buffer per
/// level of nested object reads, and <see cref="Return" /> clears its references and gives it back; the caller returns
/// it in a <see langword="finally" /> block, so a read that fails leaves neither a buffer in use nor a reference to a
/// value it read. A converter or a callback that reads another object while one is being read takes the buffer of the
/// next level. A buffer for a type with more than <see cref="MaxRetainedSlotCount" /> members, or whose values take
/// more than <see cref="MaxRetainedRawLength" /> bytes, is not kept, so that a thread keeps only small buffers. A
/// buffer that outlives the read of its object, as the one an <see cref="ObjectPopulation" /> holds does, is created
/// with <see cref="MemberBuffer(TypeMetadata)" /> and never lent.
/// </para>
/// </remarks>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal sealed partial class MemberBuffer
{
    /// <summary>The largest number of members a buffer kept for reuse holds; a buffer for a type with more is created for its read and dropped afterwards.</summary>
    internal const int MaxRetainedSlotCount = 256;

    /// <summary>The largest number of bytes the unmanaged values of a buffer kept for reuse take; a buffer for a type whose values take more is created for its read and dropped afterwards.</summary>
    internal const int MaxRetainedRawLength = 4096;

    /// <summary>The number of members a buffer first holds, so that one buffer serves the small types read at its level without growing.</summary>
    private const int MinimumSlotCount = 16;

    /// <summary>The number of bytes of unmanaged values a buffer first holds.</summary>
    private const int MinimumRawLength = 128;

    /// <summary>The buffers this thread lends, or <see langword="null" /> before the thread first reads an object.</summary>
    [ThreadStatic]
    private static Pool? s_pool;

    /// <summary>The pool that lends this buffer, or <see langword="null" /> for a buffer that is never lent.</summary>
    private readonly Pool? _pool;

    /// <summary>The level of nested object reads this buffer serves in its pool, or <c>-1</c> for a buffer that is never lent.</summary>
    private readonly int _depth;

    /// <summary>The value of each member held as a reference, indexed by member slot.</summary>
    private object?[] _references;

    /// <summary>The bytes of each member value held as its bytes, at the member's raw offset.</summary>
    private byte[] _raw;

    /// <summary>The generation in which each member was last read, indexed by member slot: a member was read for the object being read when its entry is <see cref="_generation" />.</summary>
    private int[] _present;

    /// <summary>The generation of the object being read, a number no entry of <see cref="_present" /> written for an earlier object holds, so that a new object needs no clearing of the entries.</summary>
    private int _generation;

    /// <summary>The number of member slots the object being read uses, whose references <see cref="Return" /> clears.</summary>
    private int _slotCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="MemberBuffer" /> class that holds the members of one object of the
    /// type described by <paramref name="metadata" />, and is never lent.
    /// </summary>
    /// <param name="metadata">The metadata of the type whose members the buffer holds.</param>
    internal MemberBuffer(TypeMetadata metadata)
    {
        _depth = -1;
        _references = new object?[metadata.PropertyCount];
        _present = new int[metadata.PropertyCount];
        _generation = 1;
        _raw = new byte[metadata.RawLength];
        _slotCount = metadata.PropertyCount;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MemberBuffer" /> class that serves a level of nested object reads
    /// on the thread of a pool.
    /// </summary>
    /// <param name="pool">The pool that lends the buffer.</param>
    /// <param name="depth">The level of nested object reads that the buffer serves.</param>
    private MemberBuffer(Pool pool, int depth)
    {
        _pool = pool;
        _depth = depth;
        _references = new object?[MinimumSlotCount];
        _present = new int[MinimumSlotCount];
        _raw = new byte[MinimumRawLength];
    }

    /// <summary>
    /// Gets the number of buffers lent on the current thread that have not been returned, which is the level of nested
    /// object reads in progress on it.
    /// </summary>
    /// <value>The number of buffers in use on the current thread.</value>
    internal static int RentedCount => s_pool?.Depth ?? 0;

    /// <summary>
    /// Gets or sets the generation of the object being read, which a member's entry holds when the member was read.
    /// </summary>
    /// <value>The generation, one or more after it starts again, and never zero while an object is read.</value>
    /// <remarks>
    /// The generation advances each time the buffer is lent; setting it lets a caller reach its wrap-around without
    /// lending the buffer four billion times.
    /// </remarks>
    internal int Generation
    {
        get => _generation;
        set => _generation = value;
    }

    /// <summary>
    /// Lends a buffer that holds the members of one object of the type described by <paramref name="metadata" />, with
    /// no member read.
    /// </summary>
    /// <param name="metadata">The metadata of the type whose members the buffer holds.</param>
    /// <returns>The buffer, which the caller passes to <see cref="Return" /> once the object is bound.</returns>
    internal static MemberBuffer Rent(TypeMetadata metadata)
    {
        if (metadata.PropertyCount > MaxRetainedSlotCount || metadata.RawLength > MaxRetainedRawLength)
            return new MemberBuffer(metadata);

        return (s_pool ??= new Pool()).Rent(metadata);
    }

    /// <summary>
    /// Gives back a buffer <see cref="Rent" /> lent, clearing the references it holds so that it keeps no value it read
    /// alive.
    /// </summary>
    /// <param name="buffer">The buffer to give back.</param>
    /// <remarks>
    /// The level the buffer serves becomes the next one its pool lends, which also gives back any buffer of a deeper
    /// level that was not returned. A buffer that is never lent is left as it is.
    /// </remarks>
    internal static void Return(MemberBuffer buffer)
    {
        if (buffer._pool is not { } pool)
            return;

        buffer._references.AsSpan(0, buffer._slotCount).Clear();
        pool.Depth = buffer._depth;
    }

    /// <summary>
    /// Determines whether the member in a slot was read from the input.
    /// </summary>
    /// <param name="slot">The member's slot.</param>
    /// <returns><see langword="true" /> when the member was read; otherwise <see langword="false" />.</returns>
    internal bool IsPresent(int slot) =>
        _present[slot] == _generation;

    /// <summary>
    /// Records that the member in a slot was read from the input.
    /// </summary>
    /// <param name="slot">The member's slot.</param>
    internal void SetPresent(int slot) =>
        _present[slot] = _generation;

    /// <summary>
    /// Gets the value held as a reference for the member in a slot.
    /// </summary>
    /// <param name="slot">The member's slot.</param>
    /// <returns>The value, boxed when it is of a value type, or <see langword="null" />.</returns>
    internal object? GetReference(int slot) =>
        _references[slot];

    /// <summary>
    /// Holds a value as a reference for the member in a slot.
    /// </summary>
    /// <param name="slot">The member's slot.</param>
    /// <param name="value">The value, boxed when it is of a value type, or <see langword="null" />.</param>
    /// <remarks>
    /// The value is stored through a span, which checks the array's type once, rather than per store as an element of
    /// an array of references is: the array is the buffer's own array of objects, which holds a value of any type.
    /// </remarks>
    internal void SetReference(int slot, object? value) =>
        _references.AsSpan()[slot] = value;

    /// <summary>
    /// Gets the value held as its bytes at an offset.
    /// </summary>
    /// <typeparam name="T">The value's type, which holds no references.</typeparam>
    /// <param name="offset">The member's raw offset.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// The span over the value's bytes is bounds-checked, so a value is never read from outside the buffer.
    /// </remarks>
    internal T GetRaw<T>(int offset) =>
        ReadRaw<T>(_raw, offset);

    /// <summary>
    /// Gets the value held as its bytes at an offset, boxed, for a construction plan that converts it to a parameter of
    /// another type.
    /// </summary>
    /// <typeparam name="T">The value's type, which holds no references.</typeparam>
    /// <param name="offset">The member's raw offset.</param>
    /// <returns>The value, boxed.</returns>
    /// <remarks>
    /// The box is made in a method that is never inlined, so that converting it fails as converting any boxed member
    /// value always has: a compiler that sees the type boxed where the box is converted can report a failed conversion
    /// differently, as .NET 10's does, naming the two types the other way round.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal object GetRawBoxed<T>(int offset) =>
        GetRaw<T>(offset)!;

    /// <summary>
    /// Reads a value held as its bytes at an offset in a buffer's bytes, for a compiled assignment plan, which is given
    /// the bytes by <see cref="Assign" />.
    /// </summary>
    /// <typeparam name="T">The value's type, which holds no references.</typeparam>
    /// <param name="raw">The buffer's bytes.</param>
    /// <param name="offset">The member's raw offset.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// The span over the value's bytes is bounds-checked, so a value is never read from outside the buffer.
    /// </remarks>
    internal static T ReadRaw<T>(byte[] raw, int offset)
    {
        Debug.Assert(!RuntimeHelpers.IsReferenceOrContainsReferences<T>(), "Only a value that holds no references is held as its bytes.");
        return Unsafe.ReadUnaligned<T>(ref MemoryMarshal.GetReference(raw.AsSpan(offset, Unsafe.SizeOf<T>())));
    }

    /// <summary>
    /// Assigns the members the buffer holds to an instance through a compiled assignment plan, which is given the
    /// buffer's generation of each member, the generation of the object being read, its bytes and its references.
    /// </summary>
    /// <param name="assignment">The compiled assignment plan of the instance's type.</param>
    /// <param name="target">The instance to assign on, boxed when its type is a value type.</param>
    /// <remarks>
    /// A member was read when its generation is the object's, which is what <see cref="IsPresent" /> tests.
    /// </remarks>
    internal void Assign(Action<object, int[], int, byte[], object?[]> assignment, object target) =>
        assignment(target, _present, _generation, _raw, _references);

    /// <summary>
    /// Holds a value as its bytes at an offset.
    /// </summary>
    /// <typeparam name="T">The value's type, which holds no references.</typeparam>
    /// <param name="offset">The member's raw offset.</param>
    /// <param name="value">The value.</param>
    /// <remarks>
    /// The span over the value's bytes is bounds-checked, so a value is never written outside the buffer.
    /// </remarks>
    internal void SetRaw<T>(int offset, T value)
    {
        Debug.Assert(!RuntimeHelpers.IsReferenceOrContainsReferences<T>(), "Only a value that holds no references is held as its bytes.");
        Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(_raw.AsSpan(offset, Unsafe.SizeOf<T>())), value);
    }

    /// <summary>
    /// Readies the buffer to hold the members of one object of the type described by <paramref name="metadata" />,
    /// growing it when the type has more members or larger values than it holds, and recording that no member was read.
    /// </summary>
    /// <param name="metadata">The metadata of the type whose members the buffer holds.</param>
    /// <remarks>
    /// The references were cleared when the buffer was last returned, and the bytes need no clearing, since a member's
    /// bytes are read only once the member has been read. No member is read in a new generation, so the generations of
    /// the members are not cleared either, except when the generation wraps around to zero, which a new array of
    /// generations holds throughout: they are then cleared and the count starts again at one, so that a generation is
    /// never one an entry was written in.
    /// </remarks>
    private void Prepare(TypeMetadata metadata)
    {
        int slotCount = metadata.PropertyCount;
        int generation = unchecked(_generation + 1);
        if (_references.Length < slotCount)
        {
            int length = Math.Max(slotCount, Math.Min(_references.Length * 2, MaxRetainedSlotCount));
            _references = new object?[length];
            _present = new int[length];
            generation = 1;
        }
        else if (generation == 0)
        {
            _present.AsSpan().Clear();
            generation = 1;
        }

        _generation = generation;

        if (_raw.Length < metadata.RawLength)
            _raw = new byte[Math.Max(metadata.RawLength, Math.Min(_raw.Length * 2, MaxRetainedRawLength))];

        _slotCount = slotCount;
    }
}
