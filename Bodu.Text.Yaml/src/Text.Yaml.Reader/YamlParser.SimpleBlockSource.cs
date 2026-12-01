// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockSource.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Decides from a document's bytes alone whether it may be in the simple block form, so that a document the one-pass
/// reading cannot read is declined before any row is written.
/// </summary>
/// <remarks>
/// <para>
/// The form holds printable ASCII characters and line feeds, less every character that begins, anywhere in a line, a
/// construct the reading leaves to the general parse: a quotation mark or apostrophe (a quoted scalar), a bracket or
/// brace (a flow collection), a vertical bar or greater-than sign (a block scalar), an ampersand, asterisk or
/// exclamation mark (an anchor, alias or tag), a number sign (a comment), a percent sign (a directive), a question mark
/// (a complex key), a commercial at or grave accent (reserved indicators), and the backslash between the brackets. A
/// plain scalar that merely contains one of them is declined with them; the general parse reads it as it always has. A
/// line that begins with three dashes or three dots, which the line reading declines only when it reaches it, is found
/// by a search for it after a line feed.
/// </para>
/// <para>
/// A byte is classified by two lookups in tables of sixteen entries, one by its low four bits and one by its high four,
/// whose bitwise conjunction is nonzero exactly when the byte is rejected: each bit of an entry stands for the rows of
/// the byte table, the bytes that share their high four bits, that reject the same low four bits, and is set in the low
/// table for those low four bits. The x64 kernels look both tables up with a byte shuffle, sixteen, thirty-two or
/// sixty-four bytes at a time, and a source of at least a vector's length is classified a vector at a time, its last
/// vector overlapping the one before it, so that no byte is classified alone. The portable kernel compares sixteen
/// bytes at a time with the rejected ranges, and a source shorter than sixteen bytes is classified a byte at a time
/// through a table of every byte value, without a branch per byte.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>
    /// Gets the class of each byte value for the scalar kernel: one for a byte the simple block form may not hold, and
    /// zero for any other.
    /// </summary>
    /// <value>A table of 256 entries, indexed by the byte value.</value>
    private static ReadOnlySpan<byte> SimpleByteClasses =>
    [
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        0, 1, 1, 1, 0, 1, 1, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1,
        1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0,
        1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
    ];

    /// <summary>
    /// Gets the kernel the prescan runs: the widest x64 kernel the processor supports and the runtime accelerates, the
    /// portable vector kernel elsewhere, or the scalar kernel where no vector is accelerated.
    /// </summary>
    /// <value>The kernel, fixed for the process.</value>
    internal static SimpleSourceKernel DefaultSimpleSourceKernel =>
        Vector512.IsHardwareAccelerated && Avx512BW.IsSupported ? SimpleSourceKernel.Avx512
        : Avx2.IsSupported ? SimpleSourceKernel.Avx2
        : Ssse3.IsSupported ? SimpleSourceKernel.Ssse3
        : Vector128.IsHardwareAccelerated ? SimpleSourceKernel.Vector128
        : SimpleSourceKernel.Scalar;

    /// <summary>
    /// Determines whether the processor and runtime can run a kernel of the prescan.
    /// </summary>
    /// <param name="kernel">The kernel.</param>
    /// <returns><see langword="true" /> when the kernel can run.</returns>
    internal static bool IsSupported(SimpleSourceKernel kernel) =>
        kernel switch
        {
            SimpleSourceKernel.Scalar => true,
            SimpleSourceKernel.Vector128 => Vector128.IsHardwareAccelerated,
            SimpleSourceKernel.Ssse3 => Ssse3.IsSupported,
            SimpleSourceKernel.Avx2 => Avx2.IsSupported,
            SimpleSourceKernel.Avx512 => Vector512.IsHardwareAccelerated && Avx512BW.IsSupported,
            _ => false,
        };

    /// <summary>
    /// Determines, through a named kernel, whether a source holds only bytes the simple block form may hold and no line
    /// that marks the start or end of a document, so that the kernels can be held to one another.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="kernel">The kernel, which the processor and runtime must support.</param>
    /// <returns>
    /// <see langword="true" /> when the source may be in the simple block form; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kernel" /> is not a kernel.</exception>
    internal static bool IsSimpleBlockSource(ReadOnlySpan<byte> source, SimpleSourceKernel kernel)
    {
        bool bytes = kernel switch
        {
            SimpleSourceKernel.Scalar => HoldsOnlySimpleBytesScalar(source),
            SimpleSourceKernel.Vector128 => HoldsOnlySimpleBytesVector128(source),
            SimpleSourceKernel.Ssse3 => HoldsOnlySimpleBytesSsse3(source),
            SimpleSourceKernel.Avx2 => HoldsOnlySimpleBytesAvx2(source),
            SimpleSourceKernel.Avx512 => HoldsOnlySimpleBytesAvx512(source),
            _ => throw new ArgumentOutOfRangeException(nameof(kernel)),
        };

        return bytes && HoldsNoDocumentMarkerLine(source);
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold and no line that marks the start or
    /// end of a document, so that a document the one-pass reading cannot read is declined before any row is written.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see langword="true" /> when the source may be in the simple block form; otherwise <see langword="false" />.
    /// </returns>
    private static bool IsSimpleBlockSource(ReadOnlySpan<byte> source)
    {
        bool bytes = Vector512.IsHardwareAccelerated && Avx512BW.IsSupported ? HoldsOnlySimpleBytesAvx512(source)
            : Avx2.IsSupported ? HoldsOnlySimpleBytesAvx2(source)
            : Ssse3.IsSupported ? HoldsOnlySimpleBytesSsse3(source)
            : Vector128.IsHardwareAccelerated ? HoldsOnlySimpleBytesVector128(source)
            : HoldsOnlySimpleBytesScalar(source);

        return bytes && HoldsNoDocumentMarkerLine(source);
    }

    /// <summary>
    /// Determines whether no line after the first begins with three dashes or three dots, which the line reading
    /// declines only when it reaches the line.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when no such line follows a line feed.</returns>
    private static bool HoldsNoDocumentMarkerLine(ReadOnlySpan<byte> source) =>
        source.IndexOf("\n---"u8) < 0 && source.IndexOf("\n..."u8) < 0;

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, a byte at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when no byte is rejected.</returns>
    private static bool HoldsOnlySimpleBytesScalar(ReadOnlySpan<byte> source)
    {
        ref byte classes = ref MemoryMarshal.GetReference(SimpleByteClasses);
        int rejected = 0;
        foreach (byte b in source)
            rejected |= Unsafe.Add(ref classes, b);

        return rejected == 0;
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, sixteen at a time, over the
    /// portable vector operations.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when no byte is rejected.</returns>
    private static bool HoldsOnlySimpleBytesVector128(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector128<byte>.Count)
            return HoldsOnlySimpleBytesScalar(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        int last = length - Vector128<byte>.Count;
        for (int i = 0; i < last; i += Vector128<byte>.Count)
        {
            if (HasNonSimpleByte(Vector128.LoadUnsafe(ref origin, (nuint)i)))
                return false;
        }

        return !HasNonSimpleByte(Vector128.LoadUnsafe(ref origin, (nuint)last));
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, sixteen at a time, over SSSE3.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when no byte is rejected.</returns>
    private static bool HoldsOnlySimpleBytesSsse3(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector128<byte>.Count)
            return HoldsOnlySimpleBytesScalar(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        Vector128<byte> low = SimpleLowNibbleClasses();
        Vector128<byte> high = SimpleHighNibbleClasses();
        int last = length - Vector128<byte>.Count;
        for (int i = 0; i < last; i += Vector128<byte>.Count)
        {
            if (ClassifySimpleBytes(Vector128.LoadUnsafe(ref origin, (nuint)i), low, high) != Vector128<byte>.Zero)
                return false;
        }

        return ClassifySimpleBytes(Vector128.LoadUnsafe(ref origin, (nuint)last), low, high) == Vector128<byte>.Zero;
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, thirty-two at a time, over AVX2.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when no byte is rejected.</returns>
    private static bool HoldsOnlySimpleBytesAvx2(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector256<byte>.Count)
            return HoldsOnlySimpleBytesSsse3(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        Vector256<byte> low = Vector256.Create(SimpleLowNibbleClasses(), SimpleLowNibbleClasses());
        Vector256<byte> high = Vector256.Create(SimpleHighNibbleClasses(), SimpleHighNibbleClasses());
        int last = length - Vector256<byte>.Count;
        for (int i = 0; i < last; i += Vector256<byte>.Count)
        {
            if (ClassifySimpleBytes(Vector256.LoadUnsafe(ref origin, (nuint)i), low, high) != Vector256<byte>.Zero)
                return false;
        }

        return ClassifySimpleBytes(Vector256.LoadUnsafe(ref origin, (nuint)last), low, high) == Vector256<byte>.Zero;
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, sixty-four at a time, over
    /// AVX-512BW.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true" /> when no byte is rejected.</returns>
    private static bool HoldsOnlySimpleBytesAvx512(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector512<byte>.Count)
            return HoldsOnlySimpleBytesAvx2(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        Vector256<byte> lowHalf = Vector256.Create(SimpleLowNibbleClasses(), SimpleLowNibbleClasses());
        Vector256<byte> highHalf = Vector256.Create(SimpleHighNibbleClasses(), SimpleHighNibbleClasses());
        Vector512<byte> low = Vector512.Create(lowHalf, lowHalf);
        Vector512<byte> high = Vector512.Create(highHalf, highHalf);
        int last = length - Vector512<byte>.Count;
        for (int i = 0; i < last; i += Vector512<byte>.Count)
        {
            if (ClassifySimpleBytes(Vector512.LoadUnsafe(ref origin, (nuint)i), low, high) != Vector512<byte>.Zero)
                return false;
        }

        return ClassifySimpleBytes(Vector512.LoadUnsafe(ref origin, (nuint)last), low, high) == Vector512<byte>.Zero;
    }

    /// <summary>
    /// Gets the classes of the low four bits of a byte: for each row pattern of the byte table, whether the row rejects
    /// those low four bits.
    /// </summary>
    /// <returns>The sixteen classes, indexed by the low four bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> SimpleLowNibbleClasses() =>
        Vector128.Create((byte)0x13, 0x07, 0x07, 0x07, 0x03, 0x07, 0x07, 0x07, 0x03, 0x03, 0x06, 0x63, 0x63, 0x63, 0x0B, 0x4B);

    /// <summary>
    /// Gets the classes of the high four bits of a byte: the row pattern of the bytes that share them.
    /// </summary>
    /// <returns>The sixteen classes, indexed by the high four bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> SimpleHighNibbleClasses() =>
        Vector128.Create((byte)0x01, 0x02, 0x04, 0x08, 0x10, 0x20, 0x10, 0x40, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02);

    /// <summary>
    /// Classifies sixteen bytes by their low and high four bits.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="low">The classes of the low four bits.</param>
    /// <param name="high">The classes of the high four bits.</param>
    /// <returns>The classes, nonzero for each rejected byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ClassifySimpleBytes(Vector128<byte> bytes, Vector128<byte> low, Vector128<byte> high)
    {
        Vector128<byte> nibble = Vector128.Create((byte)0x0F);
        return Ssse3.Shuffle(low, bytes & nibble) & Ssse3.Shuffle(high, Vector128.ShiftRightLogical(bytes.AsUInt16(), 4).AsByte() & nibble);
    }

    /// <summary>
    /// Classifies thirty-two bytes by their low and high four bits.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="low">The classes of the low four bits, in each 128-bit lane.</param>
    /// <param name="high">The classes of the high four bits, in each 128-bit lane.</param>
    /// <returns>The classes, nonzero for each rejected byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> ClassifySimpleBytes(Vector256<byte> bytes, Vector256<byte> low, Vector256<byte> high)
    {
        Vector256<byte> nibble = Vector256.Create((byte)0x0F);
        return Avx2.Shuffle(low, bytes & nibble) & Avx2.Shuffle(high, Vector256.ShiftRightLogical(bytes.AsUInt16(), 4).AsByte() & nibble);
    }

    /// <summary>
    /// Classifies sixty-four bytes by their low and high four bits.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="low">The classes of the low four bits, in each 128-bit lane.</param>
    /// <param name="high">The classes of the high four bits, in each 128-bit lane.</param>
    /// <returns>The classes, nonzero for each rejected byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<byte> ClassifySimpleBytes(Vector512<byte> bytes, Vector512<byte> low, Vector512<byte> high)
    {
        Vector512<byte> nibble = Vector512.Create((byte)0x0F);
        return Avx512BW.Shuffle(low, bytes & nibble) & Avx512BW.Shuffle(high, Vector512.ShiftRightLogical(bytes.AsUInt16(), 4).AsByte() & nibble);
    }

    /// <summary>
    /// Determines whether sixteen bytes hold a byte the simple block form may not hold, by comparing them with the
    /// rejected ranges.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns><see langword="true" /> when one of the bytes is rejected.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HasNonSimpleByte(Vector128<byte> bytes)
    {
        Vector128<byte> two = Vector128.Create((byte)2);
        Vector128<byte> rejected = Vector128.AndNot(
                Vector128.GreaterThan(bytes - Vector128.Create((byte)' '), Vector128.Create((byte)('~' - ' '))),
                Vector128.Equals(bytes, Vector128.Create((byte)'\n')))
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'!'), two)
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'%'), two)
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'>'), two)
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'['), two)
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'{'), two)
            | Vector128.Equals(bytes, Vector128.Create((byte)'*'))
            | Vector128.Equals(bytes, Vector128.Create((byte)'`'));
        return rejected != Vector128<byte>.Zero;
    }
}
