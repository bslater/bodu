// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MetadataResolver.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Bodu.Text.Serialization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Metadata;
#endif

/// <summary>
/// Builds the <see cref="TypeMetadata" /> for a type by reflecting over its properties (those with a public getter, and
/// those <see cref="IncludeAttribute" /> opts in whatever their accessors' visibility), its public fields (when
/// surfaced by <see cref="FormatOptions.IncludeFields" /> or <see cref="IncludeAttribute" />), and its constructors,
/// applying the serializer's naming policy, attributes, and converter resolution rules. A member that a more derived
/// declaration of the same name hides is not a member of the type.
/// </summary>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal static class MetadataResolver
{
    /// <summary>The binding flags used to discover serializable instance fields and constructors.</summary>
    private const BindingFlags MemberFlags = BindingFlags.Public | BindingFlags.Instance;

    /// <summary>The binding flags used to discover candidate properties, non-public ones included, since <see cref="IncludeAttribute" /> opts in a property that has no public accessor.</summary>
    private const BindingFlags PropertyFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>The binding flags used to find the non-public properties a base type declares, since reflection over a derived type does not return the private ones.</summary>
    private const BindingFlags DeclaredNonPublicPropertyFlags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    /// <summary>
    /// Resolves the metadata describing how <paramref name="type" /> is mapped under the supplied options.
    /// </summary>
    /// <param name="type">The type to describe.</param>
    /// <param name="options">The serializer options that govern naming and converter resolution.</param>
    /// <returns>The resolved metadata.</returns>
    internal static TypeMetadata Resolve(Type type, FormatOptions options)
    {
        NamingPolicy? namingPolicy = type.GetCustomAttribute<NamingPolicyAttribute>(inherit: false)?.NamingPolicy
            ?? options.PropertyNamingPolicy;

        // Only the members the serializer surfaces take part in hiding: a property that is not an indexer and has a
        // public getter or carries [Include], and a public field when fields are included or it carries [Include]. A
        // member the serializer never sees does not hide the base member of the same name.
        List<PropertyInfo> properties = GetCandidateProperties(type).FindAll(IsSurfaced);
        List<FieldInfo> fields = [.. type.GetFields(MemberFlags).Where(field => options.IncludeFields || field.IsDefined(typeof(IncludeAttribute), inherit: true))];
        Dictionary<string, Type> nearestDeclaringTypes = GetNearestDeclaringTypes(properties, fields);

        List<Draft> drafts = [];
        PropertyMetadata? extensionData = null;
        int declarationIndex = 0;
        foreach (PropertyInfo property in properties)
        {
            if (property.DeclaringType != nearestDeclaringTypes[property.Name])
                continue;

            bool included = property.IsDefined(typeof(IncludeAttribute), inherit: true);
            IgnoreAttribute? ignore = property.GetCustomAttribute<IgnoreAttribute>(inherit: true);
            if (ignore is not null && ignore.Condition == IgnoreCondition.Always)
                continue;

            FormatConverter converter = ResolveMemberConverter(property, property.PropertyType, options);
            int order = property.GetCustomAttribute<PropertyOrderAttribute>(inherit: true)?.Order ?? 0;
            IgnoreCondition? conditional = ignore?.Condition;
            ObjectCreationHandling? creationHandling = property.GetCustomAttribute<ObjectCreationHandlingAttribute>(inherit: true)?.Handling;
            bool requiredByAttribute = property.IsDefined(typeof(RequiredMemberAttribute), inherit: false)
                || property.IsDefined(typeof(RequiredAttribute), inherit: false);

            if (property.IsDefined(typeof(ExtensionDataAttribute), inherit: true))
            {
#if YAML
                if (extensionData is not null)
                    throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlMultipleExtensionData, type));

                if (!IsSupportedExtensionDataType(property.PropertyType))
                    throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlExtensionDataType, property.Name, type));
