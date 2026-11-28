// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SerializerDefaults.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
namespace Bodu.Text.Bencode;
#elif TOML
namespace Bodu.Text.Toml;
#elif YAML
namespace Bodu.Text.Yaml;
#endif

/// <summary>
/// Specifies a base set of defaults applied when a <see cref="FormatOptions" /> instance is created for a particular
/// usage scenario.
/// </summary>
#if BENCODE
public enum BencodeSerializerDefaults
#elif TOML
public enum TomlSerializerDefaults
#elif YAML
public enum YamlSerializerDefaults
#endif
{
    /// <summary>
    /// Applies general-purpose defaults: member names are used unchanged and property-name matching is performed with
    /// the default case sensitivity.
    /// </summary>
    General,

    /// <summary>
    /// Applies defaults suited to web scenarios: camel-case property naming and case-insensitive property-name
    /// matching.
    /// </summary>
    Web,
}
