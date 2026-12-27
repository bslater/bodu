// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerOptionsTests.Layout.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

public partial class TomlSerializerOptionsTests
{
    /// <summary>
    /// Verifies that the layout is <see langword="null" /> until one is set.
    /// </summary>
    [TestMethod]
    public void Layout_WhenUnset_ShouldBeNull()
    {
        var layout = new TomlLayout { IndentSize = 2 };
        var options = new TomlSerializerOptions();

        Assert.IsNull(options.Layout);

        options.Layout = layout;

        Assert.AreSame(layout, options.Layout);
    }

    /// <summary>
    /// Verifies that the layout of options in use cannot be changed.
    /// </summary>
    [TestMethod]
    public void Layout_WhenOptionsAreReadOnly_ShouldThrowInvalidOperationException()
    {
        var options = new TomlSerializerOptions();
        _ = TomlSerializer.Serialize(new Dictionary<string, int> { ["a"] = 1 }, options);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            options.Layout = new TomlLayout();
        });
    }

    /// <summary>
    /// Verifies that every overload of the serializer writes a value in the layout, as a node tree is written in it, and
    /// that the text reads back.
    /// </summary>
    /// <returns>A task that completes when the test does.</returns>
    [TestMethod]
    public async Task Layout_WhenSet_ShouldLayOutWhatEveryOverloadWrites()
    {
        var options = new TomlSerializerOptions { Layout = new TomlLayout { MaxInlineTableWidth = 40, LiteralStrings = true, NewLine = "\r\n" } };
        var value = new Dictionary<string, Dictionary<string, string>> { ["a"] = new() { ["b"] = @"c\d", ["e"] = "f" } };
        const string Expected = "a = { b = 'c\\d', e = \"f\" }\r\n";

        Assert.AreEqual(Expected, TomlSerializer.Serialize(value, options));

        var output = new ArrayBufferWriter<byte>();
        TomlSerializer.Serialize(output, value, options);
        Assert.AreEqual(Expected, Encoding.UTF8.GetString(output.WrittenSpan));

        using var stream = new MemoryStream();
        await TomlSerializer.SerializeAsync(stream, value, options);
        Assert.AreEqual(Expected, Encoding.UTF8.GetString(stream.ToArray()));

        TomlNode node = TomlNode.Parse(stream.ToArray())!;
        Assert.AreEqual(Expected, Encoding.UTF8.GetString(node.ToUtf8Bytes(new TomlWriterOptions { Layout = options.Layout })));
        Assert.AreEqual(Expected, TomlSerializer.Serialize(node, options));
        Assert.AreEqual(@"c\d", TomlSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(Expected)!["a"]["b"]);
    }
}
