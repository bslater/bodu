// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ServiceCatalog.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using CsToml;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// The configuration model every mapper in the comparison reads and writes.
/// </summary>
/// <remarks>
/// The keys of the generated documents are the member names, so that every library runs with its default options. The
/// attributes are CsToml's: it maps a type only through its source generator. No other library looks at them.
/// </remarks>
[TomlSerializedObject]
public sealed partial class ServiceCatalog
{
    /// <summary>Gets or sets the catalog's title.</summary>
    [TomlValueOnSerialized]
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the instant the catalog was generated.</summary>
    [TomlValueOnSerialized]
    public DateTimeOffset Generated { get; set; }

    /// <summary>Gets or sets the database settings.</summary>
    [TomlValueOnSerialized]
    public DatabaseSettings Database { get; set; } = new();

    /// <summary>Gets or sets the services, written as an array of tables.</summary>
    [TomlValueOnSerialized]
    public List<ServiceSettings> Services { get; set; } = [];
}
