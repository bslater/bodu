// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.IsKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that every name of up to three characters over letters, digits, the underscore, and characters keys do
    /// not hold is a key exactly when <see cref="Utf8DotEnvWriter.WritePropertyName(string)" /> accepts it, so that the
    /// serializer's test of a member's name gives the writer's verdict.
    /// </summary>
    [TestMethod]
    public void IsKey_WhenNameIsShort_ShouldAgreeWithWritePropertyName()
    {
        char[] alphabet = ['a', 'Z', '_', '0', '9', '-', '.', ' ', '=', '\0', (char)0xE9, (char)0x212A];
        var names = new List<string> { string.Empty };
        foreach (char first in alphabet)
        {
            names.Add(first.ToString());
            foreach (char second in alphabet)
            {
                names.Add(string.Concat(first, second));
                foreach (char third in alphabet)
                    names.Add(string.Concat(first, second, third));
            }
        }

        var failures = new List<string>();
        foreach (string name in names)
        {
            bool accepted = true;
            try
            {
                _ = WriteWith((ref Utf8DotEnvWriter writer) => writer.WritePropertyName(name), export: false);
            }
            catch (ArgumentException)
            {
                accepted = false;
            }

            if (Utf8DotEnvWriter.IsKey(name) != accepted)
                failures.Add($"{Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(name))}: IsKey {!accepted}, the writer {accepted}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
