// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.IsKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that the empty name and every name of up to four characters over the characters that matter to the INI
    /// dialect is a key exactly when <see cref="Utf8IniWriter.WritePropertyName(string)" /> accepts it, so that the
    /// serializer's test of a member's name gives the writer's verdict.
    /// </summary>
    [TestMethod]
    public void IsKey_WhenNameIsShort_ShouldAgreeWithWritePropertyName()
    {
        var failures = new List<string>();
        foreach (string name in ShortNames().Prepend(string.Empty))
        {
            bool accepted = Completes((ref Utf8IniWriter writer) => writer.WritePropertyName(name));
            if (Utf8IniWriter.IsKey(name) != accepted)
                failures.Add($"{Escape(name)}: IsKey {!accepted}, the writer {accepted}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
