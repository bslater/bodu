// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.WriterState.Dictionaries.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    internal sealed partial class WriterState
    {
        /// <summary>
        /// Writes the start of a dictionary of the given kind.
        /// </summary>
        /// <param name="kind">
        /// <see cref="FrameKind.Dictionary" /> for a dictionary sorted on close,
        /// <see cref="FrameKind.PresortedDictionary" /> for one whose keys arrive in order, or
        /// <see cref="FrameKind.KeyOrderedDictionary" /> for one whose keys a type's write plan supplies in order.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the dictionary is opened directly inside a dictionary before a property name has been written,
        /// or when a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        /// <exception cref="BencodeSerializationException">
        /// Thrown when opening the dictionary would exceed the maximum nesting depth.
        /// </exception>
        internal void WriteStartDictionary(FrameKind kind)
        {
            EnsureValueAllowed();
            ThrowIfMaxDepthReached();

            // The outermost dictionary's bytes start the buffer, which the dictionary that closed last emptied.
            Debug.Assert(_dictionaryDepth > 0 || _position == 0, "The dictionary buffer holds bytes outside every dictionary.");
            GetBufferSpan(1)[0] = (byte)'d';
            _position++;

            ref Frame frame = ref PushFrame(kind);
            frame.ContentStart = _position;
            frame.EntryBase = _entryCount;
            frame.PendingKeyStart = -1;
            frame.LastKeyContent = -1;
            frame.DuplicateKeyContent = -1;
            _dictionaryDepth++;
        }

        /// <summary>
        /// Writes the end of the current dictionary, bringing its entries into ascending bytewise key order.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when no container is open, when the currently open container is not a dictionary, or when a property
        /// name is still awaiting its value.
        /// </exception>
        /// <exception cref="BencodeSerializationException">
        /// Thrown when the dictionary contains more than one entry for the same key, which canonical Bencode forbids,
        /// unless the write is speculative, which the failure withdraws instead.
        /// </exception>
        internal void WriteEndDictionary()
        {
            if (Depth == 0)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterNoOpenContainer);

            Frame frame = _frames[Depth - 1];
            if (!frame.IsDictionary)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterEndContainerMismatch);
            if (frame.HasPendingKey)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterPropertyNameWithoutValue);

            // The frame is closed before the dictionary is validated, so a duplicate-key failure leaves the writer one
            // level shallower, with the dictionary's bytes discarded and the key that holds it still pending.
            Depth--;
            _dictionaryDepth--;

            // A dictionary whose keys arrived in order recorded no entries to sort; a key-ordered one, whose keys are
            // not checked, records no repeated key either.
            if (frame.Kind == FrameKind.Dictionary)
            {
                int count = _entryCount - frame.EntryBase;
                _entryCount = frame.EntryBase;
                if (count > 1 && !SortEntries(frame.EntryBase, frame.ContentStart, count))
                    return;
            }
            else if (frame.DuplicateKeyContent >= 0)
            {
                throw DuplicateKey(frame.ContentStart, frame.DuplicateKeyContent, frame.DuplicateKeyLength);
            }

            GetBufferSpan(1)[0] = (byte)'e';
            _position++;

            // The outermost dictionary passes its bytes on, unless a speculative write has been abandoned, whose bytes
            // its writer withdraws.
            if (_dictionaryDepth == 0 && !WriteStack.IsSpeculationAbandoned)
                Flush();

            CompleteValue();
        }

        /// <summary>
        /// Writes the name of the dictionary key whose value follows.
        /// </summary>
        /// <param name="name">The key bytes.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
        /// still awaiting its value.
        /// </exception>
        internal void WritePropertyName(ReadOnlySpan<byte> name)
        {
            ref Frame frame = ref RequireDictionaryFrameForKey();

            Span<byte> span = GetBufferSpan(MaxLengthPrefixLength + name.Length);
            int prefix = WriteLengthPrefix(span, name.Length);
            name.CopyTo(span[prefix..]);
            CommitKey(ref frame, prefix, name.Length);
        }

        /// <summary>
        /// Writes the name of the dictionary key whose value follows, encoding the characters as UTF-8.
        /// </summary>
        /// <param name="name">The key text.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
        /// still awaiting its value.
        /// </exception>
        internal void WritePropertyName(ReadOnlySpan<char> name)
        {
            ref Frame frame = ref RequireDictionaryFrameForKey();

            // The key is encoded straight into the buffer after its length prefix; the count and the encoding both
            // replace an unpaired surrogate with U+FFFD, so they always agree.
            int count = Encoding.UTF8.GetByteCount(name);
            Span<byte> span = GetBufferSpan(MaxLengthPrefixLength + count);
            int prefix = WriteLengthPrefix(span, count);
            _ = Encoding.UTF8.GetBytes(name, span[prefix..]);
            CommitKey(ref frame, prefix, count);
        }

        /// <summary>
        /// Writes the name of the dictionary key whose value follows from its encoding, made once.
        /// </summary>
        /// <param name="key">The key's length prefix and bytes.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
        /// still awaiting its value.
        /// </exception>
        internal void WritePropertyName(BencodeEncodedKey key)
        {
            ref Frame frame = ref RequireDictionaryFrameForKey();

            ReadOnlySpan<byte> bytes = key.Bytes;
            bytes.CopyTo(GetBufferSpan(bytes.Length));
            CommitKey(ref frame, key.ContentOffset, bytes.Length - key.ContentOffset);
        }

        /// <summary>
        /// Captures the writer's position before a value, so that the value can be withdrawn.
        /// </summary>
        /// <returns>The checkpoint.</returns>
        internal Checkpoint CreateCheckpoint() =>
            new(Depth, _dictionaryDepth, _position, _entryCount, HasRootValue, Depth > 0 ? _frames[Depth - 1] : default);

        /// <summary>
        /// Withdraws everything written since a checkpoint was captured.
        /// </summary>
        /// <param name="checkpoint">The checkpoint captured before the value.</param>
        internal void Rollback(in Checkpoint checkpoint)
        {
            Depth = checkpoint.Depth;
            _dictionaryDepth = checkpoint.DictionaryDepth;
            _position = checkpoint.Position;
            _entryCount = checkpoint.EntryCount;
            HasRootValue = checkpoint.HasRootValue;
            if (Depth > 0)
                _frames[Depth - 1] = checkpoint.Top;
        }

        /// <summary>
        /// Resolves the open dictionary frame a property name may be written to.
        /// </summary>
        /// <returns>A reference to the innermost open dictionary frame.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the currently open container is not a dictionary, or when a previously written property name is
        /// still awaiting its value.
        /// </exception>
        private ref Frame RequireDictionaryFrameForKey()
        {
            if (Depth == 0 || !_frames[Depth - 1].IsDictionary)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterPropertyNameNotAllowed);

            ref Frame frame = ref _frames[Depth - 1];
            if (frame.HasPendingKey)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterPropertyNamePending);

            return ref frame;
        }

        /// <summary>
        /// Records the key just written at the end of the buffer as the frame's pending key, checking a presorted
        /// dictionary's key against the one before it, and moves past it.
        /// </summary>
        /// <param name="frame">The frame of the dictionary the key belongs to.</param>
        /// <param name="prefixLength">The length of the key's length prefix.</param>
        /// <param name="length">The key's byte length.</param>
        /// <exception cref="UnreachableException">
        /// Thrown when a presorted dictionary receives a key that sorts before the one written before it, which its
        /// writer guarantees does not happen.
        /// </exception>
        private void CommitKey(ref Frame frame, int prefixLength, int length)
        {
            int content = _position + prefixLength;
            frame.PendingKeyStart = _position;
            frame.PendingKeyContent = content;
            frame.PendingKeyLength = length;
            _position = content + length;

            if (frame.Kind != FrameKind.PresortedDictionary)
                return;

            if (frame.LastKeyContent >= 0)
            {
                int order = _buffer.AsSpan(frame.LastKeyContent, frame.LastKeyLength).SequenceCompareTo(_buffer.AsSpan(content, length));
                if (order > 0)
                    throw new UnreachableException();

                // A repeated key fails as it would in a dictionary sorted on close, when the dictionary closes, after
                // every value has been written; a speculative write is withdrawn at once instead.
                if (order == 0)
                {
                    if (WriteStack.IsSpeculating)
                    {
                        WriteStack.AbandonSpeculation();
                    }
                    else if (frame.DuplicateKeyContent < 0)
                    {
                        frame.DuplicateKeyContent = content;
                        frame.DuplicateKeyLength = length;
                    }
                }
            }

            frame.LastKeyContent = content;
            frame.LastKeyLength = length;
        }

        /// <summary>
        /// Brings the entries of a closing dictionary sorted on close into ascending bytewise key order, rejecting a
        /// repeated key.
        /// </summary>
        /// <param name="entryBase">The index of the dictionary's first recorded entry.</param>
        /// <param name="contentStart">The offset just after the dictionary's <c>d</c>.</param>
        /// <param name="count">The number of entries it recorded.</param>
        /// <returns>
        /// <see langword="true" /> when the dictionary is canonical; <see langword="false" /> when it repeats a key
        /// during a speculative write, which the write's writer withdraws.
        /// </returns>
        /// <exception cref="BencodeSerializationException">
        /// Thrown when the dictionary repeats a key outside a speculative write.
        /// </exception>
        private bool SortEntries(int entryBase, int contentStart, int count)
        {
            Span<Entry> entries = _entries.AsSpan(entryBase, count);

            // Entries written in key order, as a parsed tree or a type with ordered members writes them, need neither a
            // sort nor a copy: their bytes are already in place.
            bool ordered = true;
            for (int i = 1; i < entries.Length; i++)
            {
                if (CompareEntries(entries[i - 1], entries[i]) > 0)
                {
                    ordered = false;
                    break;
                }
            }

            if (!ordered)
                entries.Sort(EntryOrder);

            // Equal keys are adjacent after the canonical sort, so a single neighbour comparison detects duplicates.
            for (int i = 1; i < entries.Length; i++)
            {
                Entry current = entries[i];
                if (_buffer.AsSpan(entries[i - 1].KeyContent, entries[i - 1].KeyLength).SequenceEqual(_buffer.AsSpan(current.KeyContent, current.KeyLength)))
                {
                    if (WriteStack.IsSpeculating)
                    {
                        WriteStack.AbandonSpeculation();
                        return false;
                    }

                    throw DuplicateKey(contentStart, current.KeyContent, current.KeyLength);
                }
            }

            if (!ordered)
                Reorder(contentStart, entries);

            return true;
        }

        /// <summary>
        /// Rewrites a dictionary's content in the order of its sorted entries, through the scratch buffer.
        /// </summary>
        /// <param name="contentStart">The offset just after the dictionary's <c>d</c>.</param>
        /// <param name="entries">The dictionary's entries, sorted by key.</param>
        private void Reorder(int contentStart, ReadOnlySpan<Entry> entries)
        {
            int length = _position - contentStart;
            if (_scratch.Length < length)
            {
                if (_scratch.Length != 0)
                    ArrayPool<byte>.Shared.Return(_scratch);

                _scratch = ArrayPool<byte>.Shared.Rent(length);
            }

            _buffer.AsSpan(contentStart, length).CopyTo(_scratch);

            int write = contentStart;
            foreach (Entry entry in entries)
            {
                int entryLength = entry.End - entry.Start;
                _scratch.AsSpan(entry.Start - contentStart, entryLength).CopyTo(_buffer.AsSpan(write));
                write += entryLength;
            }

            Debug.Assert(write == _position, "A dictionary's entries do not cover its content.");
        }

        /// <summary>
        /// Passes the outermost dictionary's bytes to the destination and empties the buffer.
        /// </summary>
        private void Flush()
        {
            _highWater = Math.Max(_highWater, _position);
            _output.Write(_buffer.AsSpan(0, _position));
            _position = 0;
        }

        /// <summary>
        /// Discards a closing dictionary's bytes and creates the exception that reports its repeated key.
        /// </summary>
        /// <param name="contentStart">The offset just after the closing dictionary's <c>d</c>.</param>
        /// <param name="keyContent">The offset of the repeated key's bytes.</param>
        /// <param name="keyLength">The repeated key's byte length.</param>
        /// <returns>The exception to throw.</returns>
        private BencodeSerializationException DuplicateKey(int contentStart, int keyContent, int keyLength)
        {
            string key = Encoding.UTF8.GetString(_buffer, keyContent, keyLength);
            _position = contentStart - 1;
            return new BencodeSerializationException(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterDuplicateDictionaryKey, key));
        }
    }
}
