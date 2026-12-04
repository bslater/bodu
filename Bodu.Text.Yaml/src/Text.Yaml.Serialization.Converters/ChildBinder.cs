// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ChildBinder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization.Metadata;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Reads a child value on behalf of a container converter, attaching the child's path segment to any binding failure so
/// the reported <see cref="YamlSerializationException.Path" /> identifies the offending member, index, or key, and the
/// position of the token the failure occurred on when the failure carries none.
/// </summary>
/// <remarks>
/// A conversion failure, a <see cref="FormatException" />, <see cref="OverflowException" />,
/// <see cref="InvalidCastException" />, or <see cref="ArgumentException" />, is wrapped in a
/// <see cref="YamlSerializationException" />. A <see cref="YamlFormatException" />, which reports malformed YAML rather
/// than a value that cannot convert, passes through as it was thrown, as it does from the document's root value.
/// </remarks>
internal static class ChildBinder
{
    /// <summary>
    /// Reads a child value keyed by a member or mapping-key segment.
    /// </summary>
    /// <param name="reader">The reader positioned on the child value's first token.</param>
    /// <param name="converter">The converter for the child's declared type.</param>
    /// <param name="type">The child's declared type.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="segment">The path segment for this child (a member or key name).</param>
    /// <returns>The bound value.</returns>
    /// <exception cref="YamlSerializationException">The child cannot be bound to the target type.</exception>
    internal static object? Read(ref Utf8YamlReader reader, YamlConverter converter, Type type, YamlSerializerOptions options, string segment)
    {
        try
        {
            return converter.ReadAsObject(ref reader, type, options);
        }
        catch (YamlSerializationException ex)
        {
            reader.StampPosition(ex);
            ex.Path = YamlSerializationException.CombinePath(segment, ex.Path);
            throw;
        }
        catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Wrap(ref reader, type, ex, segment);
        }
    }

    /// <summary>
    /// Reads a child value of <typeparamref name="T" /> keyed by a member or mapping-key segment, without boxing it
    /// when the converter has a typed form.
    /// </summary>
    /// <typeparam name="T">The child's declared type.</typeparam>
    /// <param name="reader">The reader positioned on the child value's first token.</param>
    /// <param name="converter">The converter for the child's declared type.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="segment">The path segment for this child (a member or key name).</param>
    /// <returns>The bound value.</returns>
    /// <exception cref="YamlSerializationException">The child cannot be bound to the target type.</exception>
    /// <remarks>
    /// A converter with no typed form returns the value as an <see cref="object" />, which is cast to
    /// <typeparamref name="T" /> inside the binding failure handling, so a value of another type, or
    /// <see langword="null" /> where a value type that is not nullable is expected, is reported with the child's path
    /// segment and position, naming <typeparamref name="T" />.
    /// </remarks>
    internal static T Read<T>(ref Utf8YamlReader reader, in TypedConverter<T> converter, YamlSerializerOptions options, string segment)
    {
        try
        {
            return converter.Read(ref reader, options);
        }
        catch (YamlSerializationException ex)
        {
            reader.StampPosition(ex);
            ex.Path = YamlSerializationException.CombinePath(segment, ex.Path);
            throw;
        }
        catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Wrap(ref reader, typeof(T), ex, segment);
        }
    }

    /// <summary>
    /// Reads a child value of <typeparamref name="T" /> keyed by a sequence index, without boxing it when the converter
    /// has a typed form. The <c>[i]</c> segment text is produced only when a failure occurs.
    /// </summary>
    /// <typeparam name="T">The element's declared type.</typeparam>
    /// <param name="reader">The reader positioned on the child value's first token.</param>
    /// <param name="converter">The converter for the element's declared type.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="index">The zero-based sequence index of this child.</param>
    /// <returns>The bound value.</returns>
    /// <exception cref="YamlSerializationException">The child cannot be bound to the target type.</exception>
    /// <remarks>
    /// A converter with no typed form returns the value as an <see cref="object" />, which is cast to
    /// <typeparamref name="T" /> inside the binding failure handling, so a value of another type, or
    /// <see langword="null" /> where a value type that is not nullable is expected, is reported with the element's path
    /// segment and position, naming <typeparamref name="T" />.
    /// </remarks>
    internal static T Read<T>(ref Utf8YamlReader reader, in TypedConverter<T> converter, YamlSerializerOptions options, int index)
    {
        try
        {
            return converter.Read(ref reader, options);
        }
        catch (YamlSerializationException ex)
        {
            reader.StampPosition(ex);
            ex.Path = YamlSerializationException.CombinePath(IndexSegment(index), ex.Path);
            throw;
        }
        catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Wrap(ref reader, typeof(T), ex, IndexSegment(index));
        }
    }

    /// <summary>
    /// Reads the value of a member into the buffer that holds the members of the object being read, attaching the
    /// member's path segment to any binding failure, as
    /// <see cref="Read(ref Utf8YamlReader, YamlConverter, Type, YamlSerializerOptions, string)" /> does.
    /// </summary>
    /// <param name="reader">The reader positioned on the member value's first token.</param>
    /// <param name="property">The member.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="buffer">The buffer that receives the member's value.</param>
    /// <param name="segment">
    /// The path segment for this child (the member's name as the document spells it), or <see langword="null" /> when
    /// the key was matched on its bytes and not decoded.
    /// </param>
    /// <param name="utf8Segment">
    /// The UTF-8 text of the key, from which a failure decodes the segment when it is not given.
    /// </param>
    /// <exception cref="YamlSerializationException">The child cannot be bound to the member's type.</exception>
    /// <remarks>
    /// <para>
    /// The value is read through the member's converter typed as the member's type when the converter has that form, so
    /// a value-type value is held without boxing; only the converter can throw, so the failures handled are the
    /// converter's, exactly as when the value is read as an object. A converter with no typed form can also return a
    /// value the member cannot take, which is reported as a <see cref="YamlSerializationException" /> positioned where
    /// the value was read, and is given the member's segment as any other failure is.
    /// </para>
    /// <para>
    /// A key's bytes stay valid until the deserialization ends, since the document is parsed before it is read, so a
    /// failure decodes them to the same name the reader would have returned for the key.
    /// </para>
    /// </remarks>
    [RequiresUnreferencedCode(YamlTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(YamlTrimming.RequiresDynamicCodeMessage)]
    internal static void ReadMember(ref Utf8YamlReader reader, PropertyMetadata property, YamlSerializerOptions options, MemberBuffer buffer, string? segment, scoped ReadOnlySpan<byte> utf8Segment)
    {
        try
        {
            property.ReadValue(ref reader, options, buffer);
        }
        catch (YamlSerializationException ex)
        {
            reader.StampPosition(ex);
            ex.Path = YamlSerializationException.CombinePath(segment ?? Encoding.UTF8.GetString(utf8Segment), ex.Path);
            throw;
        }
        catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Wrap(ref reader, property.PropertyType, ex, segment ?? Encoding.UTF8.GetString(utf8Segment));
        }
    }

    /// <summary>
    /// Reads a child mapping into an <see cref="ObjectPopulation" /> for a member populated under
    /// <see cref="Text.Serialization.ObjectCreationHandling.Populate" />, attaching the member's path segment to any
    /// binding failure.
    /// </summary>
    /// <param name="reader">The reader positioned on the child mapping's start token.</param>
    /// <param name="converter">The member's converter.</param>
    /// <param name="type">The member's declared type.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="segment">The path segment for this child (the member's name).</param>
    /// <returns>The members read, ready to be bound to the instance the member holds.</returns>
    /// <exception cref="YamlSerializationException">The child cannot be bound to the member's type.</exception>
    internal static ObjectPopulation ReadPopulation(ref Utf8YamlReader reader, IPopulatingConverter converter, Type type, YamlSerializerOptions options, string segment)
    {
        try
        {
            return converter.ReadPopulation(ref reader, options);
        }
        catch (YamlSerializationException ex)
        {
            reader.StampPosition(ex);
            ex.Path = YamlSerializationException.CombinePath(segment, ex.Path);
            throw;
        }
        catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Wrap(ref reader, type, ex, segment);
        }
    }

    /// <summary>
    /// Reads a child value keyed by a sequence index. The <c>[i]</c> segment text is produced only when a failure
    /// occurs, so the success path allocates nothing for the segment.
    /// </summary>
    /// <param name="reader">The reader positioned on the child value's first token.</param>
    /// <param name="converter">The converter for the element's declared type.</param>
    /// <param name="type">The element's declared type.</param>
    /// <param name="options">The serializer options.</param>
    /// <param name="index">The zero-based sequence index of this child.</param>
    /// <returns>The bound value.</returns>
    /// <exception cref="YamlSerializationException">The child cannot be bound to the target type.</exception>
    internal static object? Read(ref Utf8YamlReader reader, YamlConverter converter, Type type, YamlSerializerOptions options, int index)
    {
        try
        {
            return converter.ReadAsObject(ref reader, type, options);
        }
        catch (YamlSerializationException ex)
        {
            reader.StampPosition(ex);
            ex.Path = YamlSerializationException.CombinePath(IndexSegment(index), ex.Path);
            throw;
        }
        catch (Exception ex) when (ex is (FormatException and not YamlFormatException) or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Wrap(ref reader, type, ex, IndexSegment(index));
        }
    }

    /// <summary>
    /// Wraps a conversion failure of a value in a binding failure carrying the value's path segment and the position of
    /// the token the failure occurred on.
    /// </summary>
    /// <param name="reader">The reader positioned on the token the failure occurred on.</param>
    /// <param name="type">The value's declared type.</param>
    /// <param name="inner">The conversion failure.</param>
    /// <param name="segment">
    /// The path segment for a child value, or <see langword="null" /> for the document's root value, which no key
    /// names.
    /// </param>
    /// <returns>The binding failure to throw.</returns>
    internal static YamlSerializationException Wrap(ref Utf8YamlReader reader, Type type, Exception inner, string? segment)
    {
        var exception = new YamlSerializationException(
            string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlValueConversion, type), inner)
        {
            Path = segment,
        };
        reader.StampPosition(exception);
        return exception;
    }

    /// <summary>
    /// Produces the <c>[i]</c> path segment for a sequence index.
    /// </summary>
    /// <param name="index">The zero-based sequence index.</param>
    /// <returns>The segment text.</returns>
    private static string IndexSegment(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"[{index}]");
}
