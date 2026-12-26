// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionTypeKat{T,T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// A row of <see cref="CollectionTypeCatalog" /> for one collection type.
/// </summary>
/// <typeparam name="TCollection">The collection type the member declares.</typeparam>
/// <typeparam name="TReference">The array or dictionary type the collection is written like.</typeparam>
/// <typeparam name="TEntry">The type of the elements, or of the key and value pairs.</typeparam>
public sealed class CollectionTypeKat<TCollection, TReference, TEntry>
    : CollectionTypeKat
    where TCollection : IEnumerable<TEntry>
    where TReference : IEnumerable<TEntry>
{
    /// <summary>Creates the collection from entries in order.</summary>
    private readonly Func<IEnumerable<TEntry>, TCollection> _create;

    /// <summary>Creates the array or dictionary from entries in order.</summary>
    private readonly Func<IEnumerable<TEntry>, TReference> _createReference;

    /// <summary>The collection the row writes.</summary>
    private readonly TCollection _value;

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionTypeKat{TCollection, TReference, TEntry}" /> class.
    /// </summary>
    /// <param name="name">The name of the row.</param>
    /// <param name="create">Creates the collection from entries in order.</param>
    /// <param name="createReference">Creates the array or dictionary from entries in order.</param>
    /// <param name="entries">The entries the collection is created from.</param>
    public CollectionTypeKat(string name, Func<IEnumerable<TEntry>, TCollection> create, Func<IEnumerable<TEntry>, TReference> createReference, params TEntry[] entries)
        : base(name)
    {
        ArgumentNullException.ThrowIfNull(create);

        _create = create;
        _createReference = createReference;
        _value = create(entries);
    }

    /// <inheritdoc />
    public override Type DeclaredType =>
        typeof(TCollection);

    /// <inheritdoc />
    /// <remarks>
    /// The entries are written in the order the collection enumerates them and read in the order they were written, so
    /// a stack is read reversed.
    /// </remarks>
    public override object[] EntriesRead =>
        [.. _create([.. _value]).Cast<object>()];

    /// <inheritdoc />
    public override byte[] Write(ISerializerUnderTest serializer)
    {
        ArgumentNullException.ThrowIfNull(serializer);

        return serializer.Serialize(new MemberOf<TCollection> { Value = _value });
    }

    /// <inheritdoc />
    public override byte[] WriteReference(ISerializerUnderTest serializer)
    {
        ArgumentNullException.ThrowIfNull(serializer);

        return serializer.Serialize(new MemberOf<TReference> { Value = _createReference(_value) });
    }

    /// <inheritdoc />
    public override object? Read(ISerializerUnderTest serializer, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(serializer);

        return serializer.Deserialize<MemberOf<TCollection>>(data).Value;
    }
}
