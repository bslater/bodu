// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvReaderTests.ValueStart.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Test.Kat;

namespace Bodu.Text.DotEnv.Reader;

public partial class Utf8DotEnvReaderTests
{
    /// <summary>
    /// Verifies that, for every value of every corpus document, the value's offset locates its raw bytes in the input, so
    /// that a binder can slice the value from the input after the reader has moved on.
    /// </summary>
    [TestMethod]
    public void ValueStart_WhenValueIsRead_ShouldLocateTheValueInTheInput()
    {
        foreach (object[] row in DotEnvCorpusData)
        {
            var kat = (ValidKat<string, string[][]>)row[0];
            byte[] input = Encoding.UTF8.GetBytes(kat.Input);
            var reader = new Utf8DotEnvReader(input);
            int values = 0;

            while (reader.Read())
            {
                if (reader.TokenType != DotEnvTokenType.String)
                    continue;

                values++;
                CollectionAssert.AreEqual(reader.ValueSpan.ToArray(), input.AsSpan(reader.ValueStart, reader.ValueSpan.Length).ToArray(), kat.Name);
            }

            Assert.AreEqual(kat.Expected.Length, values, kat.Name);
        }
    }
}
