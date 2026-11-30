// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.Presorted.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Writer;

// The members the serializer writes through to emit a dictionary whose keys it supplies in order, without buffering and
// sorting its entries, and to withdraw a value written in that order when the order turns out to be unsafe.
public ref partial struct Utf8BencodeWriter
{
    /// <summary>
    /// Writes the start of a dictionary whose keys the caller writes in strictly ascending bytewise order, so its
    /// entries are written straight through rather than recorded and sorted when it closes.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the dictionary is opened directly inside a dictionary before a property name has been written, or
    /// when a complete root value has already been written and
    /// <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is not set.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the dictionary would exceed the configured maximum nesting depth.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Each key is compared with the one written before it. A key that sorts before it is a defect in the caller and
    /// throws <see cref="System.Diagnostics.UnreachableException" />. A key equal to it fails as a repeated key fails
    /// in a dictionary sorted on close: the dictionary is rejected with <see cref="BencodeSerializationException" />
    /// when it closes, after every value has been written, or, during a speculative write, the write is abandoned at
    /// once.
    /// </para>
    /// <para>
    /// The dictionary's bytes are held like any dictionary's until the outermost dictionary closes, so a failure leaves
    /// the destination as a dictionary sorted on close would.
    /// </para>
    /// </remarks>
    internal readonly void WriteStartPresortedDictionary() =>
        _state.WriteStartDictionary(FrameKind.PresortedDictionary);

    /// <summary>
    /// Writes the start of a dictionary whose keys the caller writes as the distinct encoded keys of a type's members,
    /// any of them left out, in the strictly ascending bytewise order the type's write plan sorted them in, so its
    /// entries are written straight through and no key is compared with the one before it.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the dictionary is opened directly inside a dictionary before a property name has been written, or
    /// when a complete root value has already been written and
    /// <see cref="BencodeWriterOptions.AllowMultipleRootValues" /> is not set.
    /// </exception>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when opening the dictionary would exceed the configured maximum nesting depth.
    /// </exception>
    /// <remarks>
    /// The dictionary is otherwise the one <see cref="WriteStartPresortedDictionary" /> starts. Its caller writes only
    /// keys it has shown to ascend strictly, in the order it sorted them by the comparison
    /// <see cref="WriteStartPresortedDictionary" /> checks each key with, so that check would find every key after the
    /// one before it and change nothing.
    /// </remarks>
    internal readonly void WriteStartKeyOrderedDictionary() =>
        _state.WriteStartDictionary(FrameKind.KeyOrderedDictionary);

    /// <summary>
    /// Writes the name of the dictionary key whose value follows from its encoding, made once.
    /// </summary>
    /// <param name="key">The key's length prefix and bytes.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
    /// still awaiting its value.
    /// </exception>
    internal readonly void WritePropertyName(BencodeEncodedKey key) =>
        _state.WritePropertyName(key);

    /// <summary>
    /// Captures the writer's position before a value, so that the value can be withdrawn with
    /// <see cref="Rollback(in Checkpoint)" />.
    /// </summary>
    /// <returns>The checkpoint.</returns>
    internal readonly Checkpoint CreateCheckpoint() =>
        _state.CreateCheckpoint();

    /// <summary>
    /// Withdraws everything written since a checkpoint was captured: the containers opened, their bytes, and the
    /// value's completion in the container that holds it.
    /// </summary>
    /// <param name="checkpoint">The checkpoint captured before the value.</param>
    internal readonly void Rollback(in Checkpoint checkpoint) =>
        _state.Rollback(in checkpoint);
}