#else
                if (extensionData is not null)
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_MultipleExtensionData, type));

                if (!IsSupportedExtensionDataType(property.PropertyType))
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_ExtensionDataType, property.Name, type));
#endif

                extensionData = new Draft(property, property.Name, converter, conditional, creationHandling, order, requiredByAttribute, included, declarationIndex++).ToMetadata();
                continue;
            }

            string wireName = property.GetCustomAttribute<PropertyNameAttribute>(inherit: true)?.Name
                ?? namingPolicy?.ConvertName(property.Name)
                ?? property.Name;

            drafts.Add(new Draft(property, wireName, converter, conditional, creationHandling, order, requiredByAttribute, included, declarationIndex++));
        }

        foreach (FieldInfo field in fields)
        {
            if (field.DeclaringType != nearestDeclaringTypes[field.Name])
                continue;

            bool included = field.IsDefined(typeof(IncludeAttribute), inherit: true);
            IgnoreAttribute? ignore = field.GetCustomAttribute<IgnoreAttribute>(inherit: true);
            if (ignore is not null && ignore.Condition == IgnoreCondition.Always)
                continue;

            FormatConverter converter = ResolveMemberConverter(field, field.FieldType, options);
            int order = field.GetCustomAttribute<PropertyOrderAttribute>(inherit: true)?.Order ?? 0;
            IgnoreCondition? conditional = ignore?.Condition;
            ObjectCreationHandling? creationHandling = field.GetCustomAttribute<ObjectCreationHandlingAttribute>(inherit: true)?.Handling;
            bool requiredByAttribute = field.IsDefined(typeof(RequiredMemberAttribute), inherit: false)
                || field.IsDefined(typeof(RequiredAttribute), inherit: false);

            if (field.IsDefined(typeof(ExtensionDataAttribute), inherit: true))
            {
#if YAML
                if (extensionData is not null)
                    throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlMultipleExtensionData, type));

                if (!IsSupportedExtensionDataType(field.FieldType))
                    throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlExtensionDataType, field.Name, type));
#else
                if (extensionData is not null)
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_MultipleExtensionData, type));

                if (!IsSupportedExtensionDataType(field.FieldType))
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_ExtensionDataType, field.Name, type));
#endif

                extensionData = new Draft(field, field.Name, converter, conditional, creationHandling, order, requiredByAttribute, included, declarationIndex++).ToMetadata();
                continue;
            }

            string wireName = field.GetCustomAttribute<PropertyNameAttribute>(inherit: true)?.Name
                ?? namingPolicy?.ConvertName(field.Name)
                ?? field.Name;

            drafts.Add(new Draft(field, wireName, converter, conditional, creationHandling, order, requiredByAttribute, included, declarationIndex++));
        }

        ConstructorInfo? constructor = ChooseConstructor(type);
        ParameterInfo[] parameters = constructor?.GetParameters() ?? [];
        BindConstructorParameters(drafts, parameters);

        PropertyMetadata[] ordered = drafts
            .OrderBy(static draft => draft.Order)
            .ThenBy(static draft => draft.DeclarationIndex)
            .Select(static draft => draft.ToMetadata())
            .ToArray();

        StringComparer comparer = options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        Dictionary<string, PropertyMetadata> byWireName = new(comparer);

        // Collision detection is always ordinal: two members on the same exact wire key can never be written as a
        // canonical document, so the type fails fast here at metadata-resolution time. Members whose wire names differ
        // only by case remain distinct keys on the wire; under a case-insensitive read comparer the later member
        // shadows the earlier one for lookups, which the indexer assignment preserves. The exception type and message
        // shape are pinned per format and intentionally preserved by the format-specific branches below.
#if BENCODE
        Dictionary<string, PropertyMetadata> byOrdinalWireName = new(StringComparer.Ordinal);
        foreach (PropertyMetadata property in ordered)
        {
            if (!byOrdinalWireName.TryAdd(property.WireName, property))
            {
                throw new InvalidOperationException(string.Format(
                    CultureInfo.CurrentCulture,
                    FormatResourceStrings.Op_Invalid_DuplicateWireName,
                    type,
                    byOrdinalWireName[property.WireName].ClrName,
                    property.ClrName,
                    property.WireName));
            }

            byWireName[property.WireName] = property;
        }
#elif YAML
        HashSet<string> wireNames = new(StringComparer.Ordinal);
        foreach (PropertyMetadata property in ordered)
        {
            if (!wireNames.Add(property.WireName))
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_DuplicateWireName, type, property.WireName));

            byWireName[property.WireName] = property;
        }
#else
        HashSet<string> wireNames = new(StringComparer.Ordinal);
        foreach (PropertyMetadata property in ordered)
        {
            if (!wireNames.Add(property.WireName))
                throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_DuplicateWireName, type, property.WireName));

            byWireName[property.WireName] = property;
        }
