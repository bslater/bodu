// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DictionaryStrategy.cs" company="Bodu Pty. Ltd.">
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
/// Identifies how a <see cref="DictionaryConverter{TDictionary, TKey, TValue}" /> materializes the dictionary it
/// produces when reading.
/// </summary>
internal enum DictionaryStrategy
{
    /// <summary>
    /// The target is an interface that <see cref="Dictionary{TKey, TValue}" /> satisfies; the read dictionary is
    /// returned directly.
    /// </summary>
    DictionaryAssignable,

    /// <summary>
    /// The target is a concrete dictionary type with a public parameterless constructor; an instance is created and the
    /// read entries are set through <see cref="IDictionary{TKey, TValue}" />.
    /// </summary>
    ConcreteDictionary,

    /// <summary>
    /// The target is <see cref="System.Collections.Immutable.ImmutableDictionary{TKey, TValue}" /> or its interface.
    /// </summary>
    ImmutableDictionary,

    /// <summary>
    /// The target is <see cref="System.Collections.Immutable.ImmutableSortedDictionary{TKey, TValue}" />.
    /// </summary>
    ImmutableSortedDictionary,

    /// <summary>
    /// The target is <see cref="System.Collections.Frozen.FrozenDictionary{TKey, TValue}" />.
    /// </summary>
    FrozenDictionary,

    /// <summary>
    /// The target is <see cref="System.Collections.ObjectModel.ReadOnlyDictionary{TKey, TValue}" />.
    /// </summary>
    ReadOnlyDictionary,
}
