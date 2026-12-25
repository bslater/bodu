// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.Binding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;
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

// The reading half of the member: it reads the member's value into a MemberBuffer as the member's own type, and
// assigns it from there, so a value-type value is neither boxed on its way from the converter nor unboxed on its way to
// the setter.
internal sealed partial class PropertyMetadata
{
    /// <summary>The method that creates the binder of a member of a given type, closed over the member's type by <see cref="CreateBinder" />.</summary>
    private static readonly MethodInfo s_createTypedBinder =
        typeof(PropertyMetadata).GetMethod(nameof(CreateTypedBinder), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>The method that finds the failure of casting a value to a given type, closed over the type by <see cref="FindConversionFailure" />.</summary>
    private static readonly MethodInfo s_findCastFailure =
        typeof(PropertyMetadata).GetMethod(nameof(FindCastFailure), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Reads the member's value into a member buffer and assigns it from there, typed as the member's type.</summary>
    private readonly Binder _binder;

    /// <summary>
    /// Gets the number of bytes the member's value takes in a <see cref="MemberBuffer" /> that holds it as its bytes.
    /// </summary>
    /// <value>
    /// The size of the member's type when a buffer holds its value as its bytes; zero when a buffer holds the value as
    /// a reference.
    /// </value>
    /// <remarks>
    /// A value is held as its bytes when the member's converter reads the member's type without boxing, the type holds
    /// no references, and the converter does not read objects into an <see cref="ObjectPopulation" />, which is held as
    /// a reference in the member's slot instead.
    /// </remarks>
    internal int RawLength => _binder.RawLength;

    /// <summary>
    /// Gets or sets the offset of the member's value in the bytes of a <see cref="MemberBuffer" />, assigned by
    /// <see cref="TypeMetadata" />.
    /// </summary>
    /// <value>The raw offset, or <c>-1</c> when a buffer holds the member's value as a reference.</value>
    internal int RawOffset { get; set; } = -1;

    /// <summary>
    /// Finds the failure of converting a value typed as <see cref="object" /> to a type as a construction plan converts
    /// it, without converting it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="type">The type to convert to.</param>
    /// <returns>
    /// The <see cref="InvalidCastException" /> the conversion throws, or <see langword="null" /> when the value
    /// converts.
    /// </returns>
    /// <remarks>
    /// A <see langword="null" /> value always converts, to the type's default when the type is a value type. Any other
    /// value converts when it is an instance of the type; otherwise the cast is tried, through a method closed over the
    /// type, since it also takes a value the type test refuses, such as an enumeration's value of its underlying type.
    /// The method is reached only once a value has failed to convert to another type, so its reflection does not cost a
    /// value that converts as it is read.
    /// </remarks>
    internal static InvalidCastException? FindConversionFailure(object? value, Type type) =>
        value is null || type.IsInstanceOfType(value)
            ? null
            : (InvalidCastException?)s_findCastFailure.MakeGenericMethod(type).Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [value], culture: null);

    /// <summary>
    /// Finds the failure of passing on a value of another type than the member's, which the member's converter, having
    /// no typed form, returned, and which cannot be cast to the member's type.
    /// </summary>
    /// <param name="value">The value read, which is not <see langword="null" />.</param>
    /// <param name="castFailure">The failure of casting the value to the member's type.</param>
    /// <param name="options">
    /// The serializer options, whose object-creation handling applies when neither the member nor its type sets one.
    /// </param>
    /// <param name="type">
    /// When this method returns <see langword="true" />, the type the value cannot be converted to; otherwise
    /// <see langword="null" />.
    /// </param>
    /// <param name="failure">
    /// When this method returns <see langword="true" />, the failure of the conversion; otherwise
    /// <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the value cannot be converted to the type it is passed to; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The value goes where the type's <see cref="TypeMetadata.AssignmentPlan" /> sends it. A member bound to a
    /// parameter of its type's parameterized constructor passes it to that parameter, whose type may take what the
    /// member's type does not. Any other member passes it to its setter, unless its effective object-creation handling
    /// is <see cref="ObjectCreationHandling.Populate" /> and the value is a collection other than a
    /// <see cref="string" />, whose elements may be added to the collection the member holds, which only the assignment
    /// shows; that value is checked when it is assigned. A member that cannot be set ignores the value, unless it is
    /// populated with it.
    /// </para>
    /// <para>
    /// This is called only once the cast to the member's type has failed, so its reflection does not cost a value that
    /// converts.
    /// </para>
    /// </remarks>
    internal bool TryFindReadFailure(
        object value,
        InvalidCastException castFailure,
        FormatOptions options,
        [NotNullWhen(true)] out Type? type,
        [NotNullWhen(true)] out InvalidCastException? failure)
    {
        TypeMetadata owner = Owner!;
        if (owner.UsesParameterizedConstructor && ConstructorParameterIndex >= 0)
        {
            Type parameterType = owner.GetConstructorParameterType(ConstructorParameterIndex);
            if (FindConversionFailure(value, parameterType) is { } parameterFailure)
            {
                type = parameterType;
                failure = parameterFailure;
                return true;
            }
        }
        else if (CanSet
            && !((CreationHandling ?? owner.CreationHandling ?? options.PreferredObjectCreationHandling) == ObjectCreationHandling.Populate
                && value is IEnumerable and not string))
        {
            type = PropertyType;
            failure = castFailure;
            return true;
        }

        type = null;
        failure = null;
        return false;
    }

    /// <summary>
    /// Reads the member's value at the reader's position into a member buffer, as the member's own type, without
    /// recording that the member was read.
    /// </summary>
    /// <param name="reader">The reader, positioned on the value's first token.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="buffer">The buffer that holds the members of the object being read.</param>
    /// <exception cref="FormatSerializationException">
    /// The member's converter has no typed form, and returns a value that cannot be converted to the type it is passed
    /// to.
    /// </exception>
    /// <remarks>
    /// A converter that derives from the format's generic converter base of the member's type is read through its typed
    /// <c>Read</c>, and only the converter can throw. Any other converter is read through
    /// <see cref="FormatConverter.ReadAsObject" />, whose result is held as it is returned, to be cast when it is
    /// assigned; a result of another type than the member's is checked first, as <see cref="TryFindReadFailure" />
    /// describes, so that one that cannot be passed on is reported here, positioned where it was read, and in document
    /// order with the failures of the other members.
    /// </remarks>
    internal void ReadValue(ref FormatReader reader, FormatOptions options, MemberBuffer buffer) =>
        _binder.Read(this, ref reader, options, buffer);

    /// <summary>
    /// Assigns the member's value held in a member buffer through the member's setter, without boxing it.
    /// </summary>
    /// <param name="target">The object to assign on, boxed when its type is a value type.</param>
    /// <param name="buffer">The buffer that holds the member's value.</param>
    /// <remarks>
    /// The caller checks <see cref="CanSet" />. The value is assigned as <see cref="SetValue" /> would assign it boxed.
    /// </remarks>
    internal void AssignValue(object target, MemberBuffer buffer) =>
        _binder.Assign(this, target, buffer);

    /// <summary>
    /// Gets the member's value held in a member buffer, typed as <see cref="object" />.
    /// </summary>
    /// <param name="buffer">The buffer that holds the member's value.</param>
    /// <returns>
    /// The value, boxed when it is of a value type, or the <see cref="ObjectPopulation" /> it was read into, or
    /// <see langword="null" />.
    /// </returns>
    internal object? GetBufferedValue(MemberBuffer buffer) =>
        _binder.GetBufferedValue(this, buffer);

    /// <summary>
    /// Creates the binder of the member, closed over the member's type.
    /// </summary>
    /// <returns>The binder.</returns>
    private Binder CreateBinder() =>
        (Binder)s_createTypedBinder.MakeGenericMethod(PropertyType).Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [this], culture: null)!;

    /// <summary>
    /// Creates the binder of a member of type <typeparamref name="TValue" />, choosing whether a member buffer holds
    /// its value as its bytes or as a reference.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="property">The member.</param>
    /// <returns>The binder.</returns>
    private static Binder CreateTypedBinder<TValue>(PropertyMetadata property)
    {
        var converter = new TypedConverter<TValue>(property.Converter);

        return converter.IsTyped && !RuntimeHelpers.IsReferenceOrContainsReferences<TValue>() && property.Converter is not IPopulatingConverter
            ? new RawBinder<TValue>(converter)
            : new ReferenceBinder<TValue>(converter);
    }

    /// <summary>
    /// Finds the failure of casting a value to <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">The type to cast to.</typeparam>
    /// <param name="value">The value, which is not <see langword="null" />.</param>
    /// <returns>
    /// The <see cref="InvalidCastException" /> the cast throws, or <see langword="null" /> when the value casts.
    /// </returns>
    private static InvalidCastException? FindCastFailure<T>(object value)
    {
        try
        {
            _ = (T)value;
            return null;
        }
        catch (InvalidCastException ex)
        {
            return ex;
        }
    }
}