#endif

        var constructorParameters = new PropertyMetadata?[parameters.Length];
        object?[] constructorDefaults = new object?[parameters.Length];
        foreach (PropertyMetadata property in ordered)
        {
            if (property.ConstructorParameterIndex >= 0)
            {
                constructorParameters[property.ConstructorParameterIndex] = property;
                constructorDefaults[property.ConstructorParameterIndex] = property.DefaultValue;
            }
        }

        for (int i = 0; i < parameters.Length; i++)
        {
            if (constructorParameters[i] is null)
                constructorDefaults[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : DefaultOf(parameters[i].ParameterType);
        }

        UnmappedMemberHandling? unmappedMemberHandling = type.GetCustomAttribute<UnmappedMemberHandlingAttribute>(inherit: false)?.UnmappedMemberHandling;
        ObjectCreationHandling? typeCreationHandling = type.GetCustomAttribute<ObjectCreationHandlingAttribute>(inherit: false)?.Handling;

        return new TypeMetadata(type, ordered, byWireName, options.PropertyNameCaseInsensitive, constructor, constructorParameters, constructorDefaults, extensionData)
        {
            UnmappedMemberHandling = unmappedMemberHandling,
            CreationHandling = typeCreationHandling,
        };
    }

#if YAML
    /// <summary>
    /// Determines whether a type is a supported extension-data member type. YAML's extension data captures
    /// loosely-typed values rather than DOM nodes, so any type that implements a string-keyed object dictionary
    /// qualifies.
    /// </summary>
    /// <param name="type">The member type to test.</param>
    /// <returns>
    /// <see langword="true" /> when the type implements <c>IDictionary&lt;string, object?&gt;</c>; otherwise
    /// <see langword="false" />.
    /// </returns>
    private static bool IsSupportedExtensionDataType(Type type) =>
        typeof(IDictionary<string, object?>).IsAssignableFrom(type);
#else
    /// <summary>
    /// Determines whether a type is a supported extension-data member type.
    /// </summary>
    /// <param name="type">The member type to test.</param>
    /// <returns>
    /// <see langword="true" /> when the type is <see cref="FormatObject" />,
    /// <c>IDictionary&lt;string, FormatNode?&gt;</c>, or <c>Dictionary&lt;string, FormatNode?&gt;</c>; otherwise
    /// <see langword="false" />.
    /// </returns>
    private static bool IsSupportedExtensionDataType(Type type) =>
        type == typeof(FormatObject)
            || type == typeof(IDictionary<string, FormatNode?>)
            || type == typeof(Dictionary<string, FormatNode?>);
