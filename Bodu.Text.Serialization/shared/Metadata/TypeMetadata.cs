// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TypeMetadata.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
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

/// <summary>
/// Describes how a type is mapped to and from the format's keyed structure: the serializable members in write order, a
/// name lookup for reading, and the plan used to construct an instance during deserialization.
/// </summary>
/// <remarks>
/// Instances are produced by <see cref="MetadataResolver" /> and cached on the serializer options. A type is built
/// either through a public parameterless constructor followed by member assignment, or through a parameterized
/// constructor (for records and immutable types) whose arguments come from the read members.
/// </remarks>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal sealed partial class TypeMetadata
{
    /// <summary>The serializable members, in write order.</summary>
    private readonly PropertyMetadata[] _properties;

    /// <summary>The member lookup used when reading, keyed by wire name with the options' configured case sensitivity.</summary>
    private readonly Dictionary<string, PropertyMetadata> _byWireName;

    /// <summary>The comparison <see cref="_byWireName" /> matches keys with: ordinal, or ordinal ignoring case.</summary>
    private readonly StringComparison _comparison;

    /// <summary>The member read next, by slot, the last time this type was read: entry 0 for the first member, and entry <c>slot + 1</c> for the member after the one in that slot. Each guess is checked before it is used, so the table only saves the name lookup, and a write that races another read of the type costs no more than a missed guess.</summary>
    private readonly int[] _successors;

    /// <summary>The constructor invoked during deserialization, or <see langword="null" /> when a parameterless constructor is used.</summary>
    private readonly ConstructorInfo? _constructor;

    /// <summary>The member bound to each constructor parameter by position, or <see langword="null" /> for an unmapped parameter.</summary>
    private readonly PropertyMetadata?[] _constructorParameters;

    /// <summary>The default value supplied for each constructor parameter when its member is absent.</summary>
    private readonly object?[] _constructorDefaults;

    /// <summary>The compiled construction plan, which takes the buffer holding the read members, or <see langword="null" /> when the type cannot be constructed.</summary>
    private readonly Func<MemberBuffer, object>? _factory;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypeMetadata" /> class.
    /// </summary>
    /// <param name="type">The described type.</param>
    /// <param name="properties">The serializable members, in write order.</param>
    /// <param name="byWireName">The member lookup keyed by wire name.</param>
    /// <param name="ignoreCase">Whether <paramref name="byWireName" /> matches keys ignoring case.</param>
    /// <param name="constructor">
    /// The constructor used during deserialization, or <see langword="null" /> for a parameterless construction.
    /// </param>
    /// <param name="constructorParameters">The member bound to each constructor parameter by position.</param>
    /// <param name="constructorDefaults">The default value for each constructor parameter.</param>
    /// <param name="extensionData">
    /// The member that captures unmatched entries, or <see langword="null" /> when the type declares none.
    /// </param>
    internal TypeMetadata(
        Type type,
        PropertyMetadata[] properties,
        Dictionary<string, PropertyMetadata> byWireName,
        bool ignoreCase,
        ConstructorInfo? constructor,
        PropertyMetadata?[] constructorParameters,
        object?[] constructorDefaults,
        PropertyMetadata? extensionData)
    {
        Type = type;
        _properties = properties;
        _byWireName = byWireName;
        _comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _constructor = constructor;
        _constructorParameters = constructorParameters;
        _constructorDefaults = constructorDefaults;
        ExtensionData = extensionData;

        // Members are first expected in write order, the order every format's writer emits them in unless the format
        // reorders keys itself.
        _successors = new int[properties.Length + 1];
        for (int i = 0; i < properties.Length; i++)
        {
            properties[i].SlotIndex = i;
            properties[i].Owner = this;
            _successors[i] = i;

            // A member whose wire name another member's shadows under a case-insensitive lookup is never the one the
            // lookup returns, so it is never guessed.
            properties[i].IsLookupTarget = byWireName.TryGetValue(properties[i].WireName, out PropertyMetadata? target) && ReferenceEquals(target, properties[i]);
        }

        _successors[properties.Length] = properties.Length;
        InitializeReading(properties);

        // The plan reads each bound argument from its member's slot, so it is built once the slots are assigned.
        _factory = BuildFactory();
    }

    /// <summary>
    /// Gets the described type.
    /// </summary>
    /// <value>The type.</value>
    internal Type Type { get; }

    /// <summary>
    /// Gets the serializable members, in write order.
    /// </summary>
    /// <value>The ordered members.</value>
    internal ReadOnlySpan<PropertyMetadata> Properties => _properties;

    /// <summary>
    /// Gets the number of serializable members, which is also the length a slot-indexed read buffer requires.
    /// </summary>
    /// <value>The member count.</value>
    internal int PropertyCount => _properties.Length;

    /// <summary>
    /// Gets the member that captures entries with no matching property, or <see langword="null" /> when the type
    /// declares none.
    /// </summary>
    /// <value>The extension-data member, or <see langword="null" />.</value>
    internal PropertyMetadata? ExtensionData { get; }

    /// <summary>
    /// Gets the type-level handling for a key that maps to no member, sourced from a
    /// <see cref="UnmappedMemberHandlingAttribute" /> on the type, or <see langword="null" /> when the type declares
    /// none.
    /// </summary>
    /// <value>The type-level unmapped-member handling, or <see langword="null" />.</value>
    internal UnmappedMemberHandling? UnmappedMemberHandling { get; init; }

    /// <summary>
    /// Gets the type-level object-creation handling, sourced from a <see cref="ObjectCreationHandlingAttribute" /> on
    /// the type, or <see langword="null" /> when the type declares none.
    /// </summary>
    /// <value>The type-level object-creation handling, or <see langword="null" />.</value>
    internal ObjectCreationHandling? CreationHandling { get; init; }

    /// <summary>
    /// Gets a value indicating whether the type is constructed through a parameterized constructor.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when a parameterized constructor is used; otherwise <see langword="false" />.
    /// </value>
    internal bool UsesParameterizedConstructor => _constructor is not null && _constructorParameters.Length > 0;

    /// <summary>
    /// Gets a value indicating whether the type can be instantiated during deserialization.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when a construction plan is available; otherwise <see langword="false" />.
    /// </value>
    internal bool CanConstruct => _constructor is not null || Type.IsValueType || HasParameterlessConstructor();

    /// <summary>
    /// Attempts to find the member that an incoming wire name maps to, trying the member read after the previous one
    /// the last time the type was read before looking the name up.
    /// </summary>
    /// <param name="wireName">The wire name read from the input.</param>
    /// <param name="cursor">
    /// The read position within the object: zero before its first key, and advanced past each member found.
    /// </param>
    /// <param name="property">When this method returns <see langword="true" />, the matching member.</param>
    /// <returns><see langword="true" /> when a member matches; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// The guess is taken only when the name lookup would return the same member, so the result never differs from a
    /// lookup of the name alone.
    /// </remarks>
    internal bool TryGetProperty(string wireName, ref int cursor, [NotNullWhen(true)] out PropertyMetadata? property)
    {
        int next = _successors[cursor];
        if ((uint)next < (uint)_properties.Length)
        {
            PropertyMetadata candidate = _properties[next];
            if (candidate.IsLookupTarget && string.Equals(candidate.WireName, wireName, _comparison))
            {
                property = candidate;
                cursor = next + 1;
                return true;
            }
        }

        if (!_byWireName.TryGetValue(wireName, out property))
            return false;

        _successors[cursor] = property.SlotIndex;
        cursor = property.SlotIndex + 1;
        return true;
    }

    /// <summary>
    /// Attempts to match the UTF-8 bytes of an incoming key to the member read after the previous one the last time the
    /// type was read, without decoding the key.
    /// </summary>
    /// <param name="utf8WireName">The UTF-8 bytes of the key read from the input.</param>
    /// <param name="cursor">
    /// The read position within the object: zero before its first key, and advanced past the member found.
    /// </param>
    /// <param name="property">When this method returns <see langword="true" />, the matching member.</param>
    /// <returns>
    /// <see langword="true" /> when the key is that member's wire name; otherwise <see langword="false" />, when the
    /// caller decodes the key and calls <see cref="TryGetProperty(string, ref int, out PropertyMetadata?)" />.
    /// </returns>
    /// <remarks>
    /// The bytes match ordinally, or, ignoring case, only where both the key and the wire name are ASCII, where ordinal
    /// comparison ignoring case is ASCII case folding; any other key is left to the lookup of its decoded text, so the
    /// result never differs from it.
    /// </remarks>
    internal bool TryGetProperty(ReadOnlySpan<byte> utf8WireName, ref int cursor, [NotNullWhen(true)] out PropertyMetadata? property)
    {
        int next = _successors[cursor];
        if ((uint)next < (uint)_properties.Length)
        {
            PropertyMetadata candidate = _properties[next];
            if (candidate.IsLookupTarget
                && candidate.Utf8WireName is { } expected
                && (_comparison == StringComparison.Ordinal ? expected.AsSpan().SequenceEqual(utf8WireName) : Ascii.EqualsIgnoreCase(expected, utf8WireName)))
            {
                property = candidate;
                cursor = next + 1;
                return true;
            }
        }

        property = null;
        return false;
    }

    /// <summary>
    /// Constructs an instance of the type from the read member values, passing a parameterized constructor each bound
    /// member's value, or the parameter's default when that member was not read.
    /// </summary>
    /// <param name="buffer">The buffer holding the read members.</param>
    /// <returns>The new instance.</returns>
    internal object Construct(MemberBuffer buffer) =>
        _factory is not null ? _factory(buffer) : Activator.CreateInstance(Type)!;

    /// <summary>
    /// Gets the type of a parameter of the constructor used during deserialization.
    /// </summary>
    /// <param name="index">The position of the parameter.</param>
    /// <returns>The parameter's type.</returns>
    /// <remarks>
    /// The caller has checked <see cref="UsesParameterizedConstructor" />, and takes <paramref name="index" /> from a
    /// member bound to the parameter.
    /// </remarks>
    internal Type GetConstructorParameterType(int index) =>
        _constructor!.GetParameters()[index].ParameterType;

    /// <summary>
    /// Attempts to find the member whose read value the construction plan failed to convert to the type of the
    /// constructor parameter it is bound to.
    /// </summary>
    /// <param name="buffer">The buffer holding the read members.</param>
    /// <param name="property">When this method returns <see langword="true" />, the member.</param>
    /// <param name="parameterType">When this method returns <see langword="true" />, the type of its parameter.</param>
    /// <returns>
    /// <see langword="true" /> when the first argument that does not convert is a member's read value; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The arguments are checked in parameter order, the order in which the plan converts them, each as
    /// <see cref="PropertyMetadata.ConvertFromObject" /> converts it, so the member found is the one whose conversion
    /// failed. A parameter's own default that does not convert is not a value read, and ends the search. This is called
    /// only once the plan has failed, so its reflection does not cost a construction that succeeds.
    /// </remarks>
    internal bool TryFindUnconvertibleArgument(
        MemberBuffer buffer,
        [NotNullWhen(true)] out PropertyMetadata? property,
        [NotNullWhen(true)] out Type? parameterType)
    {
        if (UsesParameterizedConstructor)
        {
            ParameterInfo[] parameters = _constructor!.GetParameters();
            for (int i = 0; i < parameters.Length; i++)
            {
                PropertyMetadata? bound = _constructorParameters[i];
                bool read = bound is not null && buffer.IsPresent(bound.SlotIndex);
                object? argument = read ? bound!.GetBufferedValue(buffer) : _constructorDefaults[i];
                if (PropertyMetadata.FindConversionFailure(argument, parameters[i].ParameterType) is null)
                    continue;

                if (!read)
                    break;

                property = bound!;
                parameterType = parameters[i].ParameterType;
                return true;
            }
        }

        property = null;
        parameterType = null;
        return false;
    }

    /// <summary>
    /// Determines whether the type declares a public parameterless constructor.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a public parameterless constructor exists; otherwise <see langword="false" />.
    /// </returns>
    private bool HasParameterlessConstructor() =>
        Type.GetConstructor(Type.EmptyTypes) is not null;

    /// <summary>
    /// Compiles the construction plan, replacing per-instance <see cref="ConstructorInfo.Invoke(object?[])" /> and
    /// <see cref="Activator.CreateInstance(Type)" /> on the deserialization hot path.
    /// </summary>
    /// <returns>
    /// A delegate constructing an instance from the buffer holding the read members, or <see langword="null" /> when
    /// the type has no construction plan (the <see cref="CanConstruct" /> guard rejects such types before
    /// construction).
    /// </returns>
    /// <remarks>
    /// A parameter bound to a member takes the member's read value, and the parameter's default when the member was not
    /// read; an unbound parameter takes its default. The plan reads them in place, so constructing an instance
    /// allocates no argument array, and reads a value the buffer holds as its bytes as the parameter's type when it is
    /// the member's, so the argument is not boxed. A <see langword="null" /> argument assigns the parameter type's
    /// default for a non-nullable value-type parameter, matching the documented coercion of reflection invocation.
    /// Compiled expression trees fall back to the expression interpreter where runtime code generation is unavailable.
    /// </remarks>
    private Func<MemberBuffer, object>? BuildFactory()
    {
        ParameterExpression buffer = Expression.Parameter(typeof(MemberBuffer), "buffer");

        if (_constructor is not null && _constructorParameters.Length > 0)
        {
            ParameterInfo[] parameters = _constructor.GetParameters();
            var arguments = new Expression[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                Type parameterType = parameters[i].ParameterType;
                Expression fallback = PropertyMetadata.ConvertFromObject(
                    Expression.ArrayIndex(Expression.Constant(_constructorDefaults), Expression.Constant(i)),
                    parameterType);
                PropertyMetadata? bound = _constructorParameters[i];
                arguments[i] = bound is null
                    ? fallback
                    : Expression.Condition(
                        Expression.Call(buffer, s_isPresent, Expression.Constant(bound.SlotIndex)),
                        bound.CreateArgumentExpression(buffer, parameterType),
                        fallback);
            }

            return Expression.Lambda<Func<MemberBuffer, object>>(
                Expression.Convert(Expression.New(_constructor, arguments), typeof(object)), buffer).Compile();
        }

        // Prefer the declared parameterless constructor so a struct that declares one has it invoked (Expression.New
        // over the bare value type produces default(T) without calling it, unlike Activator.CreateInstance).
        ConstructorInfo? parameterless = Type.GetConstructor(Type.EmptyTypes);
        NewExpression? construct = _constructor is not null
            ? Expression.New(_constructor)
            : parameterless is not null ? Expression.New(parameterless)
            : Type.IsValueType ? Expression.New(Type)
            : null;

        return construct is null
            ? null
            : Expression.Lambda<Func<MemberBuffer, object>>(Expression.Convert(construct, typeof(object)), buffer).Compile();
    }
}
