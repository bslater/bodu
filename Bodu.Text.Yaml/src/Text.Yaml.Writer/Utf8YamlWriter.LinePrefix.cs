// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.LinePrefix.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Bodu.Text.Yaml.Writer;

public ref partial struct Utf8YamlWriter
{
    /// <summary>
    /// Describes what precedes a value on its line - its indentation and its dash or key - and writes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A value's line is the prefix, a space after the dash or value indicator, the value, and the line break; a
    /// container's lead is the prefix alone, without the space, followed by the line break. An explicit key takes a
    /// line of its own, <c>? key</c>, and the value indicator begins the next, at the same indentation.
    /// </para>
    /// <para>
    /// One is built for every value written, so it holds four fields, the most the JIT keeps in registers for a struct
    /// it promotes as a whole: a fifth made every scalar about a sixth slower to write on .NET 8.
    /// </para>
    /// </remarks>
    internal readonly struct LinePrefix
    {
        /// <summary>The formatted key, or <see langword="null" /> for a prefix without one.</summary>
        private readonly string? _key;

        /// <summary>The key when its UTF-8 bytes are already encoded, or <see langword="null" /> when <see cref="_key" /> is encoded as it is written.</summary>
        private readonly YamlEncodedKey? _encodedKey;

        /// <summary>The number of indentation spaces.</summary>
        private readonly int _indent;

        /// <summary>The kind of the prefix.</summary>
        private readonly PrefixKind _kind;

        /// <summary>
        /// Initializes a new instance of the <see cref="LinePrefix" /> struct.
        /// </summary>
        /// <param name="kind">The kind of the prefix.</param>
        /// <param name="indent">The number of indentation spaces.</param>
        /// <param name="key">The formatted key, or <see langword="null" /> for a prefix without one.</param>
        /// <param name="encodedKey">
        /// The key with its UTF-8 bytes, or <see langword="null" /> to encode <paramref name="key" /> as it is written.
        /// </param>
        internal LinePrefix(PrefixKind kind, int indent, string? key, YamlEncodedKey? encodedKey)
        {
            _kind = kind;
            _indent = Math.Max(indent, 0);
            _key = key;
            _encodedKey = encodedKey;
        }

        /// <summary>
        /// Gets the most bytes the prefix writes, in either form, with the space a value's line adds.
        /// </summary>
        /// <value>The prefix's longest encoding.</value>
        internal int MaxLength =>
            _kind switch
            {
                PrefixKind.Root => 0,
                PrefixKind.Entry => _indent + 2,
                PrefixKind.ImplicitKey => _indent + KeyMaxLength + 2,
                _ => _indent + 2 + KeyMaxLength + 2 + _indent + 2,
            };

        /// <summary>
        /// Gets the most bytes the key encodes to.
        /// </summary>
        /// <value>The key's byte length when already encoded; otherwise the encoding's worst case.</value>
        private int KeyMaxLength => _encodedKey is { } encodedKey ? encodedKey.Utf8Length : MaxUtf8ByteCount(_key!.Length);

        /// <summary>
        /// Writes the prefix of a value's line: the indentation and the dash or value indicator, each followed by a
        /// space.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxLength" /> bytes long.</param>
        /// <param name="crLf">Whether a line ends with a carriage return and a line feed.</param>
        /// <returns>The number of bytes written.</returns>
        internal int WriteTo(Span<byte> destination, bool crLf)
        {
            if (_kind == PrefixKind.Root)
                return 0;

            int written = WriteLeadTo(destination, crLf);
            destination[written] = (byte)' ';
            return written + 1;
        }

        /// <summary>
        /// Writes the prefix of a container's lead line: the indentation and the dash or value indicator.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxLength" /> bytes long.</param>
        /// <param name="crLf">Whether a line ends with a carriage return and a line feed.</param>
        /// <returns>The number of bytes written.</returns>
        internal int WriteLeadTo(Span<byte> destination, bool crLf)
        {
            destination[.._indent].Fill((byte)' ');
            int written = _indent;
            switch (_kind)
            {
                case PrefixKind.Root:
                    return 0;

                case PrefixKind.Entry:
                    destination[written] = (byte)'-';
                    return written + 1;

                case PrefixKind.ImplicitKey:
                    written += WriteKey(destination[written..]);
                    destination[written] = (byte)':';
                    return written + 1;

                default:
                    destination[written++] = (byte)'?';
                    destination[written++] = (byte)' ';
                    written += WriteKey(destination[written..]);
                    if (crLf)
                        destination[written++] = (byte)'\r';

                    destination[written++] = (byte)'\n';
                    destination.Slice(written, _indent).Fill((byte)' ');
                    written += _indent;
                    destination[written] = (byte)':';
                    return written + 1;
            }
        }

        /// <summary>
        /// Writes the prefix of a value's line, as <see cref="WriteTo" /> writes it, to a span known to hold at least
        /// <see cref="MaxLength" /> bytes.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxLength" /> bytes long.</param>
        /// <param name="crLf">Whether a line ends with a carriage return and a line feed.</param>
        /// <returns>The number of bytes written.</returns>
        /// <remarks>
        /// Every byte written lies within <see cref="MaxLength" /> bytes of the start, so a dash or an implicit key is
        /// written without a bounds check, and the indentation without a call; an explicit key, which is rare, is
        /// written through <see cref="WriteTo" />.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int WriteToUnchecked(Span<byte> destination, bool crLf)
        {
            if (_kind == PrefixKind.Root)
                return 0;

            if (_kind == PrefixKind.ExplicitKey)
                return WriteTo(destination, crLf);

            int written = WriteLeadToUnchecked(destination);
            Unsafe.Add(ref MemoryMarshal.GetReference(destination), written) = (byte)' ';
            return written + 1;
        }

        /// <summary>
        /// Writes the prefix of a container's lead line, as <see cref="WriteLeadTo" /> writes it, to a span known to
        /// hold at least <see cref="MaxLength" /> bytes.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxLength" /> bytes long.</param>
        /// <param name="crLf">Whether a line ends with a carriage return and a line feed.</param>
        /// <returns>The number of bytes written.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int WriteLeadToUnchecked(Span<byte> destination, bool crLf) =>
            _kind is PrefixKind.Entry or PrefixKind.ImplicitKey
                ? WriteLeadToUnchecked(destination)
                : WriteLeadTo(destination, crLf);

        /// <summary>
        /// Writes the indentation and the dash, or the indentation, the implicit key and the value indicator, to a span
        /// known to hold at least <see cref="MaxLength" /> bytes.
        /// </summary>
        /// <param name="destination">The span, at least <see cref="MaxLength" /> bytes long.</param>
        /// <returns>The number of bytes written.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int WriteLeadToUnchecked(Span<byte> destination)
        {
            ref byte start = ref MemoryMarshal.GetReference(destination);
            int written = _indent;
            WriteSpaces(ref start, written);
            if (_kind == PrefixKind.Entry)
            {
                Unsafe.Add(ref start, written) = (byte)'-';
                return written + 1;
            }

            if (_encodedKey is { } encodedKey)
            {
                int length = encodedKey.Utf8Length;
                CopyBytes(ref Unsafe.Add(ref start, written), encodedKey.Utf8, length);
                written += length;
            }
            else
            {
                written += Encoding.UTF8.GetBytes(_key!, destination[written..]);
            }

            Unsafe.Add(ref start, written) = (byte)':';
            return written + 1;
        }

        /// <summary>
        /// Writes the key's UTF-8 bytes.
        /// </summary>
        /// <param name="destination">The span.</param>
        /// <returns>The number of bytes written.</returns>
        private int WriteKey(Span<byte> destination)
        {
            if (_encodedKey is { } encodedKey)
            {
                encodedKey.Utf8.AsSpan(0, encodedKey.Utf8Length).CopyTo(destination);
                return encodedKey.Utf8Length;
            }

            return Encoding.UTF8.GetBytes(_key!, destination);
        }
    }
}
