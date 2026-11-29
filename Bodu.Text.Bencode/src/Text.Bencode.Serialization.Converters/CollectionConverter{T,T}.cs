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
    /// <summary>Whether the elements' converter takes part in speculative writes: <c>1</c> when it does, <c>-1</c> when it does not, and <c>0</c> until a speculative write first asks.</summary>
    private int _elementSupportsSpeculation;

    /// <inheritdoc />
    public override TCollection Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options)
    {
        if (reader.TokenType != BencodeTokenType.StartList)
        {
            throw new BencodeSerializationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_ExpectedList, reader.TokenType),
                reader.TokenStartIndex);
        }

        List<TElement> items = RentItems();
        while (reader.Read() && reader.TokenType != BencodeTokenType.EndList)
            items.Add(_elementConverter.Read(ref reader, options));

        return Complete(items);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Inside a speculative write the collection is written only when its enumeration is the framework's own - it is
    /// exactly an array or a <see cref="List{T}" /> - and its elements' converter takes part in speculative writes; a
    /// <see langword="null" /> element abandons the write rather than failing it, so the declaration-order write that
    /// follows fails where it always has.
    /// </remarks>
    public override void Write(Utf8BencodeWriter writer, TCollection value, BencodeSerializerOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        BencodeWriteStack state = writer.WriteStack;
        if (state.HasFailure)
            return;

        if (state.IsAttached && writer.CurrentDepth >= writer.EffectiveMaxDepth)
        {
            state.SetFailure(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterMaxDepthExceeded, writer.EffectiveMaxDepth));
            return;
        }

        if (state.IsSpeculating && !CanWriteSpeculatively(value, options))
        {
            state.AbandonSpeculation();
            return;
        }

        writer.WriteStartList();
        foreach (TElement element in new ElementEnumerator<TElement>((IEnumerable<TElement>)value))
        {
            if (element is null)
            {
                if (state.IsSpeculating)
                {
                    state.AbandonSpeculation();
                    return;
                }

                throw new BencodeSerializationException(BencodeResourceStrings.Op_NotSupported_NullCollectionElement);
            }

            _elementConverter.Write(writer, element, options);
            if (state.HasFailure)
                return;
        }

        writer.WriteEndList();
    }

    /// <summary>
    /// Determines whether the collection may be written inside a speculative write: it is exactly an array or a
    /// <see cref="List{T}" />, whose enumeration is the framework's own, and its elements' converter takes part in
    /// speculative writes.
    /// </summary>
    /// <param name="value">The collection.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns><see langword="true" /> when the collection may be written speculatively.</returns>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "The elements' converter was resolved by the options' converter pipeline, which requires unreferenced code itself, when this converter was created; a nullable elements' converter is asked for the underlying type's converter, which that pipeline resolved and cached then.")]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "The elements' converter was resolved by the options' converter pipeline, which requires dynamic code itself, when this converter was created; a nullable elements' converter is asked for the underlying type's converter, which that pipeline resolved and cached then.")]
    private bool CanWriteSpeculatively(TCollection value, BencodeSerializerOptions options)
    {
        Type type = value.GetType();
        if (type != typeof(TElement[]) && type != typeof(List<TElement>))
            return false;

        // The answer depends only on the element converter and the options, which resolved it, so it is kept.
        int supported = _elementSupportsSpeculation;
        if (supported == 0)
            _elementSupportsSpeculation = supported = SpeculativeWrite.Supports(_elementConverter.Converter, options) ? 1 : -1;

        return supported > 0;
    }
}
