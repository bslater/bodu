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

        List<TElement> items = RentItems();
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

        return Complete(items);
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
            foreach (TElement element in new ElementEnumerator<TElement>((IEnumerable<TElement>)value))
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
