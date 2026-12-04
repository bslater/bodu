// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriter.WriterState.Values.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace Bodu.Text.Bencode.Writer;

public ref partial struct Utf8BencodeWriter
{
    internal sealed partial class WriterState
    {
        /// <summary>
        /// Writes the start of a list.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the list is opened directly inside a dictionary before a property name has been written, or when
        /// a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        /// <exception cref="BencodeSerializationException">
        /// Thrown when opening the list would exceed the maximum nesting depth.
        /// </exception>
        internal void WriteStartList()
        {
            EnsureValueAllowed();
            ThrowIfMaxDepthReached();

            WriteByte((byte)'l');
            _ = PushFrame(FrameKind.List);
        }

        /// <summary>
        /// Writes the end of the current list.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when no container is open, or when the currently open container is not a list.
        /// </exception>
        internal void WriteEndList()
        {
            if (Depth == 0)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterNoOpenContainer);
            if (_frames[Depth - 1].Kind != FrameKind.List)
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_WriterEndContainerMismatch);

            // A list's bytes go where the container around it sends them, which is the same place they went when it
            // opened: a list does not change the number of open dictionaries.
            Depth--;
            WriteByte((byte)'e');
            CompleteValue();
        }

        /// <summary>
        /// Writes a signed integer value.
        /// </summary>
        /// <param name="value">The integer value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the value is written directly inside a dictionary before a property name has been written, or
        /// when a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        internal void WriteInteger(long value)
        {
            EnsureValueAllowed();

            if (_dictionaryDepth > 0)
            {
                Span<byte> span = GetBufferSpan(MaxIntegerTokenLength);
                _position += FormatInteger(span, value);
            }
            else
            {
                Span<byte> token = stackalloc byte[MaxIntegerTokenLength];
                _output.Write(token[..FormatInteger(token, value)]);
            }

            CompleteValue();
        }

        /// <summary>
        /// Writes an unsigned integer value.
        /// </summary>
        /// <param name="value">The unsigned integer value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the value is written directly inside a dictionary before a property name has been written, or
        /// when a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        internal void WriteInteger(ulong value)
        {
            EnsureValueAllowed();

            if (_dictionaryDepth > 0)
            {
                Span<byte> span = GetBufferSpan(MaxIntegerTokenLength);
                _position += FormatInteger(span, value);
            }
            else
            {
                Span<byte> token = stackalloc byte[MaxIntegerTokenLength];
                _output.Write(token[..FormatInteger(token, value)]);
            }

            CompleteValue();
        }

        /// <summary>
        /// Writes a byte-string value.
        /// </summary>
        /// <param name="value">The byte-string content.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the value is written directly inside a dictionary before a property name has been written, or
        /// when a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        internal void WriteByteString(ReadOnlySpan<byte> value)
        {
            EnsureValueAllowed();

            if (_dictionaryDepth > 0)
            {
                Span<byte> span = GetBufferSpan(MaxLengthPrefixLength + value.Length);
                int prefix = WriteLengthPrefix(span, value.Length);
                value.CopyTo(span[prefix..]);
                _position += prefix + value.Length;
            }
            else
            {
                WriteLengthPrefixToOutput(value.Length);
                _output.Write(value);
            }

            CompleteValue();
        }

        /// <summary>
        /// Writes a string value, encoding it as a UTF-8 byte string.
        /// </summary>
        /// <param name="value">The string value.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the value is written directly inside a dictionary before a property name has been written, or
        /// when a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        /// <remarks>
        /// The text is encoded straight into its destination after its length prefix, not through an intermediate
        /// array; the count and the encoding both replace an unpaired surrogate with U+FFFD, so they always agree.
        /// </remarks>
        internal void WriteString(string value)
        {
            EnsureValueAllowed();

            int count = Encoding.UTF8.GetByteCount(value);
            if (_dictionaryDepth > 0)
            {
                Span<byte> span = GetBufferSpan(MaxLengthPrefixLength + count);
                int prefix = WriteLengthPrefix(span, count);
                _ = Encoding.UTF8.GetBytes(value, span[prefix..]);
                _position += prefix + count;
            }
            else
            {
                WriteLengthPrefixToOutput(count);
                if (count > 0)
                    _output.Advance(Encoding.UTF8.GetBytes(value, _output.GetSpan(count)));
            }

            CompleteValue();
        }

        /// <summary>
        /// Writes pre-encoded Bencode bytes verbatim, once the caller has validated them.
        /// </summary>
        /// <param name="value">The complete, already-encoded Bencode value bytes.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the value is written directly inside a dictionary before a property name has been written, or
        /// when a complete root value has already been written and multiple root values are not permitted.
        /// </exception>
        internal void WriteRawValue(ReadOnlySpan<byte> value)
        {
            EnsureValueAllowed();

            if (_dictionaryDepth > 0)
            {
                value.CopyTo(GetBufferSpan(value.Length));
                _position += value.Length;
            }
            else
            {
                _output.Write(value);
            }

            CompleteValue();
        }

        /// <summary>
        /// Formats an integer token - <c>i</c>, the decimal value, and <c>e</c> - at the start of a span.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxIntegerTokenLength" /> bytes long.</param>
        /// <param name="value">The value.</param>
        /// <returns>The number of bytes written.</returns>
        private static int FormatInteger(Span<byte> destination, long value)
        {
            destination[0] = (byte)'i';
            if ((ulong)value < 10)
            {
                destination[1] = (byte)('0' + (int)value);
                destination[2] = (byte)'e';
                return 3;
            }

            _ = Utf8Formatter.TryFormat(value, destination[1..], out int written);
            destination[written + 1] = (byte)'e';
            return written + 2;
        }

        /// <summary>
        /// Formats an unsigned integer token - <c>i</c>, the decimal value, and <c>e</c> - at the start of a span.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxIntegerTokenLength" /> bytes long.</param>
        /// <param name="value">The value.</param>
        /// <returns>The number of bytes written.</returns>
        private static int FormatInteger(Span<byte> destination, ulong value)
        {
            destination[0] = (byte)'i';
            if (value < 10)
            {
                destination[1] = (byte)('0' + (int)value);
                destination[2] = (byte)'e';
                return 3;
            }

            _ = Utf8Formatter.TryFormat(value, destination[1..], out int written);
            destination[written + 1] = (byte)'e';
            return written + 2;
        }

        /// <summary>
        /// Writes one byte where the next value's bytes go: the dictionary buffer while a dictionary is open, and the
        /// destination otherwise.
        /// </summary>
        /// <param name="value">The byte.</param>
        private void WriteByte(byte value)
        {
            if (_dictionaryDepth > 0)
            {
                GetBufferSpan(1)[0] = value;
                _position++;
            }
            else
            {
                Span<byte> span = _output.GetSpan(1);
                span[0] = value;
                _output.Advance(1);
            }
        }

        /// <summary>
        /// Writes a byte string's length prefix to the destination.
        /// </summary>
        /// <param name="length">The byte string's length.</param>
        private void WriteLengthPrefixToOutput(int length)
        {
            Span<byte> prefix = stackalloc byte[MaxLengthPrefixLength];
            _output.Write(prefix[..WriteLengthPrefix(prefix, length)]);
        }
    }
}
