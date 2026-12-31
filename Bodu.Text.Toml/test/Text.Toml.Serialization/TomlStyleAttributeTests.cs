// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlStyleAttributeTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlStyleAttribute" /> gives a member the form it asks for, and no other member.
/// </summary>
[TestClass]
public sealed partial class TomlStyleAttributeTests
{
    /// <summary>
    /// Asserts that an object is written as the expected text, whether the serializer writes the document itself or into
    /// a writer that has begun one, and that the text reads back as the same object.
    /// </summary>
    /// <typeparam name="T">The object's type.</typeparam>
    /// <param name="expected">The expected text.</param>
    /// <param name="value">The object.</param>
    /// <param name="options">The options, or <see langword="null" /> for the default ones.</param>
    private static void AssertWrites<T>(string expected, T value, TomlSerializerOptions? options = null)
        where T : class
    {
        Assert.AreEqual(expected, TomlSerializer.Serialize(value, options));
        Assert.AreEqual(expected, TomlSerializer.Serialize(TomlSerializer.Deserialize<T>(expected, options), options));

        // A caller's own writer buffers the document as a tree, where the serializer's renders it.
        options ??= new TomlSerializerOptions();
        var output = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(output, new TomlWriterOptions { Layout = options.Layout });
        ((TomlConverter<T>)options.GetConverter(typeof(T))).Write(writer, value, options);
        Assert.AreEqual(expected, Encoding.UTF8.GetString(output.WrittenSpan));
    }

    /// <summary>
    /// A table of two values.
    /// </summary>
    private sealed class Limits
    {
        /// <summary>
        /// Gets or sets a number.
        /// </summary>
        /// <value>The number.</value>
        public int Cpu { get; set; }

        /// <summary>
        /// Gets or sets a text.
        /// </summary>
        /// <value>The text.</value>
        public string? Name { get; set; }
    }
}
