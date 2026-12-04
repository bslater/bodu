// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Verifies the internal surface of the TOML <see cref="ObjectConverter{T}" /> that the serializer's tests reach only
/// through deserialization: which types and documents the flat read reads, and how it decides when to try.
/// </summary>
[TestClass]
public sealed partial class ObjectConverterTests
{
    /// <summary>
    /// Returns options that have read <typeparamref name="T" /> once, so that its converter and metadata are resolved.
    /// </summary>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="options">Options that have not read the type, or <see langword="null" /> for new default options.</param>
    /// <returns>The options.</returns>
    private static TomlSerializerOptions Warm<T>(TomlSerializerOptions? options = null)
    {
        options ??= new TomlSerializerOptions();
        _ = TomlSerializer.Deserialize<T>(string.Empty, options);
        return options;
    }

    /// <summary>
    /// A type every member of which a built-in scalar converter reads.
    /// </summary>
    public sealed class Scalars
    {
        /// <summary>Gets or sets a string.</summary>
        public string? Name { get; set; }

        /// <summary>Gets or sets an integer.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets a nullable integer.</summary>
        public int? Maybe { get; set; }
    }

    /// <summary>
    /// A type whose one member is a nullable integer, read through the converter the options resolve for an integer.
    /// </summary>
    public sealed class NullableOnly
    {
        /// <summary>Gets or sets a nullable integer.</summary>
        public int? Maybe { get; set; }
    }

    /// <summary>
    /// A type with a member that is a list, which no scalar converter reads.
    /// </summary>
    public sealed class WithList
    {
        /// <summary>Gets or sets an integer.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets a list.</summary>
        public List<int>? Items { get; set; }
    }

    /// <summary>
    /// A type with a member that is an object.
    /// </summary>
    public sealed class WithObject
    {
        /// <summary>Gets or sets an integer.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets an object.</summary>
        public Scalars? Inner { get; set; }
    }

    /// <summary>
    /// A type with a member typed as <see cref="object" />.
    /// </summary>
    public sealed class WithAnything
    {
        /// <summary>Gets or sets an integer.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets any value.</summary>
        public object? Anything { get; set; }
    }

    /// <summary>
    /// A type with an extension-data member.
    /// </summary>
    public sealed class WithExtensionData
    {
        /// <summary>Gets or sets an integer.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets the entries no member matches.</summary>
        [ExtensionData]
        public Dictionary<string, TomlNode?>? Extra { get; set; }
    }

    /// <summary>
    /// A type with a member read by a converter of the caller's.
    /// </summary>
    public sealed class WithCustomConverter
    {
        /// <summary>Gets or sets an integer.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets an integer read by a converter of the caller's.</summary>
        [Converter(typeof(DoublingConverter))]
        public int Doubled { get; set; }
    }

    /// <summary>
    /// A type read by a converter of the caller's.
    /// </summary>
    [Converter(typeof(PointConverter))]
    public sealed class ConvertedPoint
    {
        /// <summary>Gets or sets an integer.</summary>
        public int X { get; set; }
    }

    /// <summary>
    /// Reads an integer as twice its value.
    /// </summary>
    public sealed class DoublingConverter
        : TomlConverter<int>
    {
        /// <inheritdoc />
        public override int Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            (int)reader.GetInt64() * 2;

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, int value, TomlSerializerOptions options) =>
            writer.WriteInteger(value / 2);
    }

    /// <summary>
    /// Reads a <see cref="ConvertedPoint" /> from a table of one member.
    /// </summary>
    public sealed class PointConverter
        : TomlConverter<ConvertedPoint>
    {
        /// <inheritdoc />
        public override ConvertedPoint Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options)
        {
            var point = new ConvertedPoint();
            while (reader.Read() && reader.TokenType != TomlTokenType.EndTable)
            {
                _ = reader.Read();
                point.X = (int)reader.GetInt64();
            }

            return point;
        }

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, ConvertedPoint value, TomlSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
