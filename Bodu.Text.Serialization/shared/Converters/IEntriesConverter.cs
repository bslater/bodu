// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IEntriesConverter.cs" company="Bodu Pty. Ltd.">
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
/// Implemented by the converter that writes a collection or a dictionary, which it cannot create, through the converter
/// of the interface it enumerates through.
/// </summary>
internal interface IEntriesConverter
{
    /// <summary>
    /// Gets a value indicating whether every value is written as a dictionary of its entries.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when it is; <see langword="false" /> when it is written as a collection of its elements.
    /// </value>
    bool WritesDictionary { get; }
}
