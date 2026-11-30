// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerOptions.RootConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Yaml.Serialization;

namespace Bodu.Text.Yaml;

// The converter for the type a document's root value is written or read as, resolved once for the type and then taken
// without a lookup while the serializer keeps writing or reading that type.
public sealed partial class YamlSerializerOptions
{
    /// <summary>The root converter taken last, with the type it was resolved for, or <see langword="null" /> before the first.</summary>
    private RootConverter? _lastRootConverter;

    /// <summary>The root converter of each type taken, created when one is first taken for a type other than the last.</summary>
    private ConcurrentDictionary<Type, RootConverter>? _rootConverters;

    /// <summary>
    /// Gets the converter for the type of a document's root value, as <see cref="GetConverter(Type)" /> resolves it.
    /// </summary>
    /// <param name="type">The type the root value is written or read as.</param>
    /// <returns>The converter for <paramref name="type" />.</returns>
    /// <exception cref="NotSupportedException">No converter handles the type.</exception>
    /// <exception cref="InvalidOperationException">
    /// A converter attribute or converter factory for the type is misconfigured.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <see cref="GetConverter(Type)" /> returns the converter it cached for a type once it has resolved one, so the
    /// converter it returned for a type is the one it returns every time after: the converter taken last is kept with
    /// its type and returned while the same type is asked for, without looking the type up. A type that cannot be
    /// resolved is looked up, and fails, every time, as it always has.
    /// </para>
    /// <para>
    /// The pair is held in one object, so a thread always reads a type with its own converter. Each type's pair is
    /// created once and kept, so a serializer that alternates between root types allocates nothing for them after their
    /// first use.
    /// </para>
    /// </remarks>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    internal YamlConverter GetRootConverter(Type type)
    {
        RootConverter? last = _lastRootConverter;
        if (last is not null && ReferenceEquals(last.Type, type))
            return last.Converter;

        return TakeRootConverter(type);
    }

    /// <summary>
    /// Takes the converter for a root type other than the last, resolving it on the type's first use, and keeps it as
    /// the last.
    /// </summary>
    /// <param name="type">The type the root value is written or read as.</param>
    /// <returns>The converter for <paramref name="type" />.</returns>
    /// <exception cref="NotSupportedException">No converter handles the type.</exception>
    /// <exception cref="InvalidOperationException">
    /// A converter attribute or converter factory for the type is misconfigured.
    /// </exception>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    private YamlConverter TakeRootConverter(Type type)
    {
        ConcurrentDictionary<Type, RootConverter>? converters = _rootConverters;
        if (converters is null)
        {
            converters = new ConcurrentDictionary<Type, RootConverter>();
            converters = Interlocked.CompareExchange(ref _rootConverters, converters, null) ?? converters;
        }

        if (!converters.TryGetValue(type, out RootConverter? root))
            root = converters.GetOrAdd(type, new RootConverter(type, GetConverter(type)));

        _lastRootConverter = root;
        return root.Converter;
    }

    /// <summary>
    /// Holds a type with the converter <see cref="GetConverter(Type)" /> resolved for it, so that both are read
    /// together.
    /// </summary>
    private sealed class RootConverter
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="RootConverter" /> class.
        /// </summary>
        /// <param name="type">The type the converter was resolved for.</param>
        /// <param name="converter">The converter resolved for <paramref name="type" />.</param>
        internal RootConverter(Type type, YamlConverter converter)
        {
            Type = type;
            Converter = converter;
        }

        /// <summary>
        /// Gets the type the converter was resolved for.
        /// </summary>
        /// <value>The type.</value>
        internal Type Type { get; }

        /// <summary>
        /// Gets the converter resolved for <see cref="Type" />.
        /// </summary>
        /// <value>The converter.</value>
        internal YamlConverter Converter { get; }
    }
}
