// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerOptionsTests.GetWriteRootConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="TomlSerializerOptions.GetWriteRootConverter" /> returns the converter
/// <see cref="TomlSerializerOptions.GetConverter" /> returns for each type of document root, however the types the
/// serializer writes alternate and on however many threads, resolving each type once and allocating nothing once each
/// type has been written.
/// </summary>
public partial class TomlSerializerOptionsTests
{
    /// <summary>
    /// The types of document root the tests ask for: an object, a dictionary, and objects a converter attribute and a
    /// registered factory convert.
    /// </summary>
    private static readonly Type[] s_rootTypes = [typeof(RootFirst), typeof(Dictionary<string, int>), typeof(RootByAttribute), typeof(RootByFactory)];

    /// <summary>
    /// Verifies that the converter returned for each type, asked for in an order that alternates and repeats them, is
    /// the one the options resolve for that type, the registered factory creating the converter of its type once, as
    /// the options' cache of converters creates it.
    /// </summary>
    [TestMethod]
    public void GetWriteRootConverter_WhenRootTypesAlternate_ShouldReturnEachTypesConverterAndResolveItOnce()
    {
        TomlSerializerOptions options = CreateRootOptions(out CountingFactory factory);
        options.MakeReadOnly();
        int[] order = [3, 0, 0, 1, 0, 2, 2, 3, 1, 3, 0, 1, 2, 3, 3, 0];

        foreach (int index in order)
        {
            TomlConverter written = options.GetWriteRootConverter(s_rootTypes[index]);
            Assert.AreSame(options.GetConverter(s_rootTypes[index]), written, s_rootTypes[index].Name);
        }

        Assert.AreEqual(1, factory.Created);
    }

    /// <summary>
    /// Verifies that writes alternating between root types on one set of options write each document as a write of
    /// that type alone writes it.
    /// </summary>
    [TestMethod]
    public void GetWriteRootConverter_WhenWritesAlternateRootTypes_ShouldWriteEachDocument()
    {
        TomlSerializerOptions options = CreateRootOptions(out _);
        object[] roots = [new RootFirst { A = 1 }, new Dictionary<string, int> { ["k"] = 2 }, new RootSecond { B = 3 }];
        string[] expected = ["A = 1\n", "k = 2\n", "B = 3\n"];

        for (int round = 0; round < 3; round++)
        {
            for (int i = roots.Length - 1; i >= 0; i--)
            {
                for (int repeat = 0; repeat <= i % 2; repeat++)
                    Assert.AreEqual(expected[i], Serialize(roots[i], options), $"round {round}, root {i}");
            }
        }
    }

