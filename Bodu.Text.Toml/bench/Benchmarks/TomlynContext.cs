// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlynContext.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Benchmarks;
using Tomlyn.Serialization;

namespace Bodu.Benchmarks;

/// <summary>
/// The source-generated metadata Tomlyn's reflection-free path uses.
/// </summary>
/// <remarks>
/// It lives outside <c>Bodu.Text.Toml</c> because the code Tomlyn generates names <c>TomlSerializerOptions</c> without
/// its namespace, which inside <c>Bodu.Text.Toml</c> means Bodu's type.
/// </remarks>
[TomlSerializable(typeof(ServiceCatalog))]
internal sealed partial class TomlynContext : TomlSerializerContext
{
}
