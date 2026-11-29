// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.IsKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.DotEnv.Reader;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that every name of up to three characters over letters, digits, the underscore, and characters keys do
    /// not hold is a key exactly when the reader reads an entry written under it back as that key, so that the
    /// serializer writes from a member's UTF-8 name only names the writer would accept and the reader would return.
    /// </summary>
    [TestMethod]
    public void IsKey_WhenNameIsShort_ShouldAgreeWithTheReader()
    {
        char[] alphabet = ['a', 'Z', '_', '0', '9', '-', '.', ' ', '=', '#', '\0', (char)0xE9, (char)0x212A];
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
            bool readBack = ReadsBackAsKey(name);
            if (Utf8DotEnvWriter.IsKey(name) != readBack)
                failures.Add($"{Convert.ToHexString(Encoding.UTF8.GetBytes(name))}: IsKey {!readBack}, the reader {readBack}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Determines whether the reader reads an entry written under a name, with a plain value, back as that name and value
    /// alone.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true" /> if the entry reads back unchanged; otherwise, <see langword="false" />.</returns>
    private static bool ReadsBackAsKey(string name)
    {
        try
        {
            var reader = new Utf8DotEnvReader(Encoding.UTF8.GetBytes(name + "=v\n"));
            var tokens = new List<string>();
            while (reader.Read())
            {
                if (reader.TokenType is DotEnvTokenType.PropertyName or DotEnvTokenType.String)
                    tokens.Add(reader.TokenType + ":" + reader.GetString());
            }

            return tokens.Count == 2 && tokens[0] == "PropertyName:" + name && tokens[1] == "String:v";
        }
        catch (DotEnvFormatException)
        {
            return false;
        }
    }
}
