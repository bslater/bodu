// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TypeMetadata.Binding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;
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

// What reading an object of the type needs beyond its members: the layout of the buffer that holds its members while
// it is read (a slot per member for whether it was read and for a value held as a reference, and an offset in the
// buffer's bytes for each value held as its bytes), the members it requires, and the plan by which the read members
// are assigned.
internal sealed partial class TypeMetadata
{
    /// <summary>The alignment of each member value held as its bytes, which keeps every value of eight bytes or fewer on a boundary of its own size.</summary>
    private const int RawAlignment = 8;

    /// <summary>The method of <see cref="MemberBuffer" /> that tells whether a member was read, which the construction plan calls for each bound parameter.</summary>
    private static readonly MethodInfo s_isPresent =
        typeof(MemberBuffer).GetMethod(nameof(MemberBuffer.IsPresent), BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>The members that must be present in the input, in write order.</summary>
    private PropertyMetadata[] _requiredProperties = [];

    /// <summary>The plan by which the read members were last assigned, for the serializer-wide object-creation handling it was made for, or <see langword="null" /> before the type is first read.</summary>
    private AssignmentPlan? _assignmentPlan;

    /// <summary>
    /// Gets the number of bytes the values a <see cref="MemberBuffer" /> holds as their bytes take for one object of
    /// the type.
    /// </summary>
    /// <value>
    /// The length of the buffer's bytes the type requires, zero when it holds every value as a reference.
    /// </value>
    internal int RawLength { get; private set; }

    /// <summary>
    /// Gets the members that must be present in the input, in write order, which is the order in which a missing one is
    /// reported.
    /// </summary>
    /// <value>The required members.</value>
    internal ReadOnlySpan<PropertyMetadata> RequiredProperties => _requiredProperties;

    /// <summary>
    /// Gets a value indicating whether an instance the members of the type are bound to can implement
    /// <see cref="IOnDeserializing" />, so that binding must test it.
    /// </summary>
    /// <value>
    /// <see langword="false" /> when the type is sealed or a value type, so that every instance bound is of the type
    /// itself, and the type does not implement the interface; otherwise <see langword="true" />.
    /// </value>
    internal bool MayBeDeserializing { get; private set; }

    /// <summary>
    /// Gets a value indicating whether an instance the members of the type are bound to can implement
    /// <see cref="IOnDeserialized" />, so that binding must test it.
    /// </summary>
    /// <value>
    /// <see langword="false" /> when the type is sealed or a value type, so that every instance bound is of the type
    /// itself, and the type does not implement the interface; otherwise <see langword="true" />.
    /// </value>
    internal bool MayBeDeserialized { get; private set; }

    /// <summary>
    /// Gets the plan by which the members read for an object of the type are assigned, under a serializer-wide
    /// object-creation handling.
    /// </summary>
    /// <param name="preferredHandling">The serializer-wide object-creation handling.</param>
    /// <returns>The assignment plan.</returns>
    /// <remarks>
    /// The plan depends only on the type, its members and <paramref name="preferredHandling" />, so it is made once and
    /// kept; a plan made for another handling is replaced. Two threads that make it at once make the same plan.
    /// </remarks>
    internal AssignmentPlan GetAssignmentPlan(ObjectCreationHandling preferredHandling)
    {
        AssignmentPlan? plan = Volatile.Read(ref _assignmentPlan);
        if (plan is null || plan.PreferredHandling != preferredHandling)
        {
            plan = new AssignmentPlan(this, preferredHandling);
            Volatile.Write(ref _assignmentPlan, plan);
        }

        return plan;
    }

    /// <summary>
    /// Lays out what reading an object of the type needs: the offset of each member whose value a member buffer holds
    /// as its bytes, in member order, the length of those bytes, the members that must be present, and whether a bound
    /// instance can implement the deserialization callbacks.
    /// </summary>
    /// <param name="properties">The serializable members, in write order.</param>
    private void InitializeReading(PropertyMetadata[] properties)
    {
        int length = 0;
        foreach (PropertyMetadata property in properties)
        {
            int size = property.RawLength;
            if (size == 0)
                continue;

            property.RawOffset = length;
            length += (size + RawAlignment - 1) & -RawAlignment;
        }

        RawLength = length;
        _requiredProperties = Array.FindAll(properties, static property => property.IsRequired);

        // A sealed type or a value type is the runtime type of every instance bound, a populated one included, so
        // whether it implements a callback is known here; an instance of any other type may be of a derived type.
        bool exact = Type.IsSealed || Type.IsValueType;
        MayBeDeserializing = !exact || typeof(IOnDeserializing).IsAssignableFrom(Type);
        MayBeDeserialized = !exact || typeof(IOnDeserialized).IsAssignableFrom(Type);
    }
}
