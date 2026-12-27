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
        List<FieldInfo> fields = [.. type.GetFields(MemberFlags)];
        if (!options.IncludeFields)
            fields.RemoveAll(static field => !field.IsDefined(typeof(IncludeAttribute), inherit: true));

        Dictionary<string, Type> nearestDeclaringTypes = GetNearestDeclaringTypes(properties, fields);

        List<Draft> drafts = [];
        PropertyMetadata? extensionData = null;
        foreach (PropertyInfo property in properties)
        {
            if (property.DeclaringType == nearestDeclaringTypes[property.Name])
                AddDraft(drafts, ref extensionData, type, property, property.PropertyType, namingPolicy, options);
        }

        foreach (FieldInfo field in fields)
        {
            if (field.DeclaringType == nearestDeclaringTypes[field.Name])
                AddDraft(drafts, ref extensionData, type, field, field.FieldType, namingPolicy, options);
        }

        ConstructorInfo? constructor = ChooseConstructor(type);
        ParameterInfo[] parameters = constructor?.GetParameters() ?? [];
        BindConstructorParameters(drafts, parameters);

        SortByOrder(drafts);
        PropertyMetadata[] ordered = [.. drafts.ConvertAll(static draft => draft.ToMetadata())];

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
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (PropertyInfo property in properties)
            names.Add(property.Name);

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
        foreach (PropertyInfo property in properties)
            AddNearest(nearest, property);

        foreach (FieldInfo field in fields)
            AddNearest(nearest, field);

        return nearest;
    }

    /// <summary>
    /// Records the type that declares a member as the nearest one that declares its name, when it is.
    /// </summary>
    /// <param name="nearest">The declaring type of the most derived declaration found so far of each name.</param>
    /// <param name="member">The property or field.</param>
    private static void AddNearest(Dictionary<string, Type> nearest, MemberInfo member)
    {
        Type declaringType = member.DeclaringType!;
        if (!nearest.TryGetValue(member.Name, out Type? current) || declaringType.IsSubclassOf(current))
            nearest[member.Name] = declaringType;
    }

    /// <summary>
    /// Adds the draft of a property or field to the drafts, or keeps it as the type's extension-data member, unless the
    /// member is always ignored.
    /// </summary>
    /// <param name="drafts">The drafts of the members in declaration order.</param>
    /// <param name="extensionData">The extension-data member of the type, once it has been found.</param>
    /// <param name="type">The type being resolved.</param>
    /// <param name="member">The property or field.</param>
    /// <param name="memberType">The declared type of the member.</param>
    /// <param name="namingPolicy">The naming policy of the type, or <see langword="null" /> for none.</param>
    /// <param name="options">The serializer options.</param>
    private static void AddDraft(
        List<Draft> drafts,
        ref PropertyMetadata? extensionData,
        Type type,
        MemberInfo member,
        Type memberType,
        NamingPolicy? namingPolicy,
        FormatOptions options)
    {
        bool included = member.IsDefined(typeof(IncludeAttribute), inherit: true);
        IgnoreAttribute? ignore = member.GetCustomAttribute<IgnoreAttribute>(inherit: true);
        if (ignore is not null && ignore.Condition == IgnoreCondition.Always)
            return;

        FormatConverter converter = ResolveMemberConverter(member, memberType, options);
        int order = member.GetCustomAttribute<PropertyOrderAttribute>(inherit: true)?.Order ?? 0;
        IgnoreCondition? conditional = ignore?.Condition;
        ObjectCreationHandling? creationHandling = member.GetCustomAttribute<ObjectCreationHandlingAttribute>(inherit: true)?.Handling;
        bool requiredByAttribute = member.IsDefined(typeof(RequiredMemberAttribute), inherit: false)
            || member.IsDefined(typeof(RequiredAttribute), inherit: false);

        if (member.IsDefined(typeof(ExtensionDataAttribute), inherit: true))
        {
            ThrowIfExtensionDataInvalid(extensionData, type, member, memberType);
            extensionData = new Draft(member, member.Name, converter, conditional, creationHandling, order, requiredByAttribute, included).ToMetadata();
            return;
        }

        string wireName = member.GetCustomAttribute<PropertyNameAttribute>(inherit: true)?.Name
            ?? namingPolicy?.ConvertName(member.Name)
            ?? member.Name;

        drafts.Add(new Draft(member, wireName, converter, conditional, creationHandling, order, requiredByAttribute, included));
    }

    /// <summary>
    /// Throws when a member cannot be the type's extension-data member, because the type already has one or the member
    /// is of an unsupported type.
    /// </summary>
    /// <param name="existing">
    /// The type's extension-data member found so far, or <see langword="null" /> for none.
    /// </param>
    /// <param name="type">The type being resolved.</param>
    /// <param name="member">The property or field marked as the extension-data member.</param>
    /// <param name="memberType">The declared type of the member.</param>
    /// <remarks>
    /// YAML reports the failure as a <c>YamlSerializationException</c>, and the other formats as an
    /// <see cref="InvalidOperationException" />.
    /// </remarks>
    private static void ThrowIfExtensionDataInvalid(PropertyMetadata? existing, Type type, MemberInfo member, Type memberType)
    {
#if YAML
        if (existing is not null)
            throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlMultipleExtensionData, type));

        if (!IsSupportedExtensionDataType(memberType))
            throw new FormatSerializationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlExtensionDataType, member.Name, type));
