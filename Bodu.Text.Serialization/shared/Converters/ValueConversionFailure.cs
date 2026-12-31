// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ValueConversionFailure.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
using Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
using Bodu.Text.Yaml.Serialization.Metadata;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Creates the binding failure reported when a value the serializer has read cannot be converted to the type it is
/// bound to: the type of the member, element, or entry it was read for, or the type of the constructor parameter a
/// member's value is passed to.
/// </summary>
/// <remarks>
/// <para>
/// A converter with no typed form for the type it reads, one that claims the type through <c>CanConvert</c> while
/// deriving from the format's generic converter of another type, returns the value as an <see cref="object" />, which
/// the serializer casts; a value of another type, or <see langword="null" /> where a value type that is not nullable is
/// expected, cannot be cast. A member's value can also be of a type the constructor parameter it is bound to does not
/// take. Either is reported as the format's serialization exception, naming the type the value cannot be converted to,
/// with the <see cref="InvalidCastException" /> of the cast, when there is one, as its inner exception.
/// </para>
/// <para>
/// A failure found as the value is read is positioned where it was read, and the path segment of the member, element,
/// or entry is added as for any other failure of the value. A failure found once the members of an object have been
/// read, as the object is constructed or a populated member is assigned, is not positioned where the value was read: it
/// takes the position, if any, that an enclosing converter gives any failure binding the object. Its path starts with
/// the member's wire name, which is not the key as the document spells it when the key matched the member ignoring
/// case. Bencode reports an offset rather than a path, so a Bencode failure found then has neither.
/// </para>
/// </remarks>
internal static class ValueConversionFailure
{
    /// <summary>
    /// Creates the failure of a value that has just been read, positioned on the token the reader is on.
    /// </summary>
    /// <param name="reader">The reader, on the last token of the value.</param>
    /// <param name="type">The type the value cannot be converted to.</param>
    /// <param name="innerException">
    /// The failure of the cast, or <see langword="null" /> when the value is <see langword="null" />, which a value
    /// type that is not nullable cannot take.
    /// </param>
    /// <returns>The exception to throw.</returns>
    internal static FormatSerializationException Create(ref FormatReader reader, Type type, Exception? innerException)
    {
#if BENCODE
        return new FormatSerializationException(FormatMessage(type), reader.TokenStartIndex, innerException);
#else
        var exception = new FormatSerializationException(FormatMessage(type), innerException);
        reader.StampPosition(exception);
        return exception;
#endif
    }

    /// <summary>
    /// Creates the failure of a member's value found once the members of its object have been read, when the object is
    /// constructed or the member is assigned.
    /// </summary>
    /// <param name="property">The member whose value cannot be converted.</param>
    /// <param name="type">
    /// The type the value cannot be converted to: the member's, or that of the constructor parameter the member is
    /// bound to.
    /// </param>
    /// <param name="innerException">The failure of the cast.</param>
    /// <returns>
    /// The exception to throw, whose path is the member's wire name, except in Bencode, which reports no path.
    /// </returns>
    internal static FormatSerializationException Create(PropertyMetadata property, Type type, Exception innerException) =>
#if BENCODE
        new(FormatMessage(type), innerException);
#else
        new(FormatMessage(type), innerException) { Path = property.WireName };
#endif

    /// <summary>
    /// Creates the failure of a collection that does not take the elements read for it.
    /// </summary>
    /// <param name="type">The collection type.</param>
    /// <param name="innerException">The failure of the collection.</param>
    /// <returns>The exception to throw, which a caller that knows where the value is adds the place to.</returns>
    internal static FormatSerializationException Create(Type type, ArgumentException innerException) =>
        new(FormatMessage(type), innerException);

    /// <summary>
    /// Formats the message that names the type a value cannot be converted to.
    /// </summary>
    /// <param name="type">The type the value cannot be converted to.</param>
    /// <returns>The message.</returns>
    private static string FormatMessage(Type type) =>
#if YAML
        string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_YamlValueConversion, type);
#else
        string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_ValueConversion, type);
#endif
}
