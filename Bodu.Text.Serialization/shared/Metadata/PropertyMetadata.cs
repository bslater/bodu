// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
#if BENCODE
using System.Text;
#endif
using Bodu.Text.Serialization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Metadata;
#endif

/// <summary>
/// Describes a single serializable member (a property, or a public field surfaced through
/// <see cref="FormatOptions.IncludeFields" /> or <see cref="IncludeAttribute" />) of a type: its wire name, the
/// converter that handles its value, how it is read and written, and how it binds to a constructor parameter.
/// </summary>
/// <remarks>
/// Instances are produced by <see cref="MetadataResolver" /> and cached on the serializer options, so the reflection
/// cost is paid once per type.
/// </remarks>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal sealed partial class PropertyMetadata
{
    /// <summary>The reflected property used to read and write the member value, or <see langword="null" /> when the member is a field.</summary>
    private readonly PropertyInfo? _property;

    /// <summary>The reflected field used to read and write the member value, or <see langword="null" /> when the member is a property.</summary>
    private readonly FieldInfo? _field;

    /// <summary>The member reader and writer, typed as the member's type, built on a compiled reader that replaces per-call reflection invoke on the serialization hot paths.</summary>
    private readonly Accessor _accessor;

    /// <summary>The compiled member writer, or <see langword="null" /> when the member cannot be assigned.</summary>
    private readonly Action<object, object?>? _setter;

    /// <summary>
    /// Initializes a new instance of the <see cref="PropertyMetadata" /> class.
    /// </summary>
    /// <param name="member">The reflected member, a <see cref="PropertyInfo" /> or a <see cref="FieldInfo" />.</param>
    /// <param name="wireName">The name used for the member in serialized output.</param>
    /// <param name="converter">The converter that handles the member value.</param>
    /// <param name="conditionalIgnore">
    /// The condition under which the member is omitted on write, or <see langword="null" />.
    /// </param>
    /// <param name="order">The relative write order of the member.</param>
    /// <param name="constructorParameterIndex">
    /// The index of the constructor parameter the member binds to, or -1.
    /// </param>
    /// <param name="isRequired">Whether the member must be present when reading.</param>
    /// <param name="defaultValue">
    /// The default value used when the member binds to a constructor parameter that is absent.
    /// </param>
    /// <param name="included">
    /// Whether the member is opted into binding through non-public accessors by <see cref="IncludeAttribute" />.
    /// </param>
    internal PropertyMetadata(
        MemberInfo member,
        string wireName,
        FormatConverter converter,
        IgnoreCondition? conditionalIgnore,
        int order,
        int constructorParameterIndex,
        bool isRequired,
        object? defaultValue,
        bool included)
    {
        _property = member as PropertyInfo;
        _field = member as FieldInfo;
        WireName = wireName;
#if BENCODE
        byte[] utf8WireName = Encoding.UTF8.GetBytes(wireName);
        Utf8WireName = Encoding.UTF8.GetString(utf8WireName) == wireName ? utf8WireName : null;
#endif
        PropertyType = _property?.PropertyType ?? _field!.FieldType;
        CanSet = _property is not null
            ? _property.SetMethod is not null && (_property.SetMethod.IsPublic || included)
            : !_field!.IsInitOnly;
        Converter = converter;
        ConditionalIgnore = conditionalIgnore;
        Order = order;
        ConstructorParameterIndex = constructorParameterIndex;
        IsRequired = isRequired;
        DefaultValue = defaultValue;
        DefaultTypeValue = PropertyType.IsValueType ? Activator.CreateInstance(PropertyType) : null;
        _accessor = CreateAccessor();
        _setter = CanSet ? BuildSetter() : null;
    }

    /// <summary>
    /// Gets the CLR name of the member.
    /// </summary>
    /// <value>The declared member name.</value>
    internal string ClrName => _property?.Name ?? _field!.Name;

    /// <summary>
    /// Gets the declared type of the member.
    /// </summary>
    /// <value>The member type.</value>
    internal Type PropertyType { get; }

    /// <summary>
    /// Gets the name used for the member in serialized output.
    /// </summary>
    /// <value>The wire name.</value>
    internal string WireName { get; }

#if BENCODE
    /// <summary>
    /// Gets the UTF-8 encoding of <see cref="WireName" />, against which a key's bytes are matched without decoding
    /// them, or <see langword="null" /> for a wire name that does not survive UTF-8 encoding (one holding a lone
    /// surrogate), which is matched only as text.
    /// </summary>
    /// <value>The UTF-8 wire name, or <see langword="null" />.</value>
    internal byte[]? Utf8WireName { get; }
#endif

    /// <summary>
    /// Gets or sets a value indicating whether a lookup of <see cref="WireName" /> returns this member, which is not
    /// the case for a member another member's wire name shadows under a case-insensitive lookup; assigned by
    /// <see cref="TypeMetadata" />.
    /// </summary>
    /// <value><see langword="true" /> when the lookup of the wire name returns this member.</value>
    internal bool IsLookupTarget { get; set; }

    /// <summary>
    /// Gets or sets the member's position within its type's ordered member list, assigned by
    /// <see cref="TypeMetadata" />, so per-object read buffers can be flat arrays indexed by slot instead of
    /// dictionaries keyed by metadata.
    /// </summary>
    /// <value>The zero-based slot index.</value>
    internal int SlotIndex { get; set; } = -1;

    /// <summary>
    /// Gets the converter that handles the member value.
    /// </summary>
    /// <value>The member converter.</value>
    internal FormatConverter Converter { get; }

    /// <summary>
    /// Gets the condition under which the member is omitted on write, or <see langword="null" /> when it is always
    /// written.
    /// </summary>
    /// <value>The conditional-ignore setting, or <see langword="null" />.</value>
    internal IgnoreCondition? ConditionalIgnore { get; }

    /// <summary>
    /// Gets the member-level object-creation handling, sourced from a <see cref="ObjectCreationHandlingAttribute" /> on
    /// the member, or <see langword="null" /> when the member declares none.
    /// </summary>
    /// <value>The member-level object-creation handling, or <see langword="null" />.</value>
    internal ObjectCreationHandling? CreationHandling { get; init; }

    /// <summary>
    /// Gets the relative write order of the member.
    /// </summary>
    /// <value>The order value.</value>
    internal int Order { get; }

    /// <summary>
    /// Gets the index of the constructor parameter the member binds to, or -1 when the member is set through its
    /// setter.
    /// </summary>
    /// <value>The constructor parameter index, or -1.</value>
    internal int ConstructorParameterIndex { get; }

    /// <summary>
    /// Gets a value indicating whether the member must be present in the input.
    /// </summary>
    /// <value><see langword="true" /> when the member is required; otherwise <see langword="false" />.</value>
    internal bool IsRequired { get; }

    /// <summary>
    /// Gets the default value supplied for the member's constructor parameter when the member is absent from the input.
    /// </summary>
    /// <value>The default value, or <see langword="null" />.</value>
    internal object? DefaultValue { get; }

    /// <summary>
    /// Gets the default value of the member's type, used to evaluate <see cref="IgnoreCondition.WhenWritingDefault" />.
    /// </summary>
    /// <value>The boxed default value of the member type; <see langword="null" /> for reference types.</value>
    internal object? DefaultTypeValue { get; }

    /// <summary>
    /// Gets a value indicating whether the member can be assigned during deserialization.
    /// </summary>
    /// <value>
    /// For a property, <see langword="true" /> when it has a public setter (which includes an init-only setter) or a
    /// non-public setter opted in by <see cref="IncludeAttribute" />; a property exposed only through a non-public
    /// setter is therefore not assigned on read unless it carries that attribute. For a field, <see langword="true" />
    /// unless the field is <see langword="readonly" />.
    /// </value>
    internal bool CanSet { get; }

    /// <summary>
    /// Reads the member value from the specified target.
    /// </summary>
    /// <param name="target">The object to read from.</param>
    /// <returns>The member value.</returns>
    internal object? GetValue(object target) =>
        _accessor.GetValue(target);

    /// <summary>
    /// Writes the member of an instance as a key and its value, unless the format omits the value, passing a value-type
    /// value to its converter without boxing it.
    /// </summary>
    /// <param name="writer">The destination writer, positioned inside the open keyed container.</param>
    /// <param name="owner">The instance being written, boxed when its type is a value type.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>
    /// <see langword="true" /> when the member was written; <see langword="false" /> when it was omitted.
    /// </returns>
    /// <remarks>
    /// Each format other than Bencode pushes the member's wire name onto the write path while its value is written, and
    /// leaves it there when the value records a failure, which the caller then stops the write for.
    /// </remarks>
    internal bool WriteMember(FormatWriter writer, object owner, FormatOptions options) =>
        _accessor.WriteMember(this, writer, owner, options);

    /// <summary>
    /// Assigns the member value on the specified target.
    /// </summary>
    /// <param name="target">The object to assign on.</param>
    /// <param name="value">The value to assign.</param>
    internal void SetValue(object target, object? value) =>
        _setter!(target, value);

    /// <summary>
    /// Compiles the member reader, typed as the member's type, and wraps it in the accessor of that type.
    /// </summary>
    /// <returns>The accessor that reads and writes the member.</returns>
    /// <remarks>
    /// Compiled expression trees access non-public accessors (the <see cref="IncludeAttribute" /> opt-in) without
    /// visibility checks, matching reflection invoke, and fall back to the expression interpreter where runtime code
    /// generation is unavailable.
    /// </remarks>
    private Accessor CreateAccessor()
    {
        ParameterExpression target = Expression.Parameter(typeof(object), "target");
        MemberExpression member = _property is not null
            ? Expression.Property(TypedTarget(target), _property)
            : Expression.Field(TypedTarget(target), _field!);

        Delegate getter = Expression.Lambda(typeof(Func<,>).MakeGenericType(typeof(object), PropertyType), member, target).Compile();
        return (Accessor)Activator.CreateInstance(typeof(Accessor<>).MakeGenericType(PropertyType), getter, Converter)!;
    }

    /// <summary>
    /// Compiles the member writer.
    /// </summary>
    /// <returns>A delegate that assigns the member on a boxed target.</returns>
    /// <remarks>
    /// A <see langword="null" /> value assigns the member type's default when the member is a non-nullable value type,
    /// matching the documented coercion of <see cref="PropertyInfo.SetValue(object, object)" />.
    /// </remarks>
    private Action<object, object?> BuildSetter()
    {
        ParameterExpression target = Expression.Parameter(typeof(object), "target");
        ParameterExpression value = Expression.Parameter(typeof(object), "value");
        MemberExpression member = _property is not null
            ? Expression.Property(TypedTarget(target), _property)
            : Expression.Field(TypedTarget(target), _field!);

        Expression converted = PropertyType.IsValueType && Nullable.GetUnderlyingType(PropertyType) is null
            ? Expression.Condition(
                Expression.ReferenceEqual(value, Expression.Constant(null)),
                Expression.Default(PropertyType),
                Expression.Convert(value, PropertyType))
            : Expression.Convert(value, PropertyType);

        return Expression.Lambda<Action<object, object?>>(Expression.Assign(member, converted), target, value).Compile();
    }

    /// <summary>
    /// Produces the typed instance expression for the boxed target.
    /// </summary>
    /// <param name="target">The boxed-target parameter.</param>
    /// <returns>The typed instance expression.</returns>
    /// <remarks>
    /// A value-type target uses <see cref="Expression.Unbox" /> so member assignment mutates the caller's box in
    /// place - the invariant the object converter's boxed assignment phase relies on - rather than a copied value.
    /// </remarks>
    private UnaryExpression TypedTarget(ParameterExpression target)
    {
        Type declaringType = (_property?.DeclaringType ?? _field!.DeclaringType)!;
        return declaringType.IsValueType
            ? Expression.Unbox(target, declaringType)
            : Expression.Convert(target, declaringType);
    }
}
