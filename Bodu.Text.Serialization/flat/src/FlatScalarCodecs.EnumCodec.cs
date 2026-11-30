// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.EnumCodec.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>
    /// Converts an enumeration: it parses by name or number, ignoring case, as
    /// <see cref="Enum.Parse(Type, string, bool)" /> does, and is written as the text
    /// <see cref="IFormattable.ToString(string?, IFormatProvider?)" /> gives it, which is kept for each value written.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration type.</typeparam>
    /// <remarks>
    /// The text of a value is computed once, by the same call the string-based codec makes, and kept: in an array for a
    /// value whose bits are below <see cref="SmallValueCount" />, and otherwise in a dictionary of at most
    /// <see cref="MaxLargeValues" /> values, beyond which a value's text is computed on every write. A race between two
    /// threads computes the same text twice, and either copy is kept.
    /// </remarks>
    private sealed class EnumCodec<TEnum> : FlatScalarCodec<TEnum>
        where TEnum : struct, Enum
    {
        /// <summary>The number of values, counted from zero, whose text is kept in an array.</summary>
        private const int SmallValueCount = 64;

        /// <summary>The most values whose text is kept in the dictionary.</summary>
        private const int MaxLargeValues = 256;

        /// <summary>The most names an enumeration has for its names to be matched on their bytes; a longer list is left to the parser, which a scan of it would not beat.</summary>
        private const int MaxReadNames = 32;

        /// <summary>The text of each value whose bits are below <see cref="SmallValueCount" />, once it has been written.</summary>
        private readonly string?[] _small = new string?[SmallValueCount];

        /// <summary>The text of the other values written, up to <see cref="MaxLargeValues" /> of them.</summary>
        private readonly ConcurrentDictionary<TEnum, string> _large = new();

        /// <summary>The UTF-8 text of each name of the enumeration, with the value parsing that name gives, once a value has been read; empty for an enumeration of more than <see cref="MaxReadNames" /> names.</summary>
        private (byte[] Name, TEnum Value)[]? _names;

        /// <inheritdoc />
        internal override bool TryParse(ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy, out TEnum value) =>
            Enum.TryParse(text, ignoreCase: true, out value);

        /// <inheritdoc />
        /// <remarks>
        /// Text that is exactly the UTF-8 of one of the enumeration's names, the text the codec writes for a defined
        /// value, is read as the value <see cref="Enum.TryParse{TEnum}(ReadOnlySpan{char}, bool, out TEnum)" /> gives
        /// that name when it ignores case, kept for each name the first time a value is read; any other text is decoded
        /// first, as the base codec decodes it.
        /// </remarks>
        internal override bool TryParseUtf8(ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy, out TEnum value)
        {
            (byte[] Name, TEnum Value)[] names = Volatile.Read(ref _names) ?? CreateNames();
            foreach ((byte[] name, TEnum named) in names)
            {
                if (utf8.SequenceEqual(name))
                {
                    value = named;
                    return true;
                }
            }

            return base.TryParseUtf8(utf8, policy, out value);
        }

        /// <inheritdoc />
        internal override FlatFormatResult Format(TEnum value, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
        {
            bytesWritten = 0;
            text = GetText(value);
            return FlatFormatResult.String;
        }

        /// <summary>
        /// Makes and keeps the UTF-8 text of each name of the enumeration, with the value parsing that name gives, so
        /// that a name read again is matched on its bytes.
        /// </summary>
        /// <returns>
        /// The names and their values, in the order <see cref="Enum.GetNames{TEnum}" /> gives them; none for an
        /// enumeration of more than <see cref="MaxReadNames" /> names, whose text is always parsed.
        /// </returns>
        /// <remarks>
        /// Each value is the one the parse that ignores case gives the name, which for an enumeration with two names
        /// that differ only in case is the first of them, as it is when the name is parsed. A race between two threads
        /// makes the same names twice, and either copy is kept.
        /// </remarks>
        private (byte[] Name, TEnum Value)[] CreateNames()
        {
            string[] names = Enum.GetNames<TEnum>();
            var read = new List<(byte[] Name, TEnum Value)>(names.Length <= MaxReadNames ? names.Length : 0);
            if (names.Length <= MaxReadNames)
            {
                foreach (string name in names)
                {
                    if (Enum.TryParse(name.AsSpan(), ignoreCase: true, out TEnum value))
                        read.Add((Encoding.UTF8.GetBytes(name), value));
                }
            }

            (byte[] Name, TEnum Value)[] created = [.. read];
            Volatile.Write(ref _names, created);
            return created;
        }

        /// <summary>
        /// Computes the text of a value as the string-based codec computes it.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The value's name, the names of its flags, or its number.</returns>
        private static string ComputeText(TEnum value) =>
            ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture);

        /// <summary>
        /// Gets the bits of a value, zero-extended from the size of the enumeration's underlying type, so that two
        /// values have the same bits only when they are equal.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The bits.</returns>
        private static ulong GetBits(TEnum value) =>
            Unsafe.SizeOf<TEnum>() switch
            {
                1 => Unsafe.As<TEnum, byte>(ref value),
                2 => Unsafe.As<TEnum, ushort>(ref value),
                4 => Unsafe.As<TEnum, uint>(ref value),
                _ => Unsafe.As<TEnum, ulong>(ref value),
            };

        /// <summary>
        /// Gets the text of a value, from what is kept or by computing it.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        private string GetText(TEnum value)
        {
            string? text;
            ulong bits = GetBits(value);
            if (bits < SmallValueCount)
            {
                text = Volatile.Read(ref _small[(int)bits]);
                if (text is null)
                {
                    text = ComputeText(value);
                    Volatile.Write(ref _small[(int)bits], text);
                }

                return text;
            }

            if (_large.TryGetValue(value, out text))
                return text;

            text = ComputeText(value);
            if (_large.Count < MaxLargeValues)
                _large.TryAdd(value, text);

            return text;
        }
    }
}
