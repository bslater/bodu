// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.LineBytes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Bodu.Text.Yaml.Writer;

// The byte writes a line is assembled from once its span is known to hold the line: the indentation, a key's bytes and
// the line break, written without a bounds check or a call.
public ref partial struct Utf8YamlWriter
{
    /// <summary>The longest text whose worst-case UTF-8 length is computed here rather than by the encoding, which gives the same length up to it: one less than a third of <see cref="int.MaxValue" />.</summary>
    private const int MaxInlineUtf8CharCount = (int.MaxValue / 3) - 1;

    /// <summary>Eight spaces, as the bytes of one unaligned write; every byte is the same, so the value reads the same in either byte order.</summary>
    private const ulong EightSpaces = 0x2020_2020_2020_2020UL;

    /// <summary>Four spaces, as the bytes of one unaligned write.</summary>
    private const uint FourSpaces = 0x2020_2020U;

    /// <summary>Two spaces, as the bytes of one unaligned write.</summary>
    private const ushort TwoSpaces = 0x2020;

    /// <summary>
    /// Computes the most bytes text of the given length encodes to in UTF-8, as
    /// <see cref="Encoding.GetMaxByteCount(int)" /> of <see cref="Encoding.UTF8" /> computes it.
    /// </summary>
    /// <param name="length">The length of the text in UTF-16 code units.</param>
    /// <returns>The worst-case number of bytes.</returns>
    /// <remarks>
    /// The encoding allows three bytes for each code unit and three for one left over from a previous call, so up to
    /// <see cref="MaxInlineUtf8CharCount" /> code units the count is computed here, without a call; a longer text, for
    /// which the encoding may throw, is passed to it.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MaxUtf8ByteCount(int length) =>
        (uint)length <= MaxInlineUtf8CharCount ? (length + 1) * 3 : Encoding.UTF8.GetMaxByteCount(length);

    /// <summary>
    /// Writes spaces to the start of a destination known to hold at least that many bytes.
    /// </summary>
    /// <param name="destination">The first byte to write.</param>
    /// <param name="count">The number of spaces, not negative.</param>
    /// <remarks>
    /// Indentation is short, so it is written in eight-, four- or two-byte stores, the last overlapping the one before
    /// it rather than running past the count, instead of through a call to fill a span.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteSpaces(ref byte destination, int count)
    {
        nuint length = (uint)count;
        if (length >= 8)
        {
            for (nuint offset = 0; offset + 8 <= length; offset += 8)
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, offset), EightSpaces);

            Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, length - 8), EightSpaces);
        }
        else if (length >= 4)
        {
            Unsafe.WriteUnaligned(ref destination, FourSpaces);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, length - 4), FourSpaces);
        }
        else if (length >= 2)
        {
            Unsafe.WriteUnaligned(ref destination, TwoSpaces);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, length - 2), TwoSpaces);
        }
        else if (length != 0)
        {
            destination = (byte)' ';
        }
    }

    /// <summary>
    /// Copies bytes to a destination known to hold them.
    /// </summary>
    /// <param name="destination">The first byte to write.</param>
    /// <param name="source">The array that begins with the bytes to copy, which do not overlap the destination.</param>
    /// <param name="count">The number of bytes to copy, at most the array's length.</param>
    /// <remarks>
    /// Most keys are a few bytes long, so one of four to sixteen bytes is copied in two overlapping loads and stores
    /// rather than through a call, and any other through the span copy.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CopyBytes(ref byte destination, byte[] source, int count)
    {
        nuint length = (uint)count;
        ref byte first = ref MemoryMarshal.GetArrayDataReference(source);
        if (length - 8 <= 8)
        {
            ulong head = Unsafe.ReadUnaligned<ulong>(ref first);
            ulong tail = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref first, length - 8));
            Unsafe.WriteUnaligned(ref destination, head);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, length - 8), tail);
        }
        else if (length - 4 <= 3)
        {
            uint head = Unsafe.ReadUnaligned<uint>(ref first);
            uint tail = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, length - 4));
            Unsafe.WriteUnaligned(ref destination, head);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, length - 4), tail);
        }
        else
        {
            source.AsSpan(0, count).CopyTo(MemoryMarshal.CreateSpan(ref destination, count));
        }
    }

    /// <summary>
    /// Writes a line break to a destination known to hold it.
    /// </summary>
    /// <param name="destination">The first byte to write.</param>
    /// <param name="crLf">
    /// Whether the line break is a carriage return and a line feed rather than a line feed alone.
    /// </param>
    /// <returns>The number of bytes written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int WriteLineBreak(ref byte destination, bool crLf)
    {
        if (crLf)
        {
            destination = (byte)'\r';
            Unsafe.Add(ref destination, 1) = (byte)'\n';
            return 2;
        }

        destination = (byte)'\n';
        return 1;
    }
}