#else
        if (existing is not null)
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_MultipleExtensionData, type));

        if (!IsSupportedExtensionDataType(memberType))
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_ExtensionDataType, member.Name, type));
#endif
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
    /// Determines whether a type that enumerates has a member through which reading could give it a value, and so is a
    /// model rather than a collection described by its elements alone.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="options">
    /// The serializer options, which say whether fields are included and members populated.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the type has a member that can be set, that its constructor sets, that is
    /// populated, or that carries one of the serializer's attributes, which say how it is mapped; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A member the framework declares, such as the capacity a list inherits, belongs to the collection and does not
    /// count. No converter is resolved, so a member of a type with none does not fail the test.
    /// </remarks>
    internal static bool HasBindableMember(Type type, FormatOptions options)
    {
        foreach (FieldInfo field in type.GetFields(MemberFlags))
        {
            if (!field.IsInitOnly && (options.IncludeFields || field.IsDefined(typeof(IncludeAttribute), inherit: true)))
                return true;
        }

        ParameterInfo[] parameters = ChooseConstructor(type)?.GetParameters() ?? [];
        bool populates = (type.GetCustomAttribute<ObjectCreationHandlingAttribute>(inherit: false)?.Handling ?? options.PreferredObjectCreationHandling) == ObjectCreationHandling.Populate;
        foreach (PropertyInfo property in GetCandidateProperties(type))
        {
            if (!IsSurfaced(property) || IsFrameworkType(property.DeclaringType!) || property.GetCustomAttribute<IgnoreAttribute>(inherit: true)?.Condition == IgnoreCondition.Always)
                continue;

            if (property.SetMethod is { IsPublic: true }
                || property.IsDefined(typeof(SerializationAttribute), inherit: true)
                || Array.Exists(parameters, parameter => string.Equals(parameter.Name, property.Name, StringComparison.OrdinalIgnoreCase))
                || (populates && !property.PropertyType.IsValueType && property.PropertyType != typeof(string)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a type is one of the framework's, by its namespace.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true" /> when it is; otherwise <see langword="false" />.</returns>
    private static bool IsFrameworkType(Type type) =>
        type.Namespace is { } name && (name == "System" || name.StartsWith("System.", StringComparison.Ordinal));

    /// <summary>
    /// Chooses the constructor used to instantiate the type during deserialization.
    /// </summary>
    /// <param name="type">The type to construct.</param>
    /// <returns>The chosen constructor, or <see langword="null" /> when a parameterless construction applies.</returns>
    /// <remarks>
    /// A structure is created as its default and its members are then set, unless an attribute names a constructor. A
    /// <see cref="KeyValuePair{TKey, TValue}" /> has no member that can be set, so it is created from its key and its
    /// value.
    /// </remarks>
    private static ConstructorInfo? ChooseConstructor(Type type)
    {
        ConstructorInfo[] constructors = type.GetConstructors(MemberFlags);

        ConstructorInfo? attributed = Array.Find(constructors, static c => c.IsDefined(typeof(ConstructorAttribute), inherit: false));
        if (attributed is not null)
            return attributed;

        ConstructorInfo? parameterless = Array.Find(constructors, static c => c.GetParameters().Length == 0);
        if (parameterless is not null)
            return parameterless;

        if (type.IsValueType && !IsKeyValuePair(type))
            return null;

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
    /// <remarks>
    /// A member bound to a parameter without a default is required. Those of a
    /// <see cref="KeyValuePair{TKey, TValue}" /> are not, since it has no way to give them one: a null value may be
    /// left out when it is written.
    /// </remarks>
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
            match.RequiredByConstructor = !parameter.HasDefaultValue && !IsKeyValuePair(parameter.Member.DeclaringType!);
        }
    }

    /// <summary>
    /// Determines whether a type is a <see cref="KeyValuePair{TKey, TValue}" />.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true" /> when it is; otherwise <see langword="false" />.</returns>
    private static bool IsKeyValuePair(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);

    /// <summary>
    /// Sorts drafts into write order: by the order each member sets, and as declared among members of the same order.
    /// </summary>
    /// <param name="drafts">The drafts, in declaration order.</param>
    /// <remarks>
    /// Most types set no order, so their drafts are already sorted and none is moved. The first sort of a type of
    /// element through <see cref="Enumerable" /> or <see cref="List{T}.Sort()" /> costs more than resolving the type.
    /// </remarks>
    private static void SortByOrder(List<Draft> drafts)
    {
        for (int i = 1; i < drafts.Count; i++)
        {
            Draft draft = drafts[i];
            int position = i;
            for (; position > 0 && drafts[position - 1].Order > draft.Order; position--)
                drafts[position] = drafts[position - 1];

            drafts[position] = draft;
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
        internal Draft(
            MemberInfo member,
            string wireName,
            FormatConverter converter,
            IgnoreCondition? conditionalIgnore,
            ObjectCreationHandling? creationHandling,
            int order,
            bool requiredByAttribute,
            bool included)
        {
            Member = member;
            WireName = wireName;
            Converter = converter;
            ConditionalIgnore = conditionalIgnore;
            CreationHandling = creationHandling;
            Order = order;
            RequiredByAttribute = requiredByAttribute;
            Included = included;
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
