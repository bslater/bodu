// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverter{T}.FlatRead.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization.Metadata;

namespace Bodu.Text.Toml.Serialization.Converters;

// The flat read: a document of key/value pairs is read into a T straight from the lexer, without building the row
// store, when every member of T is read by a built-in scalar converter. It reads only documents whose validity it can
// establish as it goes, runs no code but the lexer's and the built-in converters' until the whole document has been
// read, and declines everything else, leaving the document to the row store, which reads it as before.
internal sealed partial class ObjectConverter<T>
{
    /// <summary>The most keys no member matches that a flat read remembers, to refuse one repeated; a document with more is read through the row store.</summary>
    private const int MaxFlatReadUnmappedKeys = 8;

    /// <summary>The flat-read plan of the converter of <typeparamref name="T" /> under the options a deserialization last used, so that a deserialization finds it without looking the converter up; <see langword="null" /> until one is found.</summary>
    private static FlatRead? s_flatRead;

    /// <summary>The store of the one scalar row through which a flat read on the current thread reads each value; <see langword="null" /> until the thread's first flat read of a <typeparamref name="T" />.</summary>
    [ThreadStatic]
    private static TomlReaderRow[]? s_scalar;

    /// <summary>The flat-read plan of this converter under the options it last read with, or <see langword="null" /> before it was made.</summary>
    private FlatRead? _flatRead;

    /// <summary>
    /// Attempts to read a document of key/value pairs into a new <typeparamref name="T" /> straight from the lexer,
    /// without building the document's row store.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML bytes.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value read.</param>
    /// <returns>
    /// <see langword="true" /> when the document was read; <see langword="false" />, having run no code but the lexer's
    /// and the built-in converters', when the caller must read it through the row store.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A flat read applies once a deserialization of <typeparamref name="T" /> with the same options has resolved its
    /// converter, which must be this one, and its metadata, every member of which must be read by a built-in scalar
    /// converter, with no extension-data member. Looking the plan up reads caches alone, so it runs no factory, naming
    /// policy or attribute code.
    /// </para>
    /// <para>
    /// The members are read into a member buffer exactly as <c>ReadMembers</c> reads them from the row store - matched
    /// by the same lookups in the same order, each value converted by the member's own converter from a row the builder
    /// would make for it - and the read declines at once on anything it cannot establish as valid and bound as the row
    /// store would bind it: a header, a dotted key, a key spelled with escapes, an array or inline table, a member read
    /// twice, a repeated key no member matches, a lexical error, a value its converter refuses, or a missing required
    /// member. The document is then known to be valid, so the instance is constructed and bound - the first code of the
    /// caller's to run - as <c>Read</c> binds it.
    /// </para>
    /// <para>
    /// A plan whose reads keep being declined is tried less often, so a type that receives documents the flat read
    /// cannot read loses little to it; this affects only how often the row store is used, never what is read.
    /// </para>
    /// </remarks>
    internal static bool TryDeserializeFlat(ReadOnlySpan<byte> utf8Toml, TomlSerializerOptions options, [MaybeNullWhen(false)] out T value)
    {
        FlatRead? plan = Volatile.Read(ref s_flatRead);
        if (plan is null || !ReferenceEquals(plan.Options, options))
        {
            plan = FindFlatRead(options);
            if (plan is null)
            {
                value = default;
                return false;
            }

            Volatile.Write(ref s_flatRead, plan);
        }

        if (plan.Metadata is not { } metadata || !plan.ShouldTry())
        {
            value = default;
            return false;
        }

        MemberBuffer buffer = MemberBuffer.Rent(metadata);
        try
        {
            if (!TryReadFlatMembers(utf8Toml, options, metadata, buffer))
            {
                plan.RecordDeclined();
                value = default;
                return false;
            }

            plan.RecordRead();

            // The whole document has been read and found valid, so the caller's code runs now, in the order Read runs
            // it.
            object instance = ObjectBinder.Construct(metadata, buffer);
            Bind(metadata, buffer, null, instance, options);
            value = (T)instance;
            return true;
        }
        finally
        {
            MemberBuffer.Return(buffer);
        }
    }

    /// <summary>
    /// Finds the flat-read plan of the converter the options have resolved for <typeparamref name="T" />.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// The plan, which reads nothing when the converter is not this type's object converter or a member is not read by
    /// a built-in scalar converter; or <see langword="null" /> when the options have not yet read a
    /// <typeparamref name="T" />, so that no plan can be made without resolving something.
    /// </returns>
    private static FlatRead? FindFlatRead(TomlSerializerOptions options)
    {
        if (!options.IsReadOnly || !options.TryGetResolvedConverter(typeof(T), out TomlConverter? converter))
            return null;

        if (converter is not ObjectConverter<T> objectConverter)
            return new FlatRead(options, metadata: null);

        ReadMetadata? read = Volatile.Read(ref objectConverter._readMetadata);
        if (read is null || !ReferenceEquals(read.Options, options))
            return null;

        FlatRead? plan = Volatile.Read(ref objectConverter._flatRead);
        if (plan is null || !ReferenceEquals(plan.Options, options))
        {
            plan = new FlatRead(options, ReadsOnlyScalars(read.Metadata) ? read.Metadata : null);
            Volatile.Write(ref objectConverter._flatRead, plan);
        }

        return plan;
    }

