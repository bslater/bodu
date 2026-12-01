// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionConverter{T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Converts a collection of <typeparamref name="TElement" /> to and from a TOML array, materializing the declared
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
    : TomlConverter<TCollection>
    where TCollection : class
{
    /// <inheritdoc />
    public override TCollection Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options)
    {
        if (reader.TokenType != TomlTokenType.StartArray)
        {
            throw new TomlSerializationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ExpectedArray, reader.TokenType));
        }

        // The array's element count sizes an array the elements are read into, or a list the converter returns; an
        // element converter that reads more or fewer tokens than its element's can make the count differ from the
        // number of elements read, which then materialize as they always did.
        int count = reader.ChildCount;
        if (ReadsIntoArray(count))
            return ReadArray(ref reader, options, count);

        List<TElement> items = RentItems(count);
        int index = 0;
        while (reader.Read() && reader.TokenType != TomlTokenType.EndArray)
        {
            try
            {
                items.Add(_elementConverter.Read(ref reader, options));
            }
            catch (TomlSerializationException ex)
            {
                ex.Path = TomlSerializationException.CombinePath("[" + index.ToString(CultureInfo.InvariantCulture) + "]", ex.Path);
                reader.StampPosition(ex);
                throw;
            }

            index++;
        }

        return CompleteCounted(items);
    }

    /// <summary>
    /// Reads the elements of an array counted to hold at least one into an array of their number, as the declared array
    /// type, moving them to a list should more of them be read.
    /// </summary>
    /// <param name="reader">The reader, positioned on the array's start token.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="count">The number of elements the array is counted to hold.</param>
    /// <returns>The materialized array.</returns>
    /// <exception cref="TomlSerializationException">An element cannot be bound to the element type.</exception>
    private TCollection ReadArray(ref TomlDocumentReader reader, TomlSerializerOptions options, int count)
    {
        var array = new TElement[count];
        List<TElement>? spilled = null;
        int index = 0;
        while (reader.Read() && reader.TokenType != TomlTokenType.EndArray)
        {
            TElement element;
            try
            {
                element = _elementConverter.Read(ref reader, options);
            }
            catch (TomlSerializationException ex)
            {
                ex.Path = TomlSerializationException.CombinePath("[" + index.ToString(CultureInfo.InvariantCulture) + "]", ex.Path);
                reader.StampPosition(ex);
                throw;
            }

            if (spilled is null && index < array.Length)
                array[index] = element;
            else
                (spilled ??= SpillArray(array)).Add(element);

            index++;
        }

        return CompleteArray(array, index, spilled);
    }

    /// <inheritdoc />
    public override void Write(Utf8TomlWriter writer, TCollection value, TomlSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        TomlWriteStack? state = writer.WriteStack;
        if (state is { HasFailure: true })
            return;

        if (state is not null && !state.TryEnterReference(value))
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_CycleDetected, typeof(TCollection)));
            return;
        }

        try
        {
            if (state is not null && writer.Depth >= writer.EffectiveMaxDepth)
            {
                state.SetFailure(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
                return;
            }

            // An array of elements the element converter writes as tables is an array of tables when it is a table
            // member, which the writer can then write section by section as the elements arrive.
            if (ElementsAreTables)
                writer.WriteStartArrayOfTables();
            else
                writer.WriteStartArray();

            int index = 0;
            foreach (TElement element in ElementEnumerator<TElement>.Create(value))
            {
                if (element is null)
                    throw new TomlSerializationException(TomlResourceStrings.Op_NotSupported_NullCollectionElement);

                // A failure recorded while the element was written takes the element's index onto its path as the
                // write unwinds.
                _elementConverter.Write(writer, element, options);
                if (state is { HasFailure: true })
                {
                    state.PrependPath(index);
                    return;
                }

                index++;
            }

            writer.WriteEndArray();
        }
        finally
        {
            if (state is not null)
                state.ExitReference(value);
        }
    }
}
