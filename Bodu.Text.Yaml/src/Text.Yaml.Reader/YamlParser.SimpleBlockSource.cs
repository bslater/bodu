// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockSource.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Numerics;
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
/// The form holds printable ASCII characters and line breaks, less every character that begins, anywhere in a line, a
/// construct the reading leaves to the general parse: a vertical bar or greater-than sign (a block scalar), an
/// ampersand, asterisk or exclamation mark (an anchor, alias or tag), a percent sign (a directive), a question mark (a
/// complex key), and a commercial at or grave accent (reserved indicators). An opening bracket or brace begins a flow
/// collection, which the form holds only when it is empty, so the byte after each must be its closing one; and a line
/// break is a line feed, or a carriage return and line feed, so the byte after a carriage return must be a line feed, a
/// lone carriage return being a line break of its own, which the form does not hold. A plain scalar, a quoted scalar or
/// a comment that merely contains one of them is declined with them; the general parse reads it as it always has. A
/// quotation mark or apostrophe, which begins a quoted scalar, a backslash, which begins an escape in a double-quoted
/// one, a number sign, which begins a comment after a space, each part of a plain scalar elsewhere, a closing bracket
/// or brace, and a line that begins with a document marker, which ends the document, are the line reading's to decide.
/// </para>
/// <para>
/// A byte is classified by two lookups in tables of sixteen entries, one by its low four bits and one by its high four,
/// whose bitwise conjunction holds a bit of <see cref="SimpleRejectedClasses" /> exactly when the byte is rejected,
/// <see cref="SimpleOpenerClass" /> exactly when it opens a flow collection, and
/// <see cref="SimpleCarriageReturnClass" /> exactly when it is a carriage return: each bit of an entry stands for the
/// rows of the byte table, the bytes that share their high four bits, that select the same low four bits, and is set in
/// the low table for those low four bits. The x64 kernels look both tables up with a byte shuffle, sixteen, thirty-two
/// or sixty-four bytes at a time, and a source of at least a vector's length is classified a vector at a time, its last
/// vector overlapping the one before it, so that no byte is classified alone. A vector whose classes are all zero, the
/// usual case, is passed at once; one with an opening bracket or brace or a carriage return has the bytes after its
/// bytes compared with their partners. The portable kernel compares sixteen bytes at a time with the rejected and
/// opening ranges, the carriage return among the control characters, and a source shorter than sixteen bytes is
/// classified a byte at a time through a table of every byte value, without a branch per byte.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>The bits of a byte's class that mark a byte the simple block form may not hold.</summary>
    private const byte SimpleRejectedClasses = 0x3F;

    /// <summary>The bit of a byte's class that marks an opening bracket or brace, which the form holds only right before its closing one.</summary>
    private const byte SimpleOpenerClass = 0x40;

    /// <summary>The bit of a byte's class that marks a carriage return, which the form holds only right before a line feed.</summary>
    private const byte SimpleCarriageReturnClass = 0x80;

    /// <summary>The scalar class of a byte the simple block form may not hold.</summary>
    private const byte SimpleRejectedByte = 1;

    /// <summary>The scalar class of a byte the simple block form holds only right before its partner.</summary>
    private const byte SimplePairedByte = 2;

    /// <summary>The prescan's decision on a source that is not in the simple block form.</summary>
    private const int SimpleSourceDeclined = 0;

    /// <summary>The prescan's decision on a source that may be in the simple block form and holds no carriage return.</summary>
    private const int SimpleSourceLineFeeds = 1;

    /// <summary>The prescan's decision on a source that may be in the simple block form and holds a carriage return, each before a line feed: <see cref="SimpleSourceLineFeeds" /> with a bit of its own.</summary>
    private const int SimpleSourceCarriageReturns = 3;

    /// <summary>
    /// Gets the class of each byte value for the scalar kernel: <see cref="SimpleRejectedByte" /> for a byte the simple
    /// block form may not hold, <see cref="SimplePairedByte" /> for an opening bracket or brace and a carriage return,
    /// and zero for any other.
    /// </summary>
    /// <value>A table of 256 entries, indexed by the byte value.</value>
    private static ReadOnlySpan<byte> SimpleByteClasses =>
    [
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        0, 1, 0, 0, 0, 1, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1,
        1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0,
        1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 1, 0, 0, 1,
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
    /// Determines, through a named kernel, whether a source holds only bytes the simple block form may hold, so that
    /// the kernels can be held to one another.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="kernel">The kernel, which the processor and runtime must support.</param>
    /// <returns>
    /// <see langword="true" /> when the source may be in the simple block form; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kernel" /> is not a kernel.</exception>
    internal static bool IsSimpleBlockSource(ReadOnlySpan<byte> source, SimpleSourceKernel kernel) =>
        IsSimpleBlockSource(source, kernel, out _);

    /// <summary>
    /// Determines, through a named kernel, whether a source holds only bytes the simple block form may hold, and
    /// whether it holds a carriage return, so that the kernels can be held to one another.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="kernel">The kernel, which the processor and runtime must support.</param>
    /// <param name="carriageReturns">
    /// When the method returns <see langword="true" />, whether the source holds a carriage return.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the source may be in the simple block form; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kernel" /> is not a kernel.</exception>
    internal static bool IsSimpleBlockSource(ReadOnlySpan<byte> source, SimpleSourceKernel kernel, out bool carriageReturns)
    {
        int shape = kernel switch
        {
            SimpleSourceKernel.Scalar => HoldsOnlySimpleBytesScalar(source),
            SimpleSourceKernel.Vector128 => HoldsOnlySimpleBytesVector128(source),
            SimpleSourceKernel.Ssse3 => HoldsOnlySimpleBytesSsse3(source),
            SimpleSourceKernel.Avx2 => HoldsOnlySimpleBytesAvx2(source),
            SimpleSourceKernel.Avx512 => HoldsOnlySimpleBytesAvx512(source),
            _ => throw new ArgumentOutOfRangeException(nameof(kernel)),
        };

        carriageReturns = shape == SimpleSourceCarriageReturns;
        return shape != SimpleSourceDeclined;
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, so that a document the one-pass
    /// reading cannot read is declined before any row is written, and whether it holds a carriage return.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the source is not in the simple block form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when it holds a carriage
    /// return.
    /// </returns>
    private static int ClassifySimpleBlockSource(ReadOnlySpan<byte> source) =>
        Vector512.IsHardwareAccelerated && Avx512BW.IsSupported ? HoldsOnlySimpleBytesAvx512(source)
        : Avx2.IsSupported ? HoldsOnlySimpleBytesAvx2(source)
        : Ssse3.IsSupported ? HoldsOnlySimpleBytesSsse3(source)
        : Vector128.IsHardwareAccelerated ? HoldsOnlySimpleBytesVector128(source)
        : HoldsOnlySimpleBytesScalar(source);

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, a byte at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when a byte is rejected or a byte that opens a pair is not followed by its
    /// partner; otherwise <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when the
    /// source holds a carriage return.
    /// </returns>
    private static int HoldsOnlySimpleBytesScalar(ReadOnlySpan<byte> source)
    {
        ref byte classes = ref MemoryMarshal.GetReference(SimpleByteClasses);
        int found = 0;
        foreach (byte b in source)
            found |= Unsafe.Add(ref classes, b);

        return found == 0 ? SimpleSourceLineFeeds
            : (found & SimpleRejectedByte) != 0 ? SimpleSourceDeclined
            : HoldsSimplePairs(source, 0, source.Length);
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, sixteen at a time, over the
    /// portable vector operations.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when a byte is rejected or a byte that opens a pair is not followed by its
    /// partner; otherwise <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when the
    /// source holds a carriage return.
    /// </returns>
    private static int HoldsOnlySimpleBytesVector128(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector128<byte>.Count)
            return HoldsOnlySimpleBytesScalar(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        int shape = SimpleSourceLineFeeds;
        int last = length - Vector128<byte>.Count;
        for (int i = 0; i < last; i += Vector128<byte>.Count)
        {
            if (HasNonSimpleOrPairedByte(Vector128.LoadUnsafe(ref origin, (nuint)i)))
            {
                int found = HoldsSimplePairs(source, i, i + Vector128<byte>.Count);
                if (found == SimpleSourceDeclined)
                    return SimpleSourceDeclined;

                shape |= found;
            }
        }

        return HasNonSimpleOrPairedByte(Vector128.LoadUnsafe(ref origin, (nuint)last))
            ? CombineSimpleShapes(shape, HoldsSimplePairs(source, last, length))
            : shape;
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, sixteen at a time, over SSSE3.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when a byte is rejected or a byte that opens a pair is not followed by its
    /// partner; otherwise <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when the
    /// source holds a carriage return.
    /// </returns>
    private static int HoldsOnlySimpleBytesSsse3(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector128<byte>.Count)
            return HoldsOnlySimpleBytesScalar(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        Vector128<byte> low = SimpleLowNibbleClasses();
        Vector128<byte> high = SimpleHighNibbleClasses();
        int shape = SimpleSourceLineFeeds;
        int last = length - Vector128<byte>.Count;
        for (int i = 0; i < last; i += Vector128<byte>.Count)
        {
            Vector128<byte> bytes = Vector128.LoadUnsafe(ref origin, (nuint)i);
            Vector128<byte> classes = ClassifySimpleBytes(bytes, low, high);
            if (classes != Vector128<byte>.Zero)
            {
                int found = HoldsSimplePairs(ref origin, i, bytes, classes);
                if (found == SimpleSourceDeclined)
                    return SimpleSourceDeclined;

                shape |= found;
            }
        }

        Vector128<byte> lastClasses = ClassifySimpleBytes(Vector128.LoadUnsafe(ref origin, (nuint)last), low, high);
        return lastClasses == Vector128<byte>.Zero ? shape : CombineSimpleShapes(shape, HoldsSimplePairs(source, last, lastClasses));
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, thirty-two at a time, over AVX2.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when a byte is rejected or a byte that opens a pair is not followed by its
    /// partner; otherwise <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when the
    /// source holds a carriage return.
    /// </returns>
    private static int HoldsOnlySimpleBytesAvx2(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector256<byte>.Count)
            return HoldsOnlySimpleBytesSsse3(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        Vector256<byte> low = Vector256.Create(SimpleLowNibbleClasses(), SimpleLowNibbleClasses());
        Vector256<byte> high = Vector256.Create(SimpleHighNibbleClasses(), SimpleHighNibbleClasses());
        int shape = SimpleSourceLineFeeds;
        int last = length - Vector256<byte>.Count;
        for (int i = 0; i < last; i += Vector256<byte>.Count)
        {
            Vector256<byte> bytes = Vector256.LoadUnsafe(ref origin, (nuint)i);
            Vector256<byte> classes = ClassifySimpleBytes(bytes, low, high);
            if (classes != Vector256<byte>.Zero)
            {
                int found = HoldsSimplePairs(ref origin, i, bytes, classes);
                if (found == SimpleSourceDeclined)
                    return SimpleSourceDeclined;

                shape |= found;
            }
        }

        Vector256<byte> lastClasses = ClassifySimpleBytes(Vector256.LoadUnsafe(ref origin, (nuint)last), low, high);
        return lastClasses == Vector256<byte>.Zero ? shape : CombineSimpleShapes(shape, HoldsSimplePairs(source, last, lastClasses));
    }

    /// <summary>
    /// Determines whether a source holds only bytes the simple block form may hold, sixty-four at a time, over
    /// AVX-512BW.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when a byte is rejected or a byte that opens a pair is not followed by its
    /// partner; otherwise <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when the
    /// source holds a carriage return.
    /// </returns>
    private static int HoldsOnlySimpleBytesAvx512(ReadOnlySpan<byte> source)
    {
        int length = source.Length;
        if (length < Vector512<byte>.Count)
            return HoldsOnlySimpleBytesAvx2(source);

        ref byte origin = ref MemoryMarshal.GetReference(source);
        Vector256<byte> lowHalf = Vector256.Create(SimpleLowNibbleClasses(), SimpleLowNibbleClasses());
        Vector256<byte> highHalf = Vector256.Create(SimpleHighNibbleClasses(), SimpleHighNibbleClasses());
        Vector512<byte> low = Vector512.Create(lowHalf, lowHalf);
        Vector512<byte> high = Vector512.Create(highHalf, highHalf);
        int shape = SimpleSourceLineFeeds;
        int last = length - Vector512<byte>.Count;
        for (int i = 0; i < last; i += Vector512<byte>.Count)
        {
            Vector512<byte> bytes = Vector512.LoadUnsafe(ref origin, (nuint)i);
            Vector512<byte> classes = ClassifySimpleBytes(bytes, low, high);
            if (classes != Vector512<byte>.Zero)
            {
                int found = HoldsSimplePairs(ref origin, i, bytes, classes);
                if (found == SimpleSourceDeclined)
                    return SimpleSourceDeclined;

                shape |= found;
            }
        }

        Vector512<byte> lastClasses = ClassifySimpleBytes(Vector512.LoadUnsafe(ref origin, (nuint)last), low, high);
        return lastClasses == Vector512<byte>.Zero ? shape : CombineSimpleShapes(shape, HoldsSimplePairs(source, last, lastClasses));
    }

    /// <summary>
    /// Settles sixteen bytes of a source that is not at its end, whose classes are not all zero: none may be rejected,
    /// and each opening bracket or brace must be followed by its closing one, and each carriage return by a line feed.
    /// </summary>
    /// <param name="origin">A reference to the source's first byte.</param>
    /// <param name="at">The offset of the bytes, at least seventeen bytes before the source's end.</param>
    /// <param name="bytes">The bytes.</param>
    /// <param name="classes">Their classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the bytes are not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when they hold a carriage
    /// return.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int HoldsSimplePairs(ref byte origin, int at, Vector128<byte> bytes, Vector128<byte> classes)
    {
        if ((classes & Vector128.Create(SimpleRejectedClasses)) != Vector128<byte>.Zero)
            return SimpleSourceDeclined;

        Vector128<byte> next = Vector128.LoadUnsafe(ref origin, (nuint)at + 1);
        return Vector128.AndNot(classes, Vector128.Equals(next, SimplePartners(bytes))) == Vector128<byte>.Zero
            ? SimpleSourceShape(classes)
            : SimpleSourceDeclined;
    }

    /// <summary>
    /// Settles thirty-two bytes of a source that is not at its end, whose classes are not all zero: none may be
    /// rejected, and each opening bracket or brace must be followed by its closing one, and each carriage return by a
    /// line feed.
    /// </summary>
    /// <param name="origin">A reference to the source's first byte.</param>
    /// <param name="at">The offset of the bytes, at least thirty-three bytes before the source's end.</param>
    /// <param name="bytes">The bytes.</param>
    /// <param name="classes">Their classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the bytes are not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when they hold a carriage
    /// return.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int HoldsSimplePairs(ref byte origin, int at, Vector256<byte> bytes, Vector256<byte> classes)
    {
        if ((classes & Vector256.Create(SimpleRejectedClasses)) != Vector256<byte>.Zero)
            return SimpleSourceDeclined;

        Vector256<byte> next = Vector256.LoadUnsafe(ref origin, (nuint)at + 1);
        return Vector256.AndNot(classes, Vector256.Equals(next, SimplePartners(bytes))) == Vector256<byte>.Zero
            ? SimpleSourceShape(classes)
            : SimpleSourceDeclined;
    }

    /// <summary>
    /// Settles sixty-four bytes of a source that is not at its end, whose classes are not all zero: none may be
    /// rejected, and each opening bracket or brace must be followed by its closing one, and each carriage return by a
    /// line feed.
    /// </summary>
    /// <param name="origin">A reference to the source's first byte.</param>
    /// <param name="at">The offset of the bytes, at least sixty-five bytes before the source's end.</param>
    /// <param name="bytes">The bytes.</param>
    /// <param name="classes">Their classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the bytes are not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when they hold a carriage
    /// return.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int HoldsSimplePairs(ref byte origin, int at, Vector512<byte> bytes, Vector512<byte> classes)
    {
        if ((classes & Vector512.Create(SimpleRejectedClasses)) != Vector512<byte>.Zero)
            return SimpleSourceDeclined;

        Vector512<byte> next = Vector512.LoadUnsafe(ref origin, (nuint)at + 1);
        return Vector512.AndNot(classes, Vector512.Equals(next, SimplePartners(bytes))) == Vector512<byte>.Zero
            ? SimpleSourceShape(classes)
            : SimpleSourceDeclined;
    }

    /// <summary>
    /// Settles the last sixteen bytes of a source, whose classes are not all zero, a pair at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="at">The offset of the bytes, sixteen before the source's end.</param>
    /// <param name="classes">Their classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the bytes are not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when they hold a carriage
    /// return.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int HoldsSimplePairs(ReadOnlySpan<byte> source, int at, Vector128<byte> classes) =>
        (classes & Vector128.Create(SimpleRejectedClasses)) == Vector128<byte>.Zero
        && HoldsSimplePairsAt(source, at, Vector128.GreaterThan(classes, Vector128<byte>.Zero).ExtractMostSignificantBits())
            ? SimpleSourceShape(classes)
            : SimpleSourceDeclined;

    /// <summary>
    /// Settles the last thirty-two bytes of a source, whose classes are not all zero, a pair at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="at">The offset of the bytes, thirty-two before the source's end.</param>
    /// <param name="classes">Their classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the bytes are not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when they hold a carriage
    /// return.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int HoldsSimplePairs(ReadOnlySpan<byte> source, int at, Vector256<byte> classes) =>
        (classes & Vector256.Create(SimpleRejectedClasses)) == Vector256<byte>.Zero
        && HoldsSimplePairsAt(source, at, Vector256.GreaterThan(classes, Vector256<byte>.Zero).ExtractMostSignificantBits())
            ? SimpleSourceShape(classes)
            : SimpleSourceDeclined;

    /// <summary>
    /// Settles the last sixty-four bytes of a source, whose classes are not all zero, a pair at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="at">The offset of the bytes, sixty-four before the source's end.</param>
    /// <param name="classes">Their classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the bytes are not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when they hold a carriage
    /// return.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int HoldsSimplePairs(ReadOnlySpan<byte> source, int at, Vector512<byte> classes) =>
        (classes & Vector512.Create(SimpleRejectedClasses)) == Vector512<byte>.Zero
        && HoldsSimplePairsAt(source, at, Vector512.GreaterThan(classes, Vector512<byte>.Zero).ExtractMostSignificantBits())
            ? SimpleSourceShape(classes)
            : SimpleSourceDeclined;

    /// <summary>
    /// Determines whether each byte a mask marks, from an offset, is followed by its partner.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="at">The offset bit zero of the mask stands for.</param>
    /// <param name="paired">The mask of the bytes that must be followed by their partners.</param>
    /// <returns><see langword="true" /> when each is followed by its partner.</returns>
    private static bool HoldsSimplePairsAt(ReadOnlySpan<byte> source, int at, ulong paired)
    {
        while (paired != 0)
        {
            int p = at + BitOperations.TrailingZeroCount(paired);
            if (p + 1 >= source.Length || source[p + 1] != SimplePartner(source[p]))
                return false;

            paired &= paired - 1;
        }

        return true;
    }

    /// <summary>
    /// Determines whether the simple block form may hold each byte of a range of a source, and each byte in it that
    /// opens a pair is followed by its partner, a byte at a time.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="start">The offset at which the range begins.</param>
    /// <param name="end">The offset at which it ends.</param>
    /// <returns>
    /// <see cref="SimpleSourceDeclined" /> when the range is not in the form; otherwise
    /// <see cref="SimpleSourceLineFeeds" />, or <see cref="SimpleSourceCarriageReturns" /> when it holds a carriage
    /// return.
    /// </returns>
    private static int HoldsSimplePairs(ReadOnlySpan<byte> source, int start, int end)
    {
        ReadOnlySpan<byte> classes = SimpleByteClasses;
        int shape = SimpleSourceLineFeeds;
        for (int i = start; i < end; i++)
        {
            byte b = source[i];
            int found = classes[b];
            if (found == 0)
                continue;

            if (found == SimpleRejectedByte || i + 1 >= source.Length || source[i + 1] != SimplePartner(b))
                return SimpleSourceDeclined;

            if (b == (byte)'\r')
                shape = SimpleSourceCarriageReturns;
        }

        return shape;
    }

    /// <summary>
    /// Combines the prescan's decision on the bytes before the last vector of a source with its decision on that
    /// vector.
    /// </summary>
    /// <param name="shape">The decision on the bytes before, which may hold the source.</param>
    /// <param name="last">The decision on the last vector.</param>
    /// <returns>The decision on the whole source.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CombineSimpleShapes(int shape, int last) =>
        last == SimpleSourceDeclined ? SimpleSourceDeclined : shape | last;

    /// <summary>
    /// Returns the prescan's decision on sixteen bytes in the form, from their classes.
    /// </summary>
    /// <param name="classes">The classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceCarriageReturns" /> when a byte is a carriage return; otherwise
    /// <see cref="SimpleSourceLineFeeds" />.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SimpleSourceShape(Vector128<byte> classes) =>
        (classes & Vector128.Create(SimpleCarriageReturnClass)) == Vector128<byte>.Zero ? SimpleSourceLineFeeds : SimpleSourceCarriageReturns;

    /// <summary>
    /// Returns the prescan's decision on thirty-two bytes in the form, from their classes.
    /// </summary>
    /// <param name="classes">The classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceCarriageReturns" /> when a byte is a carriage return; otherwise
    /// <see cref="SimpleSourceLineFeeds" />.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SimpleSourceShape(Vector256<byte> classes) =>
        (classes & Vector256.Create(SimpleCarriageReturnClass)) == Vector256<byte>.Zero ? SimpleSourceLineFeeds : SimpleSourceCarriageReturns;

    /// <summary>
    /// Returns the prescan's decision on sixty-four bytes in the form, from their classes.
    /// </summary>
    /// <param name="classes">The classes.</param>
    /// <returns>
    /// <see cref="SimpleSourceCarriageReturns" /> when a byte is a carriage return; otherwise
    /// <see cref="SimpleSourceLineFeeds" />.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SimpleSourceShape(Vector512<byte> classes) =>
        (classes & Vector512.Create(SimpleCarriageReturnClass)) == Vector512<byte>.Zero ? SimpleSourceLineFeeds : SimpleSourceCarriageReturns;

    /// <summary>
    /// Returns the byte the simple block form requires right after a byte that opens a pair.
    /// </summary>
    /// <param name="b">The opening byte: an opening bracket or brace, or a carriage return.</param>
    /// <returns>The closing bracket or brace, or a line feed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte SimplePartner(byte b) =>
        b == (byte)'\r' ? (byte)'\n' : (byte)(b + 2);

    /// <summary>
    /// Computes the byte the simple block form requires right after each of sixteen bytes that opens a pair.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>
    /// The partners, meaningful for the bytes that open a pair: two more than a bracket or brace, and a line feed for a
    /// carriage return.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> SimplePartners(Vector128<byte> bytes) =>
        bytes + Vector128.Create((byte)2) - (Vector128.Equals(bytes, Vector128.Create((byte)'\r')) & Vector128.Create((byte)5));

    /// <summary>
    /// Computes the byte the simple block form requires right after each of thirty-two bytes that opens a pair.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>
    /// The partners, meaningful for the bytes that open a pair: two more than a bracket or brace, and a line feed for a
    /// carriage return.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> SimplePartners(Vector256<byte> bytes) =>
        bytes + Vector256.Create((byte)2) - (Vector256.Equals(bytes, Vector256.Create((byte)'\r')) & Vector256.Create((byte)5));

    /// <summary>
    /// Computes the byte the simple block form requires right after each of sixty-four bytes that opens a pair.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>
    /// The partners, meaningful for the bytes that open a pair: two more than a bracket or brace, and a line feed for a
    /// carriage return.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<byte> SimplePartners(Vector512<byte> bytes) =>
        bytes + Vector512.Create((byte)2) - (Vector512.Equals(bytes, Vector512.Create((byte)'\r')) & Vector512.Create((byte)5));

    /// <summary>
    /// Gets the classes of the low four bits of a byte: for each row pattern of the byte table, whether the row selects
    /// those low four bits.
    /// </summary>
    /// <returns>The sixteen classes, indexed by the low four bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> SimpleLowNibbleClasses() =>
        Vector128.Create((byte)0x13, 0x07, 0x03, 0x03, 0x03, 0x07, 0x07, 0x03, 0x03, 0x03, 0x06, 0x43, 0x23, 0x82, 0x0B, 0x2B);

    /// <summary>
    /// Gets the classes of the high four bits of a byte: the row pattern of the bytes that share them.
    /// </summary>
    /// <returns>The sixteen classes, indexed by the high four bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> SimpleHighNibbleClasses() =>
        Vector128.Create((byte)0x81, 0x02, 0x04, 0x08, 0x10, 0x40, 0x10, 0x60, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02);

    /// <summary>
    /// Classifies sixteen bytes by their low and high four bits.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="low">The classes of the low four bits.</param>
    /// <param name="high">The classes of the high four bits.</param>
    /// <returns>
    /// The classes, nonzero for each rejected byte, each opening bracket or brace and each carriage return.
    /// </returns>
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
    /// <returns>
    /// The classes, nonzero for each rejected byte, each opening bracket or brace and each carriage return.
    /// </returns>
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
    /// <returns>
    /// The classes, nonzero for each rejected byte, each opening bracket or brace and each carriage return.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<byte> ClassifySimpleBytes(Vector512<byte> bytes, Vector512<byte> low, Vector512<byte> high)
    {
        Vector512<byte> nibble = Vector512.Create((byte)0x0F);
        return Avx512BW.Shuffle(low, bytes & nibble) & Avx512BW.Shuffle(high, Vector512.ShiftRightLogical(bytes.AsUInt16(), 4).AsByte() & nibble);
    }

    /// <summary>
    /// Determines whether sixteen bytes hold a byte the simple block form may not hold or a byte that opens a pair, by
    /// comparing them with the rejected and opening ranges, which hold the carriage return among the control
    /// characters.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns><see langword="true" /> when one of the bytes is rejected or opens a pair.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HasNonSimpleOrPairedByte(Vector128<byte> bytes)
    {
        Vector128<byte> two = Vector128.Create((byte)2);
        Vector128<byte> found = Vector128.AndNot(
                Vector128.GreaterThan(bytes - Vector128.Create((byte)' '), Vector128.Create((byte)('~' - ' '))),
                Vector128.Equals(bytes, Vector128.Create((byte)'\n')))
            | Vector128.Equals(bytes, Vector128.Create((byte)'!'))
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'%'), Vector128<byte>.One)
            | Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'>'), two)
            | Vector128.Equals(bytes & Vector128.Create((byte)0xDF), Vector128.Create((byte)'['))
            | Vector128.Equals(bytes, Vector128.Create((byte)'|'))
            | Vector128.Equals(bytes, Vector128.Create((byte)'*'))
            | Vector128.Equals(bytes, Vector128.Create((byte)'`'));
        return found != Vector128<byte>.Zero;
    }
}
