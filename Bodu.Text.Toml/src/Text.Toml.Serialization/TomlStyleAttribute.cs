// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlStyleAttribute.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Specifies the form a property or field is written in where TOML has more than one: the base of its integers, the
/// form of its strings, and whether its tables are written inline.
/// </summary>
/// <remarks>
/// <para>
/// The attribute controls only how the member is written, and reading accepts every form. It applies to the member's
/// value and everything in it, so the elements of an array and the members of an object take the style too, unless one
/// of those members has a style of its own.
/// </para>
/// <para>
/// A value that the form cannot hold is written in one that can: a negative integer in decimal, and a string that a
/// literal string cannot hold in quotation marks. Members without the attribute are written as if no member had it. The
/// attribute has no effect on the member that holds extension data, whose entries are written as members of the object
/// itself.
/// </para>
/// <para>
/// <see cref="TomlSerializerOptions.Layout" /> applies to the document as a whole, and leaves a value written in one of
/// these forms as it is.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// public sealed class Service
/// {
///     [TomlStyle(IntegerFormat = TomlIntegerFormat.Octal)]
///     public int Mode { get; set; } = 493;
///
///     [TomlStyle(StringStyle = TomlStringStyle.Literal)]
///     public string Root { get; set; } = @"C:\srv";
///
///     [TomlStyle(Inline = true)]
///     public Limits Limits { get; set; } = new() { Cpu = 4, Memory = 8192 };
/// }
///
/// string toml = TomlSerializer.Serialize(new Service());
/// // Mode = 0o755
/// // Root = 'C:\srv'
/// // Limits = { Cpu = 4, Memory = 8192 }
///]]>
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
public sealed class TomlStyleAttribute
    : SerializationAttribute
{
    /// <summary>The base the integers are written in.</summary>
    private TomlIntegerFormat _integerFormat;

    /// <summary>The form the strings are written in.</summary>
    private TomlStringStyle _stringStyle;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlStyleAttribute" /> class.
    /// </summary>
    public TomlStyleAttribute()
    {
    }

    /// <summary>
    /// Gets or sets the base the member's integers are written in.
    /// </summary>
    /// <value>The base; the default is <see cref="TomlIntegerFormat.Decimal" />.</value>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is undefined.</exception>
    public TomlIntegerFormat IntegerFormat
    {
        get => _integerFormat;
        set
        {
            ThrowHelper.ThrowIfEnumValueIsUndefined(value);
            _integerFormat = value;
        }
    }

    /// <summary>
    /// Gets or sets the form the member's strings are written in.
    /// </summary>
    /// <value>The form; the default is <see cref="TomlStringStyle.Basic" />.</value>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is undefined.</exception>
    public TomlStringStyle StringStyle
    {
        get => _stringStyle;
        set
        {
            ThrowHelper.ThrowIfEnumValueIsUndefined(value);
            _stringStyle = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the member is written on one line, with its tables inline.
    /// </summary>
    /// <value>
    /// <see langword="true" /> to write an object or dictionary as <c>key = { a = 1 }</c> and a list of them as
    /// <c>key = [{ a = 1 }, { a = 2 }]</c>; <see langword="false" />, the default, to write them as sections.
    /// </value>
    /// <remarks>
    /// The setting has no effect on a member that holds no table, which is on one line already.
    /// </remarks>
    public bool Inline { get; set; }
}
