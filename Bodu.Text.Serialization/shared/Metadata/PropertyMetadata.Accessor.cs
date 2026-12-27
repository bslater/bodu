// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.Accessor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
#if YAML || TOML
using System.Runtime.CompilerServices;
#endif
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
#if YAML || TOML

        /// <summary>Whether the member's converter is the library's converter of a string, a Boolean, a double or an integer of at most 64 bits, or of a nullable one of those value types, whose write is a single call of the writer, which the member then makes itself.</summary>
        private readonly bool _writesDirectly;
#endif

        /// <summary>
        /// Initializes a new instance of the <see cref="Accessor{TValue}" /> class.
        /// </summary>
        /// <param name="property">The member, whose converter handles its value.</param>
        public Accessor(PropertyMetadata property)
        {
            FormatConverter converter = property.Converter;
            _getter = MemberEmitter.CreateGetter<TValue>(property.Member);
            _converter = new TypedConverter<TValue>(converter);
#if YAML
            _writesScalar = converter.WritesScalar;
#endif
#if YAML || TOML
            _writesDirectly = WritesDirectly(converter);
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

            if (_writesDirectly)
            {
                WriteDirectly(writer, value);
                return true;
            }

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
            if (_writesDirectly)
                WriteDirectly(writer, value);
            else
                _converter.Write(writer, value, options);

            // A failure recorded while the value was written takes the member's name onto its path as the write
            // unwinds; the caller then stops the write.
            if (writer.WriteStack is { HasFailure: true } state)
                state.PrependPath(property.WireName);
#endif
#endif

            return true;
        }

