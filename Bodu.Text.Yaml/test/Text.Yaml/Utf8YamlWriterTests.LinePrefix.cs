// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriterTests.LinePrefix.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

public partial class Utf8YamlWriterTests
{
    /// <summary>
    /// Verifies that <see cref="Utf8YamlWriter.LinePrefix" />, which is built for every value written, holds at most four
    /// fields, since the JIT promotes a larger struct only in part and .NET 8 then writes every scalar more slowly.
    /// </summary>
    [TestMethod]
    public void LinePrefix_WhenBuiltForEveryValue_ShouldHoldAtMostFourFields()
    {
        FieldInfo[] fields = typeof(Utf8YamlWriter.LinePrefix).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.IsTrue(
            fields.Length is > 0 and <= 4,
            $"The prefix holds {fields.Length} fields: {string.Join(", ", fields.Select(field => field.Name))}.");
    }
}
