// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ElementListCache{T}.cs" company="Bodu Pty. Ltd.">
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

/// <summary>
/// Keeps, per thread, an empty list of <typeparamref name="T" /> that a collection converter reads elements into when
/// the list is not itself the collection it returns, as for an array, a queue or a set, so that reading such a
/// collection does not build and discard a list each time.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
/// <remarks>
/// <see cref="Rent" /> takes the thread's list, leaving none, and <see cref="Return" /> clears a list and keeps it for
/// the next read. A collection read while another of the same element type is being read, as a nested one is, finds no
/// list and creates its own. A read that fails does not return its list, which is then collected with the elements it
/// holds, so no element of a failed read is kept. A list whose capacity grew beyond <see cref="MaxRetainedCapacity" />
/// is not kept, so that a thread keeps only small lists.
/// </remarks>
internal static class ElementListCache<T>
{
    /// <summary>The largest capacity of a list kept for reuse.</summary>
    internal const int MaxRetainedCapacity = 1024;

    /// <summary>The empty list this thread keeps, or <see langword="null" /> when none is kept or it is in use.</summary>
    [ThreadStatic]
    private static List<T>? s_list;

    /// <summary>
    /// Takes the empty list this thread keeps, or creates one when it keeps none.
    /// </summary>
    /// <returns>
    /// An empty list, which the caller passes to <see cref="Return" /> once it has read its collection.
    /// </returns>
    internal static List<T> Rent()
    {
        List<T>? list = s_list;
        if (list is null)
            return [];

        s_list = null;
        return list;
    }

    /// <summary>
    /// Clears a list <see cref="Rent" /> gave and keeps it for the thread's next read, unless it grew beyond
    /// <see cref="MaxRetainedCapacity" />.
    /// </summary>
    /// <param name="list">The list to keep.</param>
    internal static void Return(List<T> list)
    {
        if (list.Capacity > MaxRetainedCapacity)
            return;

        list.Clear();
        s_list = list;
    }
}
