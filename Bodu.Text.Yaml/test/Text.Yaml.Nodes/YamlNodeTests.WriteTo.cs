// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlNodeTests.WriteTo.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Nodes;

/// <summary>
/// Verifies <see cref="YamlNode.WriteTo(Utf8YamlWriter)" />.
/// </summary>
public partial class YamlNodeTests
{
    /// <summary>
    /// Verifies that writing a node tree to a writer emits the same text as <see cref="YamlNode.ToYamlString" />.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTreeBuiltInCode_ShouldWriteTheSameTextAsToYamlString()
    {
        var obj = new YamlObject { ["a"] = YamlValue.Create("x"), ["b"] = new YamlArray { YamlValue.Create(1L) } };
        var buffer = new ArrayBufferWriter<byte>();

        obj.WriteTo(new Utf8YamlWriter(buffer));

        Assert.AreEqual(obj.ToYamlString(), System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that writing a sequence whose string element holds an unpaired surrogate to a writer throws
    /// <see cref="ArgumentException" />, because the string has no UTF-8 encoding.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenStringElementHoldsUnpairedSurrogate_ShouldThrowArgumentException()
    {
        var array = new YamlArray { YamlValue.Create("\uDFFF") };
        var buffer = new ArrayBufferWriter<byte>();

        _ = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            array.WriteTo(new Utf8YamlWriter(buffer));
        });
    }
}
