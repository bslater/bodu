// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ElementListCacheTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies the shared <see cref="ElementListCache{T}" /> that the collection converters read elements into when the
/// list is not the collection they return, as Bodu.Text.Bencode compiles it.
/// </summary>
/// <remarks>
/// Each test runs on one thread, whose list the other tests on it may have used, so a test compares the lists it takes
/// rather than assuming none is kept when it starts.
/// </remarks>
[TestClass]
public partial class ElementListCacheTests
{
    /// <summary>
    /// Adds an object to a list and returns a weak reference to it, from a method of its own, so that no local of the
    /// caller keeps the object alive.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>A weak reference to the added object.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddObject(List<object> list)
    {
        object value = new();
        list.Add(value);
        return new WeakReference(value);
    }

    /// <summary>
    /// Collects garbage until finalizers have run.
    /// </summary>
    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
