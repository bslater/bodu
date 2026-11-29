// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TypeMetadata.AssignmentPlan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Serialization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Metadata;
#endif

internal sealed partial class TypeMetadata
{
    /// <summary>
    /// Lists, in write order, the members whose read value is assigned once an instance of the type is constructed, and
    /// whether each is read into the value it already holds, under one serializer-wide object-creation handling.
    /// </summary>
    /// <remarks>
    /// A member bound to a parameter of a parameterized constructor is left out, since its value was passed to the
    /// constructor. A member whose effective handling, its own, then the type's, then the serializer-wide one, is
    /// <see cref="ObjectCreationHandling.Populate" /> is assigned through the population paths; any other member is
    /// listed only when it can be set. A member is assigned only when it was read.
    /// </remarks>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    internal sealed class AssignmentPlan
    {
        /// <summary>The members assigned, in write order.</summary>
        private readonly PropertyMetadata[] _members;

        /// <summary>Whether each member in <see cref="_members" /> is assigned under <see cref="ObjectCreationHandling.Populate" />.</summary>
        private readonly bool[] _populates;

        /// <summary>
        /// Initializes a new instance of the <see cref="AssignmentPlan" /> class.
        /// </summary>
        /// <param name="metadata">The metadata of the type whose members are assigned.</param>
        /// <param name="preferredHandling">The serializer-wide object-creation handling.</param>
        internal AssignmentPlan(TypeMetadata metadata, ObjectCreationHandling preferredHandling)
        {
            PreferredHandling = preferredHandling;

            var members = new List<PropertyMetadata>(metadata.PropertyCount);
            var populates = new List<bool>(metadata.PropertyCount);
            bool skipConstructorBound = metadata.UsesParameterizedConstructor;
            foreach (PropertyMetadata property in metadata.Properties)
            {
                if (skipConstructorBound && property.ConstructorParameterIndex >= 0)
                    continue;

                ObjectCreationHandling handling = property.CreationHandling ?? metadata.CreationHandling ?? preferredHandling;
                if (handling != ObjectCreationHandling.Populate && !property.CanSet)
                    continue;

                members.Add(property);
                populates.Add(handling == ObjectCreationHandling.Populate);
            }

            _members = [.. members];
            _populates = [.. populates];
        }

        /// <summary>
        /// Gets the serializer-wide object-creation handling the plan was made for.
        /// </summary>
        /// <value>The serializer-wide object-creation handling.</value>
        internal ObjectCreationHandling PreferredHandling { get; }

        /// <summary>
        /// Gets the members assigned, in write order.
        /// </summary>
        /// <value>The members.</value>
        internal ReadOnlySpan<PropertyMetadata> Members => _members;

        /// <summary>
        /// Gets whether each member in <see cref="Members" /> is assigned under
        /// <see cref="ObjectCreationHandling.Populate" />, at the same index.
        /// </summary>
        /// <value>The flags, one per member.</value>
        internal ReadOnlySpan<bool> Populates => _populates;
    }
}