    /// <summary>
    /// Determines whether every member of a type is read by a built-in scalar converter, and the type can be
    /// constructed and has no extension-data member, so that a flat read can read it.
    /// </summary>
    /// <param name="metadata">The type's metadata.</param>
    /// <returns>
    /// <see langword="true" /> when a flat read can read the type; otherwise <see langword="false" />.
    /// </returns>
    private static bool ReadsOnlyScalars(TypeMetadata metadata)
    {
        if (!metadata.CanConstruct || metadata.ExtensionData is not null)
            return false;

        foreach (PropertyMetadata property in metadata.Properties)
        {
            if (!IsScalarConverter(property.Converter))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Determines whether a converter is a built-in converter that reads one scalar token through the reader's current
    /// row and the source alone, running no other code.
    /// </summary>
    /// <param name="converter">The converter.</param>
    /// <returns>
    /// <see langword="true" /> when the converter is such a converter; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The converters are matched by their exact sealed types, so no converter derived from one matches, and a
    /// converter that reads through another, such as the converter of a nullable value type, matches when the one
    /// underneath does.
    /// </remarks>
    private static bool IsScalarConverter(TomlConverter converter)
    {
        while (converter is IUnderlyingConverter wrapper)
            converter = wrapper.UnderlyingConverter;

        if (converter is StringConverter or BooleanConverter or CharConverter or GuidConverter or UriConverter or VersionConverter
            or TimeSpanConverter or DoubleConverter or SingleConverter or HalfConverter or DecimalConverter or DateTimeOffsetConverter
            or DateTimeConverter or DateOnlyConverter or TimeOnlyConverter)
        {
            return true;
        }

        Type type = converter.GetType();
        if (!type.IsGenericType)
            return false;

        Type definition = type.GetGenericTypeDefinition();
        return definition == typeof(IntegerConverter<>) || definition == typeof(EnumConverter<>);
    }

    /// <summary>
    /// Reads the members of a document of key/value pairs into a member buffer straight from the lexer, declining on
    /// anything it cannot establish as valid and bound as the row store would bind it.
    /// </summary>
    /// <param name="source">The UTF-8 TOML bytes.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="metadata">
    /// The metadata of <typeparamref name="T" />, every member of which a scalar converter reads.
    /// </param>
    /// <param name="buffer">The buffer that receives each member's value, and records that it was read.</param>
    /// <returns>
    /// <see langword="true" /> when the whole document was read, and is valid; <see langword="false" /> when the caller
    /// must read it through the row store.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A document that holds only comments and pairs of a key of one segment, without escapes, and a scalar value is
    /// valid exactly when it lexes and its keys are distinct; the builder would raise no other error for it. A member
    /// key is distinct when its member was not read before, which a repeated key, or a second key that the member's
    /// name matches, both fail; a key no member matches is distinct when no earlier such key has its bytes. The lexer
    /// is configured as the builder configures it, and every lexical error declines, so the row store reports it.
    /// </para>
    /// <para>
    /// Each value is read by the member's converter through a reader positioned on the row
    /// <see cref="TomlDocumentBuilder.CreateScalarRow" /> makes for it, which is the row the store would hold, and a
    /// value it refuses declines. No other code runs, so any exception declines too: the read leaves nothing but values
    /// in a buffer the caller returns, and the row store reads the document again from the start.
    /// </para>
    /// </remarks>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The read runs only the lexer and built-in converters, and any failure, of whatever type, declines it, so that the row store reads the document and reports what it reports.")]
    private static bool TryReadFlatMembers(ReadOnlySpan<byte> source, TomlSerializerOptions options, TypeMetadata metadata, MemberBuffer buffer)
    {
        TomlReaderRow[] scalar = s_scalar ??= new TomlReaderRow[1];
        int maxDepth = options.MaxDepth <= 0 ? TomlLimits.AbsoluteMaxDepth : Math.Min(options.MaxDepth, TomlLimits.AbsoluteMaxDepth);
        bool disallowUnmapped = (metadata.UnmappedMemberHandling ?? options.UnmappedMemberHandling) == UnmappedMemberHandling.Disallow;
        Span<int> unmapped = stackalloc int[MaxFlatReadUnmappedKeys * 2];
        int unmappedCount = 0;
        int cursor = 0;
        try
        {
            var lexer = new Utf8TomlReader(source, new TomlReaderOptions { SpecVersion = options.SpecVersion, MaxDepth = maxDepth });
            var reader = new TomlDocumentReader(scalar, source);
            while (lexer.Read())
            {
                if (lexer.TokenType == TomlTokenType.Comment)
                    continue;

                if (lexer.TokenType != TomlTokenType.Key || !lexer.IsFinalKeySegment || lexer.HasEscapes)
                    return false;

                // A key is matched as ReadMembers matches a key without escapes: on its bytes against the member expected
                // next, and otherwise by its decoded name.
                ReadOnlySpan<byte> key = lexer.ValueSpan;
                int keyStart = lexer.ValueStart;
                if (!metadata.TryGetProperty(key, ref cursor, out PropertyMetadata? property))
                    _ = metadata.TryGetProperty(lexer.GetString(), ref cursor, out property);

                if (!lexer.Read() || lexer.TokenType is TomlTokenType.StartArray or TomlTokenType.StartInlineTable)
                    return false;

                if (property is null)
                {
                    if (disallowUnmapped || unmappedCount == MaxFlatReadUnmappedKeys)
                        return false;

                    for (int i = 0; i < unmappedCount; i++)
                    {
                        if (source.Slice(unmapped[2 * i], unmapped[(2 * i) + 1]).SequenceEqual(key))
                            return false;
                    }

                    unmapped[2 * unmappedCount] = keyStart;
                    unmapped[(2 * unmappedCount) + 1] = key.Length;
                    unmappedCount++;
                    continue;
                }

                if (buffer.IsPresent(property.SlotIndex))
                    return false;

                TomlDocumentBuilder.CreateScalarRow(ref lexer, out scalar[0]);
                reader.PositionOnScalar();
                property.ReadValue(ref reader, options, buffer);
                buffer.SetPresent(property.SlotIndex);
            }
        }
        catch (Exception)
        {
            return false;
        }

        foreach (PropertyMetadata property in metadata.RequiredProperties)
        {
            if (!buffer.IsPresent(property.SlotIndex))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Holds whether a flat read can read a <typeparamref name="T" /> under one options instance, and how often its
    /// reads have lately been declined.
    /// </summary>
    [RequiresUnreferencedCode(TomlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(TomlTrimming.RequiresDynamicCodeMessage)]
    private sealed class FlatRead
    {
        /// <summary>The score at and above which a flat read is not tried, which sixteen declines in a row reach.</summary>
        private const int SkipThreshold = 256;

        /// <summary>The amount a declined read adds to the score.</summary>
        private const int DeclinePenalty = 16;

        /// <summary>A score of the reads lately declined: raised by each decline, and lowered by each read and each call not tried, so that a plan whose reads keep being declined is tried about once in every seventeen calls. Threads update it without synchronization, since it decides only whether a read is tried.</summary>
        private int _score;

        /// <summary>
        /// Initializes a new instance of the <see cref="FlatRead" /> class.
        /// </summary>
        /// <param name="options">The options the plan was made for.</param>
        /// <param name="metadata">
        /// The metadata of <typeparamref name="T" /> under <paramref name="options" />, or <see langword="null" /> when
        /// a flat read cannot read the type.
        /// </param>
        internal FlatRead(TomlSerializerOptions options, TypeMetadata? metadata)
        {
            Options = options;
            Metadata = metadata;
        }

        /// <summary>
        /// Gets the options the plan was made for.
        /// </summary>
        /// <value>The options.</value>
        internal TomlSerializerOptions Options { get; }

        /// <summary>
        /// Gets the metadata of <typeparamref name="T" /> a flat read reads with.
        /// </summary>
        /// <value>The metadata, or <see langword="null" /> when a flat read cannot read the type.</value>
        internal TypeMetadata? Metadata { get; }

        /// <summary>
        /// Determines whether to try a flat read, lowering the score when it is not tried.
        /// </summary>
        /// <returns><see langword="true" /> when the read is to be tried; otherwise <see langword="false" />.</returns>
        internal bool ShouldTry()
        {
            int score = _score;
            if (score < SkipThreshold)
                return true;

            _score = score - 1;
            return false;
        }

        /// <summary>
        /// Records that a flat read read its document.
        /// </summary>
        internal void RecordRead()
        {
            int score = _score;
            if (score > 0)
                _score = score - 1;
        }

        /// <summary>
        /// Records that a flat read was declined.
        /// </summary>
        internal void RecordDeclined() =>
            _score = Math.Min(_score + DeclinePenalty, SkipThreshold + DeclinePenalty);
    }
}
