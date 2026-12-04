// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionConverter{T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts a collection of <typeparamref name="TElement" /> to and from a YAML sequence, materializing the declared
/// collection type <typeparamref name="TCollection" /> according to a <see cref="CollectionStrategy" />.
/// </summary>
/// <typeparam name="TCollection">
/// The declared collection type (an array, a list, a list-compatible interface, a concrete collection, or a queue-,
/// stack-, or bag-shaped collection).
/// </typeparam>
/// <typeparam name="TElement">The element type.</typeparam>
/// <remarks>
/// <para>
/// Writing always enumerates the collection in its natural enumeration order; a null element writes the YAML null
/// scalar rather than being rejected, because YAML - unlike its sibling formats - has a native null form. For
/// <see cref="Queue{T}" /> and <see cref="System.Collections.Concurrent.ConcurrentQueue{T}" /> enumeration is dequeue
/// (first-in) order, so a queue round-trips unchanged. For <see cref="Stack{T}" /> and
/// <see cref="System.Collections.Concurrent.ConcurrentStack{T}" /> enumeration yields pop order (most recently pushed
/// first), while reading pushes the document's elements in document order - so a serialize/deserialize round-trip
/// reverses a stack. <see cref="System.Collections.Concurrent.ConcurrentBag{T}" /> makes no enumeration-order guarantee
/// in either direction.
/// </para>
/// </remarks>
internal sealed partial class CollectionConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TCollection, TElement>
    : YamlConverter<TCollection>
    where TCollection : class
{
    /// <inheritdoc />
    public override TCollection Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
    {
        if (reader.TokenType == YamlTokenType.Null)
            return null!;

        if (reader.TokenType != YamlTokenType.StartSequence)
            throw new YamlSerializationException(YamlResourceStrings.Op_Invalid_YamlExpectedSequence);

        // The sequence's element count sizes an array the elements are read into, or a list the converter returns; an
        // element converter that reads more or fewer tokens than its element's can make the count differ from the
        // number of elements read, which then materialize as they always did.
        int count = reader.CurrentChildCount;
        if (ReadsIntoArray(count))
            return ReadArray(ref reader, options, count);

        List<TElement> items = RentItems(count);
        int index = 0;
        while (reader.Read() && reader.TokenType != YamlTokenType.EndSequence)
        {
            items.Add(ChildBinder.Read(ref reader, _elementConverter, options, index));
            index++;
        }

        return CompleteCounted(items);
    }

    /// <summary>
    /// Reads the elements of a sequence counted to hold at least one into an array of their number, as the declared
    /// array type, moving them to a list should more of them be read.
    /// </summary>
    /// <param name="reader">The reader, positioned on the sequence's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="count">The number of elements the sequence is counted to hold.</param>
    /// <returns>The materialized array.</returns>
    /// <exception cref="YamlSerializationException">An element cannot be bound to the element type.</exception>
    private TCollection ReadArray(ref Utf8YamlReader reader, YamlSerializerOptions options, int count)
    {
        var array = new TElement[count];
        List<TElement>? spilled = null;
        int index = 0;
        while (reader.Read() && reader.TokenType != YamlTokenType.EndSequence)
        {
            TElement element = ChildBinder.Read(ref reader, _elementConverter, options, index);
            if (spilled is null && index < array.Length)
                array[index] = element;
            else
                (spilled ??= SpillArray(array)).Add(element);

            index++;
        }

        return CompleteArray(array, index, spilled);
    }

    /// <inheritdoc />
    public override void Write(Utf8YamlWriter writer, TCollection value, YamlSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        YamlWriteStack? state = writer.WriteStack;
        if (state is not null && !state.TryEnterReference(value))
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlCycleDetected, value.GetType()));
            return;
        }

        // An element written as one scalar records no failure, so its index, which only a failure's path reads, is not
        // tracked.
        YamlWriteStack? pathState = _elementConverter.Converter.WritesScalar ? null : state;
        try
        {
            writer.WriteStartSequence();
            int index = 0;
            foreach (TElement element in new ElementEnumerator<TElement>((IEnumerable<TElement>)value))
            {
                if (state is { HasFailure: true })
                    break;

                pathState?.PushPath(index);
                _elementConverter.Write(writer, element, options);
                pathState?.PopPath();

                index++;
            }

            if (state is { HasFailure: true })
                return;

            writer.WriteEndSequence();
        }
        finally
        {
            if (state is not null)
                state.ExitReference(value);
        }
    }
}