#if YAML || TOML
        /// <summary>
        /// Determines whether a converter is the library's converter of <typeparamref name="TValue" /> whose write is a
        /// single call of the writer: of a string, a Boolean, a double or an integer of at most 64 bits, or of a
        /// nullable one of those value types, whose underlying converter is the library's.
        /// </summary>
        /// <param name="converter">The member's converter.</param>
        /// <returns>
        /// <see langword="true" /> when <see cref="WriteDirectly" /> writes every value as the converter would;
        /// otherwise <see langword="false" />.
        /// </returns>
        /// <remarks>
        /// Every converter of the caller's, and every converter of the library's that does more than call the writer
        /// once, is called as before.
        /// </remarks>
        private static bool WritesDirectly(FormatConverter converter)
        {
            Type type = typeof(TValue);
            if (Nullable.GetUnderlyingType(type) is { } underlying)
            {
                // The nullable converter writes a value that is not null through its underlying converter.
                return converter.GetType() == typeof(NullableConverter<>).MakeGenericType(underlying)
                    && converter is IUnderlyingConverter wrapper
                    && WritesDirectly(wrapper.UnderlyingConverter, underlying);
            }

            return WritesDirectly(converter, type);
        }

        /// <summary>
        /// Determines whether a converter is the library's converter of a type whose write is a single call of the
        /// writer: a string, a Boolean, a double or an integer of at most 64 bits.
        /// </summary>
        /// <param name="converter">The converter.</param>
        /// <param name="type">The type it converts.</param>
        /// <returns>
        /// <see langword="true" /> when the converter is exactly the library's converter of <paramref name="type" />,
        /// and that is one of those types; otherwise <see langword="false" />.
        /// </returns>
        private static bool WritesDirectly(FormatConverter converter, Type type)
        {
            Type converterType = converter.GetType();
            if (converterType == typeof(StringConverter))
                return type == typeof(string);

            if (converterType == typeof(BooleanConverter))
                return type == typeof(bool);

            if (converterType == typeof(DoubleConverter))
                return type == typeof(double);

            return converterType.IsGenericType
                && converterType.GetGenericTypeDefinition() == typeof(IntegerConverter<>)
                && converterType.GetGenericArguments()[0] == type
                && (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(uint)
                    || type == typeof(ushort) || type == typeof(byte) || type == typeof(sbyte));
        }

        /// <summary>
        /// Writes a value as the member's converter writes it through its typed write: nothing once a failure has been
        /// recorded, the null scalar for a value that is <see langword="null" /> (in YAML; the other formats omit such
        /// a member before its key), and otherwise the one call of the writer the converter makes.
        /// </summary>
        /// <param name="writer">The destination writer, with the member's key pending.</param>
        /// <param name="value">The member value.</param>
        /// <remarks>
        /// Only a member whose converter <see cref="WritesDirectly(FormatConverter)" /> accepts is written here, so
        /// <typeparamref name="TValue" /> is a string, a Boolean, a double or an integer of at most 64 bits, or a
        /// nullable one of those value types, and each test of it below is a constant once the method is compiled for a
        /// value type.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteDirectly(FormatWriter writer, TValue value)
        {
            if (writer.WriteStack is { HasFailure: true })
                return;

#if YAML
            if (value is null)
            {
                writer.WriteNull();
                return;
            }
#endif

            // Among reference types only a string is written here, and never a null one: YAML has written the null scalar
            // for it above, and the other formats omit a member whose value is null.
            if (!typeof(TValue).IsValueType)
                writer.WriteString(Unsafe.As<string>(value)!);
            else if (typeof(TValue) == typeof(bool))
                writer.WriteBoolean(Unsafe.As<TValue, bool>(ref value));
            else if (typeof(TValue) == typeof(bool?))
                writer.WriteBoolean(Unsafe.As<TValue, bool?>(ref value).GetValueOrDefault());
            else if (typeof(TValue) == typeof(double))
                WriteDouble(writer, Unsafe.As<TValue, double>(ref value));
            else if (typeof(TValue) == typeof(double?))
                WriteDouble(writer, Unsafe.As<TValue, double?>(ref value).GetValueOrDefault());
            else
                writer.WriteInteger(ToInt64(value));
        }

        /// <summary>
        /// Writes a floating-point value through the writer member the format's double converter calls.
        /// </summary>
        /// <param name="writer">The destination writer.</param>
        /// <param name="value">The value.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteDouble(FormatWriter writer, double value)
        {
#if YAML
            writer.WriteDouble(value);
#else
            writer.WriteFloat(value);
#endif
        }

        /// <summary>
        /// Widens an integer of at most 64 bits, or a nullable one that has a value, to a 64-bit integer.
        /// </summary>
        /// <param name="value">The value, of one of those types.</param>
        /// <returns>The value as a 64-bit integer.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static long ToInt64(TValue value)
        {
            if (typeof(TValue) == typeof(int))
                return Unsafe.As<TValue, int>(ref value);

            if (typeof(TValue) == typeof(int?))
                return Unsafe.As<TValue, int?>(ref value).GetValueOrDefault();

            if (typeof(TValue) == typeof(long))
                return Unsafe.As<TValue, long>(ref value);

            if (typeof(TValue) == typeof(long?))
                return Unsafe.As<TValue, long?>(ref value).GetValueOrDefault();

            if (typeof(TValue) == typeof(short))
                return Unsafe.As<TValue, short>(ref value);

            if (typeof(TValue) == typeof(short?))
                return Unsafe.As<TValue, short?>(ref value).GetValueOrDefault();

            if (typeof(TValue) == typeof(uint))
                return Unsafe.As<TValue, uint>(ref value);

            if (typeof(TValue) == typeof(uint?))
                return Unsafe.As<TValue, uint?>(ref value).GetValueOrDefault();

            if (typeof(TValue) == typeof(ushort))
                return Unsafe.As<TValue, ushort>(ref value);

            if (typeof(TValue) == typeof(ushort?))
                return Unsafe.As<TValue, ushort?>(ref value).GetValueOrDefault();

            if (typeof(TValue) == typeof(byte))
                return Unsafe.As<TValue, byte>(ref value);

            if (typeof(TValue) == typeof(byte?))
                return Unsafe.As<TValue, byte?>(ref value).GetValueOrDefault();

            if (typeof(TValue) == typeof(sbyte))
                return Unsafe.As<TValue, sbyte>(ref value);

            if (typeof(TValue) == typeof(sbyte?))
                return Unsafe.As<TValue, sbyte?>(ref value).GetValueOrDefault();

            // No other type is written as an integer here: WritesDirectly admits none.
            return 0;
        }
#endif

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
        internal static bool IsOmitted(PropertyMetadata property, TValue value, FormatOptions options)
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
