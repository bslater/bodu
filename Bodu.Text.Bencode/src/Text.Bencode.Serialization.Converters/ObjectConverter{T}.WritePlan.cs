// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.WritePlan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Bencode.Serialization.Metadata;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

internal sealed partial class ObjectConverter<T>
{
    /// <summary>The write plan built for the options this converter last wrote with, or <see langword="null" /> before its first write.</summary>
    private WritePlan? _writePlan;

    /// <summary>
    /// Determines whether an instance written with the options outside a speculative write begins one: the type's plan
    /// is built for them, writes in key order, and few of its speculative writes have been abandoned.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    /// <returns><see langword="true" /> when an instance would be written speculatively.</returns>
    internal bool WritesSpeculatively(BencodeSerializerOptions options) =>
        _writePlan is { } plan && ReferenceEquals(plan.Options, options) && plan.ShouldSpeculate;

    /// <summary>
    /// Gets the write plan for the options, building it on the type's first write with them.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    /// <returns>The write plan.</returns>
    /// <remarks>
    /// The options resolve one converter per type, and this converter is the one they resolved for
    /// <typeparamref name="T" />, so the plan is built once; a converter called with other options builds one for them
    /// in its place. The plan is immutable but for its count of abandoned speculative writes, so concurrent writes
    /// share it, and a plan built twice by a race is built the same.
    /// </remarks>
    private WritePlan GetWritePlan(BencodeSerializerOptions options)
    {
        WritePlan? plan = _writePlan;
        if (plan is null || !ReferenceEquals(plan.Options, options))
            _writePlan = plan = new WritePlan(options, options.GetTypeMetadata(typeof(T)));

        return plan;
    }

    /// <summary>
    /// Describes how instances of <typeparamref name="T" /> are written with a given options instance: the type's
    /// metadata, its members in canonical key order, and whether the order they are written in can change without the
    /// change showing.
    /// </summary>
    [RequiresUnreferencedCode(BencodeTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(BencodeTrimming.RequiresDynamicCodeMessage)]
    private sealed class WritePlan
    {
        /// <summary>The number of speculative writes of the type that may be abandoned, though the value then wrote, before the type stops writing speculatively: values whose runtime shape keeps abandoning them gain nothing from it.</summary>
        private const int MaxAbandonedSpeculations = 4;

        /// <summary>The number of speculative writes of the type abandoned so far.</summary>
        private int _abandonedSpeculations;

        /// <summary>
        /// Initializes a new instance of the <see cref="WritePlan" /> class.
        /// </summary>
        /// <param name="options">The serializer options the plan is built for.</param>
        /// <param name="metadata">The type's metadata under those options.</param>
        internal WritePlan(BencodeSerializerOptions options, TypeMetadata metadata)
        {
            Options = options;
            Metadata = metadata;

            ReadOnlySpan<PropertyMetadata> properties = metadata.Properties;
            bool safe = metadata.ExtensionData is null;
            foreach (PropertyMetadata property in properties)
                safe &= SpeculativeWrite.IsWrittenWithoutCallerCode(property, options);

            IsSpeculationSafe = safe;

            PropertyMetadata[] keyOrder = properties.ToArray();
            keyOrder.AsSpan().Sort(static (left, right) => left.EncodedKey.Content.SequenceCompareTo(right.EncodedKey.Content));

            // Two members whose names encode to the same bytes - names that differ only in their unpaired surrogates -
            // are a repeated key, which only the dictionary sorted on close reports as it always has.
            bool distinct = true;
            for (int i = 1; i < keyOrder.Length; i++)
                distinct &= !keyOrder[i - 1].EncodedKey.Content.SequenceEqual(keyOrder[i].EncodedKey.Content);

            KeyOrder = keyOrder;
            WritesInKeyOrder = safe && distinct;
        }

        /// <summary>
        /// Gets the options the plan is built for.
        /// </summary>
        /// <value>The serializer options.</value>
        internal BencodeSerializerOptions Options { get; }

        /// <summary>
        /// Gets the type's metadata under the plan's options.
        /// </summary>
        /// <value>The type metadata.</value>
        internal TypeMetadata Metadata { get; }

        /// <summary>
        /// Gets the type's members in ascending bytewise order of their encoded keys.
        /// </summary>
        /// <value>The members in canonical key order.</value>
        internal PropertyMetadata[] KeyOrder { get; }

        /// <summary>
        /// Gets a value indicating whether an instance's members are written without code of the caller's running: each
        /// read without it, through a converter that runs none and fails only through the write state, and the type has
        /// no extension data. Only such an instance may be written inside a speculative write.
        /// </summary>
        /// <value><see langword="true" /> when instances may be written speculatively.</value>
        internal bool IsSpeculationSafe { get; }

        /// <summary>
        /// Gets a value indicating whether instances are written with their members in canonical key order: they may be
        /// written speculatively, and no two members share a key.
        /// </summary>
        /// <value><see langword="true" /> when instances are written in key order.</value>
        internal bool WritesInKeyOrder { get; }

        /// <summary>
        /// Gets a value indicating whether an instance written outside a speculative write begins one.
        /// </summary>
        /// <value>
        /// <see langword="true" /> when instances are written in key order and few of the speculative writes of the
        /// type have been abandoned.
        /// </value>
        internal bool ShouldSpeculate => WritesInKeyOrder && Volatile.Read(ref _abandonedSpeculations) < MaxAbandonedSpeculations;

        /// <summary>
        /// Counts a speculative write of the type that was abandoned, after which the value is written in declaration
        /// order; past a few, the type stops writing speculatively. The count affects only which of two equivalent ways
        /// a value is written.
        /// </summary>
        internal void RecordAbandonedSpeculation() =>
            Interlocked.Increment(ref _abandonedSpeculations);
    }
}
