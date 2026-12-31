// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DeferredConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Stands for the converter of a type inside a collection of its own type, whose converter is still being created, and
/// reads and writes through the converter the options resolve once a value needs it.
/// </summary>
/// <typeparam name="T">The type of the elements, or of the values of a dictionary.</typeparam>
/// <remarks>
/// Only a type that holds collections of its own type, directly or through others, is given one, by the options'
/// <c>GetElementConverter</c>. It is never what the options return for a type.
/// </remarks>
internal sealed class DeferredConverter<T>
    : SharedConverter<T>, IUnderlyingConverter
{
    /// <summary>The options that resolve the converter.</summary>
    private readonly FormatOptions _options;

    /// <summary>The converter resolved, or <see langword="null" /> before the first value; threads that resolve it at once store the same one.</summary>
    private FormatConverter? _converter;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeferredConverter{T}" /> class.
    /// </summary>
    /// <param name="options">The options that resolve the converter.</param>
    public DeferredConverter(FormatOptions options)
    {
        _options = options;
    }

    /// <inheritdoc />
    public FormatConverter UnderlyingConverter
    {
        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Only the options' converter pipeline, which requires unreferenced code itself, creates this converter.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Only the options' converter pipeline, which requires dynamic code itself, creates this converter.")]
        get => _converter ??= _options.GetConverter(typeof(T));
    }

    /// <inheritdoc />
    public override T Read(ref FormatReader reader, Type typeToConvert, FormatOptions options) =>
        new TypedConverter<T>(UnderlyingConverter).Read(ref reader, options);

    /// <inheritdoc />
    public override void Write(FormatWriter writer, T value, FormatOptions options) =>
        new TypedConverter<T>(UnderlyingConverter).Write(writer, value, options);
}
