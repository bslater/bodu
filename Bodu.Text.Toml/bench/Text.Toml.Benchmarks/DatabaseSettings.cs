// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DatabaseSettings.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using CsToml;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// The database table of a <see cref="ServiceCatalog" />.
/// </summary>
[TomlSerializedObject]
public sealed partial class DatabaseSettings
{
    /// <summary>Gets or sets the server address.</summary>
    [TomlValueOnSerialized]
    public string Server { get; set; } = string.Empty;

    /// <summary>Gets or sets the ports the server listens on.</summary>
    [TomlValueOnSerialized]
    public int[] Ports { get; set; } = [];

    /// <summary>Gets or sets the connection limit.</summary>
    [TomlValueOnSerialized]
    public int ConnectionLimit { get; set; }

    /// <summary>Gets or sets a value indicating whether the database is enabled.</summary>
    [TomlValueOnSerialized]
    public bool Enabled { get; set; }
}
