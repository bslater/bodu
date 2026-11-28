// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionConverter{T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Converts a collection of <typeparamref name="TElement" /> to and from a Bencode list, materializing the declared
/// collection type <typeparamref name="TCollection" /> according to a <see cref="CollectionStrategy" />.
/// </summary>
/// <typeparam name="TCollection">
/// The declared collection type (an array, a list, a list-compatible interface, a concrete collection, or a queue-,
/// stack-, or bag-shaped collection).
/// </typeparam>
/// <typeparam name="TElement">The element type.</typeparam>
/// <remarks>
/// <para>
/// Writing always enumerates the collection in its natural enumeration order. For <see cref="Queue{T}" /> and
/// <see cref="System.Collections.Concurrent.ConcurrentQueue{T}" /> that is dequeue (first-in) order, so a queue
/// round-trips unchanged. For <see cref="Stack{T}" /> and
/// <see cref="System.Collections.Concurrent.ConcurrentStack{T}" /> enumeration yields pop order (most recently pushed
/// first), while reading pushes the document's elements in document order - so a serialize/deserialize round-trip
/// reverses a stack. <see cref="System.Collections.Concurrent.ConcurrentBag{T}" /> makes no enumeration-order guarantee
/// in either direction.
/// </para>
/// </remarks>
internal sealed partial class CollectionConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TCollection, TElement>
    : BencodeConverter<TCollection>
    where TCollection : class
{
    /// <inheritdoc />
    public override TCollection Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options)
    {
        if (reader.TokenType != BencodeTokenType.StartList)
        {
            throw new BencodeSerializationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_ExpectedList, reader.TokenType),
                reader.TokenStartIndex);
        }

        List<TElement> items = [];
        while (reader.Read() && reader.TokenType != BencodeTokenType.EndList)
            items.Add((TElement)_elementConverter.ReadAsObject(ref reader, typeof(TElement), options)!);

        return Materialize(items);
    }

    /// <inheritdoc />
    public override void Write(Utf8BencodeWriter writer, TCollection value, BencodeSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        BencodeWriteStack? state = writer.WriteStack;
        if (state is { HasFailure: true })
            return;

        if (state is not null && writer.CurrentDepth >= writer.EffectiveMaxDepth)
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
            return;
        }

        writer.WriteStartList();
        foreach (TElement element in (IEnumerable<TElement>)value)
        {
            if (element is null)
                throw new BencodeSerializationException(BencodeResourceStrings.Op_NotSupported_NullCollectionElement);

            _elementConverter.WriteAsObject(writer, element, options);
            if (state is { HasFailure: true })
                return;
        }

        writer.WriteEndList();
    }
}
