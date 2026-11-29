// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionConverter{T,T}.Materialization.cs" company="Bodu Pty. Ltd.">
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

// The format-neutral half of the collection converter: its construction, and the materialization of the declared
// collection type from the elements the format's own part (its Read method, beside its Write) has read.
internal sealed partial class CollectionConverter<TCollection, TElement>
{
    /// <summary>The converter for the element type.</summary>
    private readonly TypedConverter<TElement> _elementConverter;

    /// <summary>The strategy used to materialize the collection when reading.</summary>
    private readonly CollectionStrategy _strategy;

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionConverter{TCollection, TElement}" /> class.
    /// </summary>
    /// <param name="elementConverter">The converter for the element type.</param>
    /// <param name="strategy">The strategy used to materialize the collection.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="elementConverter" /> is <see langword="null" />.
    /// </exception>
    /// <remarks>
    /// A concrete collection of exactly <see cref="List{T}" /> is materialized as the list the elements were read into,
    /// which a new list filled from it, element by element in the same order, would only copy.
    /// </remarks>
    public CollectionConverter(FormatConverter elementConverter, CollectionStrategy strategy)
    {
        ThrowHelper.ThrowIfNull(elementConverter);
        _elementConverter = new TypedConverter<TElement>(elementConverter);
        _strategy = strategy == CollectionStrategy.ConcreteCollection && typeof(TCollection) == typeof(List<TElement>)
            ? CollectionStrategy.ListAssignable
            : strategy;
    }

    /// <summary>
    /// Gets an empty list to read the elements into: a new one when it is the collection returned, and otherwise the
    /// one the thread keeps for elements of <typeparamref name="TElement" />.
    /// </summary>
    /// <returns>
    /// The empty list, which the caller passes to <see cref="Complete" /> once every element is read.
    /// </returns>
    /// <remarks>
    /// A <see cref="List{T}" /> the converter returns is created as reading always created it, so its capacity is
    /// unchanged; any other collection is materialized from the list, which is then given back for the next read.
    /// </remarks>
    private List<TElement> RentItems() =>
        _strategy == CollectionStrategy.ListAssignable ? [] : ElementListCache<TElement>.Rent();

    /// <summary>
    /// Materializes the declared collection type from the read elements, and gives back the list they were read into
    /// when the collection is not that list.
    /// </summary>
    /// <param name="items">The read elements, in the list <see cref="RentItems" /> gave.</param>
    /// <returns>The materialized collection.</returns>
    private TCollection Complete(List<TElement> items)
    {
        TCollection collection = Materialize(items);
        if (_strategy != CollectionStrategy.ListAssignable)
            ElementListCache<TElement>.Return(items);

        return collection;
    }

    /// <summary>
    /// Materializes the declared collection type from the read elements.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized collection.</returns>
    private TCollection Materialize(List<TElement> items) =>
        _strategy switch
        {
            CollectionStrategy.Array => (TCollection)(object)items.ToArray(),
            CollectionStrategy.ListAssignable => (TCollection)(object)items,
            CollectionStrategy.Queue => MaterializeQueue(items),
            CollectionStrategy.Stack => MaterializeStack(items),
            CollectionStrategy.ConcurrentQueue => MaterializeConcurrentQueue(items),
            CollectionStrategy.ConcurrentStack => MaterializeConcurrentStack(items),
            CollectionStrategy.ConcurrentBag => MaterializeConcurrentBag(items),
            _ => MaterializeConcrete(items),
        };

    /// <summary>
    /// Materializes a concrete collection by creating an instance and adding each element.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized collection.</returns>
    private static TCollection MaterializeConcrete(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var collection = (ICollection<TElement>)instance;
        foreach (TElement element in items)
            collection.Add(element);

        return instance;
    }

    /// <summary>
    /// Materializes a <see cref="Queue{T}" /> (or subclass) by enqueuing each element in document order.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized queue.</returns>
    private static TCollection MaterializeQueue(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var queue = (Queue<TElement>)(object)instance;
        foreach (TElement element in items)
            queue.Enqueue(element);

        return instance;
    }

    /// <summary>
    /// Materializes a <see cref="Stack{T}" /> (or subclass) by pushing each element in document order, so enumeration
    /// yields the elements in reverse document order.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized stack.</returns>
    private static TCollection MaterializeStack(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var stack = (Stack<TElement>)(object)instance;
        foreach (TElement element in items)
            stack.Push(element);

        return instance;
    }

    /// <summary>
    /// Materializes a <see cref="System.Collections.Concurrent.ConcurrentQueue{T}" /> (or subclass) by enqueuing each
    /// element in document order.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized queue.</returns>
    private static TCollection MaterializeConcurrentQueue(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var queue = (System.Collections.Concurrent.ConcurrentQueue<TElement>)(object)instance;
        foreach (TElement element in items)
            queue.Enqueue(element);

        return instance;
    }

    /// <summary>
    /// Materializes a <see cref="System.Collections.Concurrent.ConcurrentStack{T}" /> (or subclass) by pushing each
    /// element in document order, so enumeration yields the elements in reverse document order.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized stack.</returns>
    private static TCollection MaterializeConcurrentStack(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var stack = (System.Collections.Concurrent.ConcurrentStack<TElement>)(object)instance;
        foreach (TElement element in items)
            stack.Push(element);

        return instance;
    }

    /// <summary>
    /// Materializes a <see cref="System.Collections.Concurrent.ConcurrentBag{T}" /> (or subclass) by adding each
    /// element.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized bag.</returns>
    private static TCollection MaterializeConcurrentBag(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var bag = (System.Collections.Concurrent.ConcurrentBag<TElement>)(object)instance;
        foreach (TElement element in items)
            bag.Add(element);

        return instance;
    }
}
