// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.LinePrefix.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Yaml.Writer;

public ref partial struct Utf8YamlWriter
{
    /// <summary>
    /// Describes what precedes a value on its line - its indentation and its dash or key - and writes it.
    /// </summary>
    /// <remarks>
    /// A value's line is the prefix, a space after the dash or value indicator, the value, and the line break; a
    /// container's lead is the prefix alone, without the space, followed by the line break. An explicit key takes a
    /// line of its own, <c>? key</c>, and the value indicator begins the next, at the same indentation.
    /// </remarks>
    internal readonly struct LinePrefix
    {
        /// <summary>The formatted key, or <see langword="null" /> for a prefix without one.</summary>
        private readonly string? _key;

        /// <summary>The key's UTF-8 bytes when they were encoded once, or <see langword="null" /> when the key is encoded as it is written.</summary>
        private readonly byte[]? _keyUtf8;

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
        /// <param name="keyUtf8">
        /// The key's UTF-8 bytes, or <see langword="null" /> to encode the key as it is written.
        /// </param>
        internal LinePrefix(PrefixKind kind, int indent, string? key, byte[]? keyUtf8)
        {
            _kind = kind;
            _indent = Math.Max(indent, 0);
            _key = key;
            _keyUtf8 = keyUtf8;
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
        /// <value>The key's byte length when encoded once; otherwise the encoding's worst case.</value>
        private int KeyMaxLength => _keyUtf8?.Length ?? Encoding.UTF8.GetMaxByteCount(_key!.Length);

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
        /// Writes the key's UTF-8 bytes.
        /// </summary>
        /// <param name="destination">The span.</param>
        /// <returns>The number of bytes written.</returns>
        private int WriteKey(Span<byte> destination)
        {
            if (_keyUtf8 is not null)
            {
                _keyUtf8.CopyTo(destination);
                return _keyUtf8.Length;
            }

            return Encoding.UTF8.GetBytes(_key!, destination);
        }
    }
}
