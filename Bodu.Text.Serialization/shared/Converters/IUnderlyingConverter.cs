// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IUnderlyingConverter.cs" company="Bodu Pty. Ltd.">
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
/// Implemented by a converter that reads and writes every value through another converter, such as the converter of a
/// nullable value type, which reads a present value through the converter of its underlying type.
/// </summary>
/// <remarks>
/// The serializer asks for the converter underneath to learn what reading a value can do: a value is read only by the
/// converter underneath, so it can do whatever that converter can, and nothing more.
/// </remarks>
internal interface IUnderlyingConverter
{
    /// <summary>
    /// Gets the converter through which every value is read and written.
    /// </summary>
    /// <value>The converter underneath.</value>
    FormatConverter UnderlyingConverter { get; }
}
