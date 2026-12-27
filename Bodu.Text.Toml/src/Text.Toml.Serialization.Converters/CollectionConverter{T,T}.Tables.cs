// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionConverter{T,T}.Tables.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization.Converters;

internal sealed partial class CollectionConverter<TCollection, TElement>
{
    /// <summary>Whether the element converter writes every element as a table: 0 until it is first asked, 1 when it does and 2 when it does not.</summary>
    private int _elementsAreTables;

    /// <summary>
    /// Gets a value indicating whether the element converter writes every element it is given as a table, which makes a
    /// non-empty collection written as a table member an array of tables.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when the element converter is the built-in object or dictionary converter, each of which
    /// writes one table for each element a write completes with; otherwise <see langword="false" />.
    /// </value>
    /// <remarks>
    /// The answer depends only on the converter, so it is computed on the first write and kept; two threads that
    /// compute it at once store the same value. A converter of the caller's own, or one that dispatches on the
    /// element's runtime type, may write anything, so the writer decides from the elements it writes.
    /// </remarks>
    private bool ElementsAreTables
    {
        get
        {
            int answer = _elementsAreTables;
            if (answer == 0)
                _elementsAreTables = answer = IsTableConverter(_elementConverter.Converter) ? 1 : 2;

            return answer == 1;
        }
    }

    /// <summary>
    /// Determines whether a converter is one of the built-in converters that write every value they are given as a
    /// table.
    /// </summary>
    /// <param name="converter">The element converter.</param>
    /// <returns>
    /// <see langword="true" /> for the object converter of <typeparamref name="TElement" />, a dictionary converter, or
    /// the converter that writes a type it cannot create as a dictionary of its entries; otherwise
    /// <see langword="false" />.
    /// </returns>
    private static bool IsTableConverter(TomlConverter converter)
    {
        if (converter is DeferredConverter<TElement> deferred)
            converter = deferred.UnderlyingConverter;

        if (converter is ObjectConverter<TElement> or IEntriesConverter { WritesDictionary: true })
            return true;

        Type type = converter.GetType();
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DictionaryConverter<,,>);
    }
}
