// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlEncodedKeyTests.TryCreate.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that <see cref="YamlEncodedKey.TryCreate(string)" /> formats a key's text once as the writer formats it,
/// and declines a text the writer rejects.
/// </summary>
public partial class YamlEncodedKeyTests
{
    /// <summary>
    /// Verifies that a key's formatted form is the scalar <see cref="Utf8YamlWriter.TryFormatStringScalar" /> formats
    /// its text as - plain, quoted, or escaped - and that its bytes are that scalar's UTF-8 encoding.
    /// </summary>
    /// <param name="text">The key text.</param>
    [TestMethod]
    [DataRow("plain")]
    [DataRow("")]
    [DataRow("true")]
    [DataRow("123")]
    [DataRow("a: b")]
    [DataRow("line\nbreak")]
    [DataRow("tab\tquote\"back\\slash")]
    [DataRow("\u0001\u007F\u0085")]
    [DataRow("é\U0001F600")]
    [DataRow("<<")]
    public void TryCreate_WhenTextHasNoUnpairedSurrogate_ShouldFormatAsWriter(string text)
    {
        YamlEncodedKey? key = YamlEncodedKey.TryCreate(text);

        Assert.IsNotNull(key);
        Assert.IsTrue(Utf8YamlWriter.TryFormatStringScalar(text, out string? scalar));
        Assert.AreEqual(scalar, key.Scalar);
        Assert.AreEqual(YamlScalarReference.Format(text), key.Scalar);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(scalar!), key.Utf8);
    }

    /// <summary>
    /// Verifies that a text holding an unpaired surrogate, which the writer rejects as a key, has no encoded form, so
    /// such a key is written, and rejected, through its text.
    /// </summary>
    /// <remarks>
    /// The texts are written in code: an attribute argument is stored as UTF-8, which replaces an unpaired surrogate.
    /// </remarks>
    [TestMethod]
    public void TryCreate_WhenTextHasUnpairedSurrogate_ShouldReturnNull()
    {
        string[] texts = ["\uD800", "a\uDC00", "\uDBFFa", "😀\uD83D", "\uDE00\uD83D"];

        foreach (string text in texts)
            Assert.IsNull(YamlEncodedKey.TryCreate(text), text);
    }
}
