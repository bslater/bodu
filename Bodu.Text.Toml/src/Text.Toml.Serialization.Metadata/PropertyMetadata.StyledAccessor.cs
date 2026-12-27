// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.StyledAccessor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Toml.Serialization.Converters;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization.Metadata;

internal sealed partial class PropertyMetadata
{
    /// <summary>
    /// Reads and writes a member of type <typeparamref name="TValue" /> that has a <see cref="TomlStyleAttribute" />.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private sealed class StyledAccessor<TValue>
        : Accessor
    {
        /// <summary>The compiled member reader.</summary>
        private readonly Func<object, TValue> _getter;

        /// <summary>The member's converter, with its typed form.</summary>
        private readonly TypedConverter<TValue> _converter;

        /// <summary>The member's style.</summary>
        private readonly TomlStyleAttribute _style;

        /// <summary>
        /// Initializes a new instance of the <see cref="StyledAccessor{TValue}" /> class.
        /// </summary>
        /// <param name="property">The member, whose converter handles its value.</param>
        /// <param name="style">The member's style.</param>
        public StyledAccessor(PropertyMetadata property, TomlStyleAttribute style)
        {
            _getter = MemberEmitter.CreateGetter<TValue>(property.Member);
            _converter = new TypedConverter<TValue>(property.Converter);
            _style = style;
        }

        /// <inheritdoc />
        internal override object? GetValue(object target) =>
            _getter(target);

        /// <inheritdoc />
        internal override bool WriteMember(PropertyMetadata property, Utf8TomlWriter writer, object owner, TomlSerializerOptions options)
        {
            TValue value = _getter(owner);
            if (Accessor<TValue>.IsOmitted(property, value, options))
                return false;

            writer.WritePropertyName(property.WireName);
            Utf8TomlWriter.StylePosition start = writer.BeginStyle(_style);
            _converter.Write(writer, value, options);
            if (writer.WriteStack is { HasFailure: true } state)
                state.PrependPath(property.WireName);
            else
                writer.EndStyle(_style, start);

            return true;
        }
    }
}
