// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.IsWritableValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that the empty value and every value of up to four characters over the characters that matter to the INI
    /// dialect is writable exactly when <see cref="Utf8IniWriter.WriteString(string)" /> accepts it, so that the
    /// serializer's test of a value gives the writer's verdict.
    /// </summary>
    [TestMethod]
    public void IsWritableValue_WhenValueIsShort_ShouldAgreeWithWriteString()
    {
        var failures = new List<string>();
        foreach (string value in ShortNames().Prepend(string.Empty))
        {
            bool accepted = Completes((ref Utf8IniWriter writer) => writer.WriteString(value));
            if (Utf8IniWriter.IsWritableValue(value) != accepted)
                failures.Add($"{Escape(value)}: IsWritableValue {!accepted}, the writer {accepted}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
