// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionTypeKat.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Test.Serialization;

/// <summary>
/// A row of <see cref="CollectionTypeCatalog" />: a value of a collection type, held by a member, and the array or
/// dictionary whose text a serializer writes for it.
/// </summary>
public abstract class CollectionTypeKat
    : IKat
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionTypeKat" /> class.
    /// </summary>
    /// <param name="name">The name of the row.</param>
    protected CollectionTypeKat(string name)
    {
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>
    /// Gets the type the member declares.
    /// </summary>
    /// <value>The collection type.</value>
    public abstract Type DeclaredType { get; }

    /// <summary>
    /// Gets the entries that reading back what was written gives, in the order the collection read enumerates them.
    /// </summary>
    /// <value>The elements, or the key and value pairs.</value>
    public abstract object[] EntriesRead { get; }

    /// <summary>
    /// Writes the model whose member holds the collection.
    /// </summary>
    /// <param name="serializer">The serializer.</param>
    /// <returns>The text or bytes written.</returns>
    public abstract byte[] Write(ISerializerUnderTest serializer);

    /// <summary>
    /// Writes the model whose member holds an array, or a dictionary, of the same entries in the same order.
    /// </summary>
    /// <param name="serializer">The serializer.</param>
    /// <returns>The text or bytes written, which the collection's must equal.</returns>
    public abstract byte[] WriteReference(ISerializerUnderTest serializer);

    /// <summary>
    /// Reads the model and returns the collection its member holds.
    /// </summary>
    /// <param name="serializer">The serializer.</param>
    /// <param name="data">The text or bytes to read.</param>
    /// <returns>The collection.</returns>
    public abstract object? Read(ISerializerUnderTest serializer, byte[] data);
}
