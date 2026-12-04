// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberBufferTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using Bodu.Text.Bencode.Serialization.Metadata;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies the shared <see cref="MemberBuffer" /> that the object converters read an object's members into, as
/// Bodu.Text.Bencode compiles it: lending one buffer per level of nested reads on each thread, giving it back with its
/// references cleared, the members it records as read, and the sizes beyond which it is not kept.
/// </summary>
/// <remarks>
/// Each test runs on one thread, whose pool the other tests on it may have used, so a test measures the pool's level
/// relative to where it starts rather than assuming it starts empty.
/// </remarks>
[TestClass]
public partial class MemberBufferTests
{
    /// <summary>
    /// Gets the metadata of <typeparamref name="T" /> under default options.
    /// </summary>
    /// <typeparam name="T">The type described.</typeparam>
    /// <returns>The metadata.</returns>
    private static TypeMetadata MetadataOf<T>() =>
        new BencodeSerializerOptions().GetTypeMetadata(typeof(T));

    /// <summary>
    /// Gets the metadata of a type of <paramref name="memberCount" /> fields, a nested object and integers, under
    /// options that include fields.
    /// </summary>
    /// <param name="memberCount">The number of fields.</param>
    /// <returns>The metadata.</returns>
    private static TypeMetadata WideMetadataOf(int memberCount) =>
        new BencodeSerializerOptions { IncludeFields = true }.GetTypeMetadata(BencodeSerializerTests.WideType(memberCount));

    /// <summary>
    /// Gets the metadata of <typeparamref name="T" /> under options that convert the large values the raw-length
    /// threshold tests use.
    /// </summary>
    /// <typeparam name="T">The type described.</typeparam>
    /// <returns>The metadata.</returns>
    private static TypeMetadata MetadataWithLargeValuesOf<T>() =>
        new BencodeSerializerOptions
        {
            Converters =
            {
                new BencodeSerializerTests.LargeValueConverter<BencodeSerializerTests.RawAtLimit>(),
                new BencodeSerializerTests.LargeValueConverter<BencodeSerializerTests.RawBeyondLimit>(),
            },
        }.GetTypeMetadata(typeof(T));

    /// <summary>
    /// Stores an object in a slot of a buffer and returns a weak reference to it, from a method of its own, so that no
    /// local of the caller keeps the object alive.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="slot">The slot.</param>
    /// <returns>A weak reference to the stored object.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference StoreObject(MemberBuffer buffer, int slot)
    {
        object value = new();
        buffer.SetReference(slot, value);
        return new WeakReference(value);
    }

    /// <summary>
    /// Collects garbage until finalizers have run.
    /// </summary>
    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <summary>
    /// A type with two members, one held as a reference and one held as its bytes.
    /// </summary>
    private sealed class TwoMembers
    {
        /// <summary>
        /// Gets or sets a member held as a reference.
        /// </summary>
        /// <value>The text.</value>
        public string? Text { get; set; }

        /// <summary>
        /// Gets or sets a member held as its bytes.
        /// </summary>
        /// <value>The number.</value>
        public int Number { get; set; }
    }
}
