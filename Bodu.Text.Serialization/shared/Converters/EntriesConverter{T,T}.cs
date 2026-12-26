// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EntriesConverter{T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Writes a collection or a dictionary that no converter can create as its elements or entries, and refuses to read
/// one.
/// </summary>
/// <typeparam name="T">The collection type, which may be a value type.</typeparam>
/// <typeparam name="TEntries">The interface through which it enumerates its elements or entries.</typeparam>
/// <remarks>
/// <para>
/// A type that enumerates and has no member the serializer could set, such as
/// <see cref="System.Collections.Concurrent.BlockingCollection{T}" />, would be written as an object of its incidental
/// properties, such as its count, and its elements lost.
/// </para>
/// <para>
/// The converter of the elements or entries is resolved when a value is written, not when this converter is created,
/// since a type that enumerates values of its own type would otherwise need its own converter to create it.
/// </para>
/// </remarks>
internal sealed class EntriesConverter<T, TEntries>
    : SharedConverter<T>, IEntriesConverter
    where T : TEntries
    where TEntries : class
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EntriesConverter{T, TEntries}" /> class.
    /// </summary>
    /// <param name="writesDictionary">
    /// Whether <typeparamref name="TEntries" /> is a dictionary interface with a key type the format writes.
    /// </param>
    public EntriesConverter(bool writesDictionary)
    {
        WritesDictionary = writesDictionary;
    }

    /// <inheritdoc />
    public bool WritesDictionary { get; }

    /// <inheritdoc />
    /// <exception cref="FormatSerializationException">
    /// The reader is on a value, which the type cannot be created to hold.
    /// </exception>
    public override T Read(ref FormatReader reader, Type typeToConvert, FormatOptions options)
    {
#if YAML
        if (reader.TokenType == YamlTokenType.Null)
            return default!;

        throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlTypeNotInstantiable, typeof(T)));
#else
        throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_NotSupported_Deserialize, typeof(T)));
#endif
    }

    /// <inheritdoc />
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Only the options' converter pipeline, which requires unreferenced code itself, creates this converter.")]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Only the options' converter pipeline, which requires dynamic code itself, creates this converter.")]
    public override void Write(FormatWriter writer, T value, FormatOptions options)
    {
        ThrowHelper.ThrowIfNull(value);

        options.GetConverter(typeof(TEntries)).WriteAsObject(writer, value, options);
    }
}