    /// <summary>
    /// Verifies that writes of several root types on many threads at once, sharing one set of options, each write the
    /// document of their own root.
    /// </summary>
    [TestMethod]
    public void GetWriteRootConverter_WhenManyThreadsWriteMixedRoots_ShouldWriteEachDocument()
    {
        TomlSerializerOptions options = CreateRootOptions(out _);
        var failures = new ConcurrentBag<string>();

        Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int kind = (i * 7) % 3;
            string written = kind switch
            {
                0 => TomlSerializer.Serialize(new RootFirst { A = i }, options),
                1 => TomlSerializer.Serialize(new Dictionary<string, int> { ["k"] = i }, options),
                _ => TomlSerializer.Serialize(new RootSecond { B = i }, options),
            };

            string key = kind switch
            {
                0 => "A",
                1 => "k",
                _ => "B",
            };

            if (written != key + " = " + i.ToString(CultureInfo.InvariantCulture) + "\n")
                failures.Add($"write {i}: {written}");
        });

        Assert.IsEmpty(failures, string.Join(", ", failures.Take(5)));
    }

    /// <summary>
    /// Verifies that once each root type has been asked for, asking for their converters in an order that alternates
    /// them allocates nothing.
    /// </summary>
    [TestMethod]
    public void GetWriteRootConverter_WhenEachRootTypeWasAskedFor_ShouldAllocateNothing()
    {
        TomlSerializerOptions options = CreateRootOptions(out _);
        options.MakeReadOnly();
        foreach (Type type in s_rootTypes)
            _ = options.GetWriteRootConverter(type);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            _ = options.GetWriteRootConverter(s_rootTypes[i % s_rootTypes.Length]);

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>
    /// Creates options that convert <see cref="RootByFactory" /> through a factory that counts the converters it
    /// creates.
    /// </summary>
    /// <param name="factory">When this method returns, the registered factory.</param>
    /// <returns>The options.</returns>
    private static TomlSerializerOptions CreateRootOptions(out CountingFactory factory)
    {
        factory = new CountingFactory();
        var options = new TomlSerializerOptions();
        options.Converters.Add(factory);
        return options;
    }

    /// <summary>
    /// Serializes a value through the generic entry point of its runtime type.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The options.</param>
    /// <returns>The document.</returns>
    private static string Serialize(object value, TomlSerializerOptions options) =>
        value switch
        {
            RootFirst first => TomlSerializer.Serialize(first, options),
            Dictionary<string, int> dictionary => TomlSerializer.Serialize(dictionary, options),
            _ => TomlSerializer.Serialize((RootSecond)value, options),
        };

    /// <summary>
    /// A root written by the object converter.
    /// </summary>
    private sealed class RootFirst
    {
        /// <summary>
        /// Gets or sets a value.
        /// </summary>
        /// <value>The value.</value>
        public int A { get; set; }
    }

    /// <summary>
    /// Another root written by the object converter.
    /// </summary>
    private sealed class RootSecond
    {
        /// <summary>
        /// Gets or sets a value.
        /// </summary>
        /// <value>The value.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A root converted by the converter its attribute names, which only the options are asked about: the serializer
    /// refuses it at the document root, since only its converter knows how it is written.
    /// </summary>
    [Converter(typeof(RootByAttributeConverter))]
    private sealed class RootByAttribute
    {
        /// <summary>
        /// Gets or sets a value.
        /// </summary>
        /// <value>The value.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A root converted by a converter the registered factory creates, which only the options are asked about: the
    /// serializer refuses it at the document root, since only its converter knows how it is written.
    /// </summary>
    private sealed class RootByFactory
    {
        /// <summary>
        /// Gets or sets a value.
        /// </summary>
        /// <value>The value.</value>
        public int C { get; set; }
    }

    /// <summary>
    /// Writes a <see cref="RootByAttribute" /> as a table with one key.
    /// </summary>
    private sealed class RootByAttributeConverter
        : TomlConverter<RootByAttribute>
    {
        /// <inheritdoc />
        public override RootByAttribute Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, RootByAttribute value, TomlSerializerOptions options)
        {
            writer.WriteStartTable();
            writer.WriteInteger("byAttribute", value.B);
            writer.WriteEndTable();
        }
    }

    /// <summary>
    /// Creates a converter of <see cref="RootByFactory" />, counting the converters it creates.
    /// </summary>
    private sealed class CountingFactory
        : TomlConverterFactory
    {
        /// <summary>
        /// Gets the number of converters created.
        /// </summary>
        /// <value>The count.</value>
        public int Created { get; private set; }

        /// <inheritdoc />
        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert == typeof(RootByFactory);

        /// <inheritdoc />
        public override TomlConverter CreateConverter(Type typeToConvert, TomlSerializerOptions options)
        {
            Created++;
            return new RootByFactoryConverter();
        }
    }

    /// <summary>
    /// Writes a <see cref="RootByFactory" /> as a table with one key.
    /// </summary>
    private sealed class RootByFactoryConverter
        : TomlConverter<RootByFactory>
    {
        /// <inheritdoc />
        public override RootByFactory Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, RootByFactory value, TomlSerializerOptions options)
        {
            writer.WriteStartTable();
            writer.WriteInteger("byFactory", value.C);
            writer.WriteEndTable();
        }
    }
}
