// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.Binder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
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
    /// Reads a member's value into a member buffer, and assigns it from there, through the member's converter and
    /// setter typed as the member's type.
    /// </summary>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private abstract class Binder
    {
        /// <summary>
        /// Gets the number of bytes the member's value takes when a member buffer holds it as its bytes.
        /// </summary>
        /// <value>The size of the member's type, or zero when a buffer holds the value as a reference.</value>
        internal abstract int RawLength { get; }

        /// <summary>
        /// Reads the member's value at the reader's position into a member buffer.
        /// </summary>
        /// <param name="property">The member.</param>
        /// <param name="reader">The reader, positioned on the value's first token.</param>
        /// <param name="options">The serializer options.</param>
        /// <param name="buffer">The buffer that holds the members of the object being read.</param>
        internal abstract void Read(PropertyMetadata property, ref FormatReader reader, FormatOptions options, MemberBuffer buffer);

        /// <summary>
        /// Assigns the member's value held in a member buffer through the member's setter.
        /// </summary>
        /// <param name="property">The member.</param>
        /// <param name="target">The object to assign on, boxed when its type is a value type.</param>
        /// <param name="buffer">The buffer that holds the member's value.</param>
        internal abstract void Assign(PropertyMetadata property, object target, MemberBuffer buffer);

        /// <summary>
        /// Gets the member's value held in a member buffer, typed as <see cref="object" />.
        /// </summary>
        /// <param name="property">The member.</param>
        /// <param name="buffer">The buffer that holds the member's value.</param>
        /// <returns>The value, boxed when it is of a value type, or <see langword="null" />.</returns>
        internal abstract object? GetBufferedValue(PropertyMetadata property, MemberBuffer buffer);

        /// <summary>
        /// Assigns a value typed as <see cref="object" /> through the member's setter.
        /// </summary>
        /// <param name="target">The object to assign on, boxed when its type is a value type.</param>
        /// <param name="value">The value to assign.</param>
        /// <remarks>
        /// A <see langword="null" /> value assigns the member type's default when the member is a value type, matching
        /// the documented coercion of <see cref="PropertyInfo.SetValue(object, object)" />; any other value is cast or
        /// unboxed to the member type, which throws <see cref="InvalidCastException" /> for a value of another type.
        /// </remarks>
        internal abstract void SetValue(object target, object? value);
    }

    /// <summary>
    /// Holds a value of a type with no references as its bytes in a member buffer, reading it through the member's
    /// typed converter and assigning it through the member's typed setter.
    /// </summary>
    /// <typeparam name="TValue">The member type, which holds no references.</typeparam>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class RawBinder<TValue>
        : Binder
    {
        /// <summary>The member's converter, which has a typed form.</summary>
        private readonly TypedConverter<TValue> _converter;

        /// <summary>The compiled member writer, or <see langword="null" /> when the member cannot be assigned.</summary>
        private readonly Action<object, TValue>? _setter;

        /// <summary>
        /// Initializes a new instance of the <see cref="RawBinder{TValue}" /> class.
        /// </summary>
        /// <param name="converter">The member's converter, which has a typed form.</param>
        /// <param name="setter">The compiled member writer, or <see langword="null" />.</param>
        public RawBinder(TypedConverter<TValue> converter, Action<object, TValue>? setter)
        {
            _converter = converter;
            _setter = setter;
        }

        /// <inheritdoc />
        internal override int RawLength => Unsafe.SizeOf<TValue>();

        /// <inheritdoc />
        internal override void Read(PropertyMetadata property, ref FormatReader reader, FormatOptions options, MemberBuffer buffer) =>
            buffer.SetRaw(property.RawOffset, _converter.Read(ref reader, options));

        /// <inheritdoc />
        internal override void Assign(PropertyMetadata property, object target, MemberBuffer buffer) =>
            _setter!(target, buffer.GetRaw<TValue>(property.RawOffset));

        /// <inheritdoc />
        internal override object? GetBufferedValue(PropertyMetadata property, MemberBuffer buffer) =>
            buffer.GetRaw<TValue>(property.RawOffset);

        /// <inheritdoc />
        internal override void SetValue(object target, object? value) =>
            _setter!(target, value is null ? default! : (TValue)value);
    }

    /// <summary>
    /// Holds a member's value as a reference in a member buffer: a value of a reference type, a value-type value boxed,
    /// or the <see cref="ObjectPopulation" /> a member under <see cref="ObjectCreationHandling.Populate" /> was read
    /// into.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class ReferenceBinder<TValue>
        : Binder
    {
        /// <summary>The member's converter, with its typed form when it has one.</summary>
        private readonly TypedConverter<TValue> _converter;

        /// <summary>The compiled member writer, or <see langword="null" /> when the member cannot be assigned.</summary>
        private readonly Action<object, TValue>? _setter;

        /// <summary>
        /// Initializes a new instance of the <see cref="ReferenceBinder{TValue}" /> class.
        /// </summary>
        /// <param name="converter">The member's converter, with its typed form when it has one.</param>
        /// <param name="setter">The compiled member writer, or <see langword="null" />.</param>
        public ReferenceBinder(TypedConverter<TValue> converter, Action<object, TValue>? setter)
        {
            _converter = converter;
            _setter = setter;
        }

        /// <inheritdoc />
        internal override int RawLength => 0;

        /// <inheritdoc />
        /// <remarks>
        /// A converter with no typed form is read through <see cref="FormatConverter.ReadAsObject" /> and its result
        /// held uncast, so that a result of another type fails only when it is assigned, as it always did.
        /// </remarks>
        internal override void Read(PropertyMetadata property, ref FormatReader reader, FormatOptions options, MemberBuffer buffer) =>
            buffer.SetReference(
                property.SlotIndex,
                _converter.IsTyped ? _converter.Read(ref reader, options) : _converter.Converter.ReadAsObject(ref reader, typeof(TValue), options));

        /// <inheritdoc />
        internal override void Assign(PropertyMetadata property, object target, MemberBuffer buffer) =>
            SetValue(target, buffer.GetReference(property.SlotIndex));

        /// <inheritdoc />
        internal override object? GetBufferedValue(PropertyMetadata property, MemberBuffer buffer) =>
            buffer.GetReference(property.SlotIndex);

        /// <inheritdoc />
        internal override void SetValue(object target, object? value) =>
            _setter!(target, value is null ? default! : (TValue)value);
    }
}
