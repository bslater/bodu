// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerOptionsTests.GetRootConverter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Test.Diagnostics;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that the converter the serializer takes for a document's root value, which it keeps with its type and takes
/// again without a lookup, is the converter <see cref="YamlSerializerOptions.GetConverter(Type)" /> returns for the
/// type, whatever order the types come in, after a type that cannot be converted and on many threads at once.
/// </summary>
public partial class YamlSerializerOptionsTests
{
    /// <summary>
    /// Verifies that the root converter of each type, taken repeatedly and in alternation with other types, is the
    /// converter <see cref="YamlSerializerOptions.GetConverter(Type)" /> returns for it.
    /// </summary>
    [TestMethod]
    public void GetRootConverter_WhenTypesAlternate_ShouldReturnTheConverterOfEachType()
    {
        var options = new YamlSerializerOptions();
        Type[] types = [typeof(Point), typeof(Point), typeof(int), typeof(string), typeof(int), typeof(Point), typeof(List<int>), typeof(Point)];

        foreach (Type type in types)
            Assert.AreSame(options.GetConverter(type), options.GetRootConverter(type), type.Name);

        for (int i = types.Length - 1; i >= 0; i--)
            Assert.AreSame(options.GetConverter(types[i]), options.GetRootConverter(types[i]), types[i].Name);
    }

    /// <summary>
    /// Verifies that a root type no converter handles throws <see cref="NotSupportedException" /> every time it is
    /// asked for, before and after a type that is converted, and that the type converted after it takes its own
    /// converter.
    /// </summary>
    [TestMethod]
    public void GetRootConverter_WhenTypeHasNoConverter_ShouldThrowEveryTimeAndLeaveOtherTypes()
    {
        var options = new YamlSerializerOptions();

        for (int i = 0; i < 3; i++)
        {
            Assert.ThrowsExactly<NotSupportedException>(() =>
            {
                _ = options.GetRootConverter(typeof(Action));
            });

            Assert.AreSame(options.GetConverter(typeof(Point)), options.GetRootConverter(typeof(Point)));
        }
    }

    /// <summary>
    /// Verifies that a converter the options' converter list supplies for a root type is the root converter, as it is
    /// the converter <see cref="YamlSerializerOptions.GetConverter(Type)" /> returns, and that serializing and
    /// deserializing through it in alternation with another root type uses each type's own converter.
    /// </summary>
    [TestMethod]
    public void GetRootConverter_WhenListedConverterHandlesType_ShouldUseItForEachCall()
    {
        var options = new YamlSerializerOptions { Converters = { new PointMarkerConverter() } };

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual("point\n", YamlSerializer.Serialize(new Point { X = i }, options));
            Assert.AreEqual(i + "\n", YamlSerializer.Serialize(i, options));
            Assert.AreEqual(7, YamlSerializer.Deserialize<Point>("anything", options)!.X);
            Assert.AreEqual(i, YamlSerializer.Deserialize<int>(i + "\n", options));
        }

        Assert.IsInstanceOfType<PointMarkerConverter>(options.GetRootConverter(typeof(Point)));
    }

    /// <summary>
    /// Verifies that serializing values of several root types in alternation through one options instance on many
    /// threads at once writes each value as it is written on its own.
    /// </summary>
    [TestMethod]
    public void GetRootConverter_WhenTypesAlternateOnManyThreads_ShouldWriteEachValueCorrectly()
    {
        var options = new YamlSerializerOptions();
        object[] values = [new Point { X = 1 }, 2, "three", new List<int> { 4 }, new Dictionary<string, int> { ["five"] = 5 }, 6.5];
        string[] expected = values.Select(value => YamlSerializer.Serialize(value, value.GetType(), options)).ToArray();
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 4_000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int index = (i * 7) % values.Length;
            string written = YamlSerializer.Serialize(values[index], values[index].GetType(), options);
            if (!string.Equals(written, expected[index], StringComparison.Ordinal))
                failures.Add($"iteration {i}, value {index}");
        });

        Assert.IsEmpty(failures, string.Join(", ", failures.Take(5)));
    }

    /// <summary>
    /// Verifies that serializing values of two root types in alternation through one options instance allocates nothing
    /// once each type has been written, as writing one type repeatedly does. The test is inconclusive in a build
    /// without optimizations, whose code boxes each value the engine tests for null (bslater/bodu#1411).
    /// </summary>
    [TestMethod]
    public void GetRootConverter_WhenTypesAlternate_ShouldNotAllocate()
    {
        OptimizedCode.Require(typeof(YamlSerializer).Assembly);

        var options = new YamlSerializerOptions();
        var output = new ArrayBufferWriter<byte>(1 << 16);
        var point = new Point { X = 1 };
        for (int i = 0; i < 4; i++)
        {
            output.ResetWrittenCount();
            YamlSerializer.Serialize(output, point, options);
            YamlSerializer.Serialize(output, "five", options);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            output.ResetWrittenCount();
            YamlSerializer.Serialize(output, point, options);
            YamlSerializer.Serialize(output, "five", options);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>A converter that writes every <see cref="Point" /> as the plain scalar <c>point</c> and reads any value as a point at seven.</summary>
    private sealed class PointMarkerConverter
        : YamlConverter<Point>
    {
        /// <inheritdoc />
        public override Point Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            new() { X = 7 };

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, Point value, YamlSerializerOptions options) =>
            writer.WriteString("point");
    }
}
