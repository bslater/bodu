// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ImmutableArrayConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Runtime.InteropServices;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Converts an <see cref="ImmutableArray{T}" /> through the converter of the array it wraps, so that neither reading
/// nor writing one copies its elements.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
/// <remarks>
/// An immutable array never given a value, whose array is <see langword="null" />, is written as an empty one.
/// </remarks>
internal sealed class ImmutableArrayConverter<T>
    : SharedConverter<ImmutableArray<T>>
{
    /// <summary>The converter for the array.</summary>
    private readonly CollectionConverter<T[], T> _array;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImmutableArrayConverter{T}" /> class.
    /// </summary>
    /// <param name="elementConverter">The converter for the element type.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="elementConverter" /> is <see langword="null" />.
    /// </exception>
    public ImmutableArrayConverter(FormatConverter elementConverter)
    {
        _array = new CollectionConverter<T[], T>(elementConverter, CollectionStrategy.Array);
    }

    /// <inheritdoc />
    public override ImmutableArray<T> Read(ref FormatReader reader, Type typeToConvert, FormatOptions options) =>
        ImmutableCollectionsMarshal.AsImmutableArray<T>(_array.Read(ref reader, typeof(T[]), options));

    /// <inheritdoc />
    public override void Write(FormatWriter writer, ImmutableArray<T> value, FormatOptions options) =>
        _array.Write(writer, ImmutableCollectionsMarshal.AsArray(value) ?? [], options);
}
