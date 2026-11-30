// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.Accessor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Serialization;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
using Bodu.Text.Toml.Serialization.Converters;
#elif YAML
using Bodu.Text.Yaml.Serialization.Converters;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Metadata;
#endif

internal sealed partial class PropertyMetadata
{
    /// <summary>
    /// Reads the member from an instance, and writes it, through a reader typed as the member's own type.
    /// </summary>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private abstract class Accessor
    {
        /// <summary>
        /// Reads the member value from the specified target, boxed when the member type is a value type.
        /// </summary>
        /// <param name="target">The object to read from.</param>
        /// <returns>The member value.</returns>
        internal abstract object? GetValue(object target);

        /// <summary>
        /// Writes the member of an instance as a key and its value, unless the format omits the value.
        /// </summary>
        /// <param name="property">The member.</param>
        /// <param name="writer">The destination writer, positioned inside the open keyed container.</param>
        /// <param name="owner">The instance being written, boxed when its type is a value type.</param>
        /// <param name="options">The serializer options.</param>
        /// <returns>
        /// <see langword="true" /> when the member was written; <see langword="false" /> when it was omitted.
        /// </returns>
        internal abstract bool WriteMember(PropertyMetadata property, FormatWriter writer, object owner, FormatOptions options);
    }

    /// <summary>
    /// Reads and writes a member of type <typeparamref name="TValue" /> without boxing a value-type value on the way to
    /// its converter.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class Accessor<TValue>
        : Accessor
    {
        /// <summary>The compiled member reader.</summary>
        private readonly Func<object, TValue> _getter;

        /// <summary>The member's converter, with its typed form.</summary>
        private readonly TypedConverter<TValue> _converter;
#if YAML

        /// <summary>Whether the member's converter writes every value as one scalar, which records no failure, so the member's path segment is never read.</summary>
        private readonly bool _writesScalar;
#endif

        /// <summary>
        /// Initializes a new instance of the <see cref="Accessor{TValue}" /> class.
        /// </summary>
        /// <param name="getter">The compiled member reader.</param>
        /// <param name="converter">The converter that handles the member value.</param>
        public Accessor(Func<object, TValue> getter, FormatConverter converter)
        {
            _getter = getter;
            _converter = new TypedConverter<TValue>(converter);
#if YAML
            _writesScalar = converter.WritesScalar;
#endif
        }

        /// <inheritdoc />
        internal override object? GetValue(object target) =>
            _getter(target);

        /// <inheritdoc />
        internal override bool WriteMember(PropertyMetadata property, FormatWriter writer, object owner, FormatOptions options)
        {
            TValue value = _getter(owner);
            if (IsOmitted(property, value, options))
                return false;

#if BENCODE
            // The key is copied from its encoding, made once, which is the bytes writing the wire name would encode.
            writer.WritePropertyName(property.EncodedKey);
            _converter.Write(writer, value, options);
#else
#if YAML
            // A key formatted once is copied; a wire name with no encoded form is written, and rejected, as it always was.
            if (property.EncodedKey is { } key)
                writer.WritePropertyName(key);
            else
                writer.WritePropertyName(property.WireName);

            // The path is read only when a failure is recorded, which a value written as one scalar never records, so
            // such a member's segment is neither pushed nor popped.
            if (_writesScalar)
            {
                _converter.Write(writer, value, options);
                return true;
            }

            FormatWriteStack? state = writer.WriteStack;
            state?.PushPath(property.WireName);
            _converter.Write(writer, value, options);

            // A recorded failure keeps the path it captured; the caller stops the write.
            if (state is not { HasFailure: true })
                state?.PopPath();
#else
            writer.WritePropertyName(property.WireName);
            _converter.Write(writer, value, options);

            // A failure recorded while the value was written takes the member's name onto its path as the write
            // unwinds; the caller then stops the write.
            if (writer.WriteStack is { HasFailure: true } state)
                state.PrependPath(property.WireName);
#endif
#endif

            return true;
        }

        /// <summary>
        /// Determines whether a member value is omitted from the output, applying the member's own ignore condition
        /// when present and otherwise the serializer-wide default.
        /// </summary>
        /// <param name="property">The member.</param>
        /// <param name="value">The member value.</param>
        /// <param name="options">The serializer options that supply the default ignore condition.</param>
        /// <returns><see langword="true" /> when the value is omitted; otherwise <see langword="false" />.</returns>
        /// <remarks>
        /// The effective condition is the member's <see cref="ConditionalIgnore" />, or else
        /// <see cref="FormatOptions.DefaultIgnoreCondition" />. Bencode and TOML have no null, so they always omit a
        /// <see langword="null" /> value, and omit any other value when the effective condition is
        /// <see cref="IgnoreCondition.WhenWritingDefault" /> and the value equals the member type's default. YAML
        /// writes a <see langword="null" /> value as its null scalar unless
        /// <see cref="IgnoreCondition.WhenWritingNull" /> or <see cref="IgnoreCondition.WhenWritingDefault" /> omits
        /// it, and the latter also omits a value equal to the member type's default.
        /// </remarks>
        private static bool IsOmitted(PropertyMetadata property, TValue value, FormatOptions options)
        {
#if YAML
            IgnoreCondition effective = property.ConditionalIgnore ?? options.DefaultIgnoreCondition;
            return effective switch
            {
                IgnoreCondition.WhenWritingNull => value is null,
                IgnoreCondition.WhenWritingDefault => value is null || Equals(value, property.DefaultTypeValue),
                _ => false,
            };
#else
            if (value is null)
                return true;

            IgnoreCondition effective = property.ConditionalIgnore ?? options.DefaultIgnoreCondition;
            return effective == IgnoreCondition.WhenWritingDefault && Equals(value, property.DefaultTypeValue);
#endif
        }
    }
}
