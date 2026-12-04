// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TypeMetadata.AssignmentPlan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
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

internal sealed partial class TypeMetadata
{
    /// <summary>
    /// Lists, in write order, the members whose read value is assigned once an instance of the type is constructed, and
    /// whether each is read into the value it already holds, under one serializer-wide object-creation handling.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A member bound to a parameter of a parameterized constructor is left out, since its value was passed to the
    /// constructor. A member whose effective handling, its own, then the type's, then the serializer-wide one, is
    /// <see cref="ObjectCreationHandling.Populate" /> is assigned through the population paths; any other member is
    /// listed only when it can be set. A member is assigned only when it was read.
    /// </para>
    /// <para>
    /// When no member is assigned through the population paths, the plan is also compiled into
    /// <see cref="Assignment" />, one delegate that assigns every listed member that was read, in the same order and
    /// through the same conversions as assigning each in turn, so that an object's members are assigned in one call.
    /// </para>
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
            Assignment = _members.Length == 0 || populates.Contains(true) ? null : CompileAssignment(metadata.Type, _members);
        }

        /// <summary>
        /// Gets the serializer-wide object-creation handling the plan was made for.
        /// </summary>
        /// <value>The serializer-wide object-creation handling.</value>
        internal ObjectCreationHandling PreferredHandling { get; }

        /// <summary>
        /// Gets the delegate that assigns every listed member that was read, given the instance and a member buffer's
        /// generation of each member, the generation of the object being read, bytes and references, as
        /// <see cref="MemberBuffer.Assign" /> passes them.
        /// </summary>
        /// <value>
        /// The compiled assignment, or <see langword="null" /> when the plan lists no member or a member assigned
        /// through the population paths, which are then assigned in turn.
        /// </value>
        internal Action<object, int[], int, byte[], object?[]>? Assignment { get; }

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

        /// <summary>
        /// Compiles the assignment of the listed members, each when it was read, in order.
        /// </summary>
        /// <param name="type">The type whose members are assigned.</param>
        /// <param name="members">The members assigned, in write order, each of which can be set.</param>
        /// <returns>The compiled assignment.</returns>
        /// <remarks>
        /// The instance of a reference type is cast to the type once, which every member's declaring type is or is a
        /// base of; an instance of a value type is unboxed in place for each member, so the members are assigned on the
        /// box, as each member's own setter assigns them. Compiled expression trees fall back to the expression
        /// interpreter where runtime code generation is unavailable.
        /// </remarks>
        private static Action<object, int[], int, byte[], object?[]> CompileAssignment(Type type, PropertyMetadata[] members)
        {
            ParameterExpression target = Expression.Parameter(typeof(object), "target");
            ParameterExpression present = Expression.Parameter(typeof(int[]), "present");
            ParameterExpression generation = Expression.Parameter(typeof(int), "generation");
            ParameterExpression raw = Expression.Parameter(typeof(byte[]), "raw");
            ParameterExpression references = Expression.Parameter(typeof(object?[]), "references");

            var variables = new List<ParameterExpression>(1);
            var statements = new List<Expression>(members.Length + 1);
            Expression instance;
            if (type.IsValueType)
            {
                instance = Expression.Unbox(target, type);
            }
            else
            {
                ParameterExpression typed = Expression.Variable(type, "instance");
                variables.Add(typed);
                statements.Add(Expression.Assign(typed, Expression.Convert(target, type)));
                instance = typed;
            }

            foreach (PropertyMetadata member in members)
                statements.Add(member.CreateAssignmentExpression(instance, present, generation, raw, references));

            return Expression.Lambda<Action<object, int[], int, byte[], object?[]>>(
                Expression.Block(variables, statements), target, present, generation, raw, references).Compile();
        }
    }
}
