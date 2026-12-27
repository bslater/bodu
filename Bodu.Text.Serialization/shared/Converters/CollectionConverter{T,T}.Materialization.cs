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
#if !BENCODE
    /// <summary>The largest number of elements a sequence may be counted to hold for its array or list to be sized for them before they are read, which keeps the capacity a list grows to within the range of <see cref="int" />.</summary>
    internal const int MaxPresizedCount = 1 << 30;

    /// <summary>The number of elements a list created empty first makes room for, which <see cref="List{T}" /> doubles each time it is full.</summary>
    private const int ListGrowthStart = 4;
#endif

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

#if !BENCODE
    /// <summary>
    /// Gets an empty list to read the elements of a sequence counted to hold a given number of them into, as
    /// <see cref="RentItems()" /> does, a list the converter returns being given room for them at once.
    /// </summary>
    /// <param name="count">The number of elements the sequence is counted to hold.</param>
    /// <returns>
    /// The empty list, which the caller passes to <see cref="CompleteCounted" /> once every element is read.
    /// </returns>
    /// <remarks>
    /// A list the converter returns is created with the capacity a list created empty grows to as that many elements
    /// are added to it one at a time, so that it is never copied to a larger one while they are read and is returned
    /// with the capacity it always had; <see cref="CompleteCounted" /> corrects it should the sequence hold another
    /// number of elements.
    /// </remarks>
    private List<TElement> RentItems(int count) =>
        _strategy == CollectionStrategy.ListAssignable && count > 0 && count <= MaxPresizedCount
            ? new List<TElement>(GrownListCapacity(count))
            : RentItems();

    /// <summary>
    /// Materializes the declared collection type from the elements read into a list <see cref="RentItems(int)" /> gave,
    /// as <see cref="Complete" /> does, giving a list the converter returns the capacity a list created empty would
    /// have grown to for them.
    /// </summary>
    /// <param name="items">The read elements, in the list <see cref="RentItems(int)" /> gave.</param>
    /// <returns>The materialized collection.</returns>
    private TCollection CompleteCounted(List<TElement> items)
    {
        // Past MaxPresizedCount elements a list has grown, from any power of two it started at, to the length it grows
        // to from four elements, so only a list of fewer can hold another capacity than one created empty.
        if (_strategy == CollectionStrategy.ListAssignable && items.Count <= MaxPresizedCount)
        {
            int capacity = GrownListCapacity(items.Count);
            if (items.Capacity != capacity)
                items.Capacity = capacity;
        }

        return Complete(items);
    }

    /// <summary>
    /// Determines whether the elements of a sequence counted to hold a given number of them are read into an array of
    /// that length rather than into a list.
    /// </summary>
    /// <param name="count">The number of elements the sequence is counted to hold.</param>
    /// <returns>
    /// <see langword="true" /> when the declared type is an array and the sequence holds at least one element;
    /// otherwise <see langword="false" />, and the elements are read into a list.
    /// </returns>
    /// <remarks>
    /// An empty sequence is read as it always was, into an array <see cref="List{T}.ToArray" /> returns, which is the
    /// empty array of <see cref="List{T}" /> itself.
    /// </remarks>
    private bool ReadsIntoArray(int count) =>
        _strategy == CollectionStrategy.Array && count > 0 && count <= MaxPresizedCount;

    /// <summary>
    /// Materializes the declared array type from the elements read into an array sized for the number of elements the
    /// sequence was counted to hold, or, when it held another number, from them as they are read into a list.
    /// </summary>
    /// <param name="array">The array the elements were read into, in order, for as long as they fit.</param>
    /// <param name="count">The number of elements read.</param>
    /// <param name="spilled">
    /// The list the elements were read into once one did not fit, which holds every element read, or
    /// <see langword="null" /> when every element fit.
    /// </param>
    /// <returns>The materialized array.</returns>
    /// <remarks>
    /// An array that holds exactly the elements read is the array <see cref="List{T}.ToArray" /> would have returned
    /// for them: a new array of their number, in their order. Any other is materialized from a list, as before.
    /// </remarks>
    private TCollection CompleteArray(TElement[] array, int count, List<TElement>? spilled)
    {
        if (spilled is null && count == array.Length)
            return (TCollection)(object)array;

        if (spilled is null)
        {
            spilled = RentItems();
            for (int i = 0; i < count; i++)
                spilled.Add(array[i]);
        }

        return Complete(spilled);
    }

    /// <summary>
    /// Moves the elements read into an array that holds no more into a list that the rest are read into.
    /// </summary>
    /// <param name="array">The full array, which holds every element read so far.</param>
    /// <returns>The list, holding the array's elements in order.</returns>
    private List<TElement> SpillArray(TElement[] array)
    {
        List<TElement> items = RentItems();
        items.AddRange(array);
        return items;
    }

    /// <summary>
    /// Gets the capacity a list created empty has once a number of elements have been added to it one at a time.
    /// </summary>
    /// <param name="count">The number of elements, at most <see cref="MaxPresizedCount" />.</param>
    /// <returns>
    /// Zero for none; otherwise the smallest power of two that is at least <paramref name="count" /> and at least
    /// <see cref="ListGrowthStart" />, since a list makes room for that many elements at its first and doubles its room
    /// each time it is full.
    /// </returns>
    internal static int GrownListCapacity(int count) =>
        count == 0 ? 0 : Math.Max(ListGrowthStart, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)count));
#endif

    /// <summary>
    /// Materializes the declared collection type from the read elements, and gives back the list they were read into
    /// when the collection is not that list.
    /// </summary>
    /// <param name="items">The read elements, in the list <see cref="RentItems()" /> gave.</param>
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
            CollectionStrategy.ConcreteCollection => MaterializeConcrete(items),
            _ => (TCollection)UnfillableCollections.Create(_strategy, items),
        };

    /// <summary>
    /// Materializes a concrete collection by creating an instance and adding each element.
    /// </summary>
    /// <param name="items">The read elements.</param>
    /// <returns>The materialized collection.</returns>
    /// <exception cref="FormatSerializationException">
    /// Thrown when the collection is a dictionary read from its pairs, and a pair has no key or repeats one.
    /// </exception>
    private static TCollection MaterializeConcrete(List<TElement> items)
    {
        TCollection instance = Activator.CreateInstance<TCollection>()!;
        var collection = (ICollection<TElement>)instance;
        try
        {
            foreach (TElement element in items)
                collection.Add(element);
        }
        catch (ArgumentException ex) when (typeof(TElement).IsGenericType && typeof(TElement).GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
        {
            throw ValueConversionFailure.Create(typeof(TCollection), ex);
        }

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