#endif

    /// <summary>
    /// Enumerates the properties considered for serialization: every instance property that reflection returns for the
    /// type, public or not, followed by the private properties its base types declare with
    /// <see cref="IncludeAttribute" />.
    /// </summary>
    /// <param name="type">The type whose properties are enumerated.</param>
    /// <returns>The candidate properties, in reflection order, the type's own first.</returns>
    /// <remarks>
    /// Reflection over a type returns the non-public properties it declares and those it inherits, except the private
    /// properties of its base types; those are collected from each base type in turn, nearest first, when they carry
    /// <see cref="IncludeAttribute" />. A base type's private property whose name a property already collected uses is
    /// skipped, so the more derived property takes precedence.
    /// </remarks>
    private static List<PropertyInfo> GetCandidateProperties(Type type)
    {
        List<PropertyInfo> properties = [.. type.GetProperties(PropertyFlags)];
        HashSet<string> names = new(properties.Select(static property => property.Name), StringComparer.Ordinal);

        for (Type? baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            foreach (PropertyInfo property in baseType.GetProperties(DeclaredNonPublicPropertyFlags))
            {
                if (property.IsDefined(typeof(IncludeAttribute), inherit: false) && names.Add(property.Name))
                    properties.Add(property);
            }
        }

        return properties;
    }

    /// <summary>
    /// Determines whether the serializer surfaces a candidate property: one that is not an indexer and has a public
    /// getter, or a getter of any visibility when <see cref="IncludeAttribute" /> opts it in.
    /// </summary>
    /// <param name="property">The candidate property.</param>
    /// <returns>
    /// <see langword="true" /> when the serializer surfaces the property; otherwise <see langword="false" />.
    /// </returns>
    private static bool IsSurfaced(PropertyInfo property) =>
        property.GetIndexParameters().Length == 0
            && property.GetMethod is not null
            && (property.GetMethod.IsPublic || property.IsDefined(typeof(IncludeAttribute), inherit: true));

    /// <summary>
    /// Finds, for each name among the properties and fields the serializer surfaces, the type that declares it nearest
    /// to the type being resolved.
    /// </summary>
    /// <param name="properties">The properties the serializer surfaces.</param>
    /// <param name="fields">The fields the serializer surfaces.</param>
    /// <returns>The declaring type of the most derived declaration of each name.</returns>
    /// <remarks>
    /// Reflection returns a base type's field that a derived type hides with <see langword="new" />, and a base type's
    /// property that a derived property of another type hides, alongside the derived declaration. As in C#, only the
    /// most derived declaration of a name is a member of the type, so the surfaced members of the same name that other
    /// types declare are skipped, field or property.
    /// </remarks>
    private static Dictionary<string, Type> GetNearestDeclaringTypes(List<PropertyInfo> properties, List<FieldInfo> fields)
    {
        Dictionary<string, Type> nearest = new(StringComparer.Ordinal);
        foreach (MemberInfo member in properties.Concat<MemberInfo>(fields))
        {
            Type declaringType = member.DeclaringType!;
            if (!nearest.TryGetValue(member.Name, out Type? current) || declaringType.IsSubclassOf(current))
                nearest[member.Name] = declaringType;
        }

        return nearest;
    }

    /// <summary>
    /// Resolves the converter for a member, honoring a member-level converter attribute before falling back to the
    /// options' converter resolution.
    /// </summary>
    /// <param name="member">The property or field whose converter is resolved.</param>
    /// <param name="memberType">The declared type of the member.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>The converter for the member's value.</returns>
    private static FormatConverter ResolveMemberConverter(MemberInfo member, Type memberType, FormatOptions options)
    {
        ConverterAttribute? attribute = member.GetCustomAttribute<ConverterAttribute>(inherit: true);
        return attribute is not null
            ? options.InstantiateConverter(attribute.ConverterType, memberType)
            : options.GetConverter(memberType);
    }

    /// <summary>
    /// Chooses the constructor used to instantiate the type during deserialization.
    /// </summary>
    /// <param name="type">The type to construct.</param>
    /// <returns>The chosen constructor, or <see langword="null" /> when a parameterless construction applies.</returns>
    private static ConstructorInfo? ChooseConstructor(Type type)
    {
        ConstructorInfo[] constructors = type.GetConstructors(MemberFlags);

        ConstructorInfo? attributed = Array.Find(constructors, static c => c.IsDefined(typeof(ConstructorAttribute), inherit: false));
        if (attributed is not null)
            return attributed;

        ConstructorInfo? parameterless = Array.Find(constructors, static c => c.GetParameters().Length == 0);
        if (parameterless is not null || type.IsValueType)
            return parameterless;

        if (constructors.Length == 0)
            return null;

        ConstructorInfo best = constructors[0];
        foreach (ConstructorInfo candidate in constructors)
        {
            if (candidate.GetParameters().Length > best.GetParameters().Length)
                best = candidate;
        }

        return best;
    }

    /// <summary>
    /// Binds constructor parameters to drafts by matching the parameter name to a member's CLR name,
    /// case-insensitively.
    /// </summary>
    /// <param name="drafts">The property drafts.</param>
    /// <param name="parameters">The chosen constructor's parameters.</param>
    private static void BindConstructorParameters(List<Draft> drafts, ParameterInfo[] parameters)
    {
        for (int i = 0; i < parameters.Length; i++)
        {
            ParameterInfo parameter = parameters[i];
            Draft? match = drafts.Find(draft => string.Equals(draft.Member.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
            if (match is null)
                continue;

            match.ConstructorParameterIndex = i;
            match.DefaultValue = parameter.HasDefaultValue ? parameter.DefaultValue : DefaultOf(parameter.ParameterType);
            match.RequiredByConstructor = !parameter.HasDefaultValue;
        }
    }

    /// <summary>
    /// Returns the default value of the specified type as a boxed object.
    /// </summary>
    /// <param name="type">The type whose default value is produced.</param>
    /// <returns>The boxed default value; <see langword="null" /> for reference types.</returns>
    private static object? DefaultOf(Type type) =>
        type.IsValueType ? Activator.CreateInstance(type) : null;

    /// <summary>
    /// Holds the intermediate state for a single member while metadata is resolved, before constructor binding is
    /// known.
    /// </summary>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class Draft
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Draft" /> class.
        /// </summary>
        /// <param name="member">The reflected property or field.</param>
        /// <param name="wireName">The resolved wire name.</param>
        /// <param name="converter">The resolved converter.</param>
        /// <param name="conditionalIgnore">The conditional-ignore setting, or <see langword="null" />.</param>
        /// <param name="creationHandling">
        /// The member-level object-creation handling, or <see langword="null" />.
        /// </param>
        /// <param name="order">The write order.</param>
        /// <param name="requiredByAttribute">Whether the member is marked <see langword="required" />.</param>
        /// <param name="included">
        /// Whether the member is opted into binding through non-public accessors by <see cref="IncludeAttribute" />.
        /// </param>
        /// <param name="declarationIndex">The declaration order index.</param>
        internal Draft(
            MemberInfo member,
            string wireName,
            FormatConverter converter,
            IgnoreCondition? conditionalIgnore,
            ObjectCreationHandling? creationHandling,
            int order,
            bool requiredByAttribute,
            bool included,
            int declarationIndex)
        {
            Member = member;
            WireName = wireName;
            Converter = converter;
            ConditionalIgnore = conditionalIgnore;
            CreationHandling = creationHandling;
            Order = order;
            RequiredByAttribute = requiredByAttribute;
            Included = included;
            DeclarationIndex = declarationIndex;
            ConstructorParameterIndex = -1;
        }

        /// <summary>
        /// Gets the reflected property or field.
        /// </summary>
        /// <value>The member.</value>
        internal MemberInfo Member { get; }

        /// <summary>
        /// Gets the resolved wire name.
        /// </summary>
        /// <value>The wire name.</value>
        internal string WireName { get; }

        /// <summary>
        /// Gets the resolved converter.
        /// </summary>
        /// <value>The converter.</value>
        internal FormatConverter Converter { get; }

        /// <summary>
        /// Gets the conditional-ignore setting, or <see langword="null" />.
        /// </summary>
        /// <value>The conditional-ignore setting.</value>
        internal IgnoreCondition? ConditionalIgnore { get; }

        /// <summary>
        /// Gets the member-level object-creation handling, or <see langword="null" />.
        /// </summary>
        /// <value>The member-level object-creation handling.</value>
        internal ObjectCreationHandling? CreationHandling { get; }

        /// <summary>
        /// Gets the write order.
        /// </summary>
        /// <value>The order.</value>
        internal int Order { get; }

        /// <summary>
        /// Gets a value indicating whether the member is marked <see langword="required" />.
        /// </summary>
        /// <value><see langword="true" /> when required by attribute.</value>
        internal bool RequiredByAttribute { get; }

        /// <summary>
        /// Gets a value indicating whether the member is opted into binding through non-public accessors by
        /// <see cref="IncludeAttribute" />.
        /// </summary>
        /// <value><see langword="true" /> when opted in.</value>
        internal bool Included { get; }

        /// <summary>
        /// Gets the declaration order index.
        /// </summary>
        /// <value>The declaration index.</value>
        internal int DeclarationIndex { get; }

        /// <summary>
        /// Gets or sets the bound constructor parameter index, or -1.
        /// </summary>
        /// <value>The constructor parameter index.</value>
        internal int ConstructorParameterIndex { get; set; }

        /// <summary>
        /// Gets or sets the default value supplied when the member binds to an absent constructor parameter.
        /// </summary>
        /// <value>The default value.</value>
        internal object? DefaultValue { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the member's constructor parameter has no default.
        /// </summary>
        /// <value><see langword="true" /> when required by the constructor.</value>
        internal bool RequiredByConstructor { get; set; }

        /// <summary>
        /// Produces the immutable <see cref="PropertyMetadata" /> from this draft.
        /// </summary>
        /// <returns>The resolved member metadata.</returns>
        internal PropertyMetadata ToMetadata() =>
            new(
                Member,
                WireName,
                Converter,
                ConditionalIgnore,
                Order,
                ConstructorParameterIndex,
                RequiredByAttribute || RequiredByConstructor,
                DefaultValue,
                Included)
            {
                CreationHandling = CreationHandling,
            };
    }
}
