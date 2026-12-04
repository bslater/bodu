// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlTrimming.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml;

/// <summary>
/// Provides the diagnostic messages attached to the reflection-based serialization surface through
/// <see cref="System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute" /> and
/// <see cref="System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute" />, so consumers that trim or compile ahead
/// of time receive a clear warning at the call site.
/// </summary>
internal static class YamlTrimming
{
    /// <summary>The message describing why the serializer is incompatible with trimming: it reflects over the serialized types and their members, which a trimmer may remove.</summary>
    internal const string RequiresUnreferencedCodeMessage =
        "YAML serialization and deserialization reflect over the serialized types and their members, which trimming may remove. Ensure the required types and members are preserved.";

    /// <summary>The message describing why the serializer is incompatible with native AOT: it constructs converters for enumeration, integer, collection, dictionary, and nullable types at runtime, which requires dynamic code generation.</summary>
    internal const string RequiresDynamicCodeMessage =
        "YAML serialization and deserialization construct converters for enumeration, integer, collection, dictionary, and nullable types at runtime, which native AOT cannot do without runtime code generation.";

    /// <summary>The message describing why <see cref="Serialization.YamlStringEnumConverter" /> is incompatible with trimming and native AOT: it reads each enumeration's members, and creates the enumeration's converter, at run time.</summary>
    internal const string StringEnumConverterMessage =
        "YamlStringEnumConverter reads the members of each enumeration it converts, and creates that enumeration's converter, at run time, which trimming and native AOT cannot guarantee. Use YamlStringEnumConverter<TEnum> instead.";
}
