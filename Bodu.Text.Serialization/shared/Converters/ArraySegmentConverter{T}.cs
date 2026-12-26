// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ArraySegmentConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Converts an <see cref="ArraySegment{T}" /> through the converter of an array of its elements.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
/// <remarks>
/// A segment is read as one that spans an array of its own. A segment never given a value, whose array is
/// <see langword="null" />, is written as an empty one.
/// </remarks>
internal sealed class ArraySegmentConverter<T>
    : SharedConverter<ArraySegment<T>>
{
    /// <summary>The converter for the array.</summary>
    private readonly CollectionConverter<T[], T> _array;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArraySegmentConverter{T}" /> class.
    /// </summary>
    /// <param name="elementConverter">The converter for the element type.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="elementConverter" /> is <see langword="null" />.
    /// </exception>
    public ArraySegmentConverter(FormatConverter elementConverter)
    {
        _array = new CollectionConverter<T[], T>(elementConverter, CollectionStrategy.Array);
    }

    /// <inheritdoc />
    public override ArraySegment<T> Read(ref FormatReader reader, Type typeToConvert, FormatOptions options)
    {
        // YAML reads a null as no array, which the constructor of a segment refuses.
        T[]? array = _array.Read(ref reader, typeof(T[]), options);
        return array is null ? default : new ArraySegment<T>(array);
    }

    /// <inheritdoc />
    public override void Write(FormatWriter writer, ArraySegment<T> value, FormatOptions options) =>
        _array.Write(writer, value.AsSpan().ToArray(), options);
}
