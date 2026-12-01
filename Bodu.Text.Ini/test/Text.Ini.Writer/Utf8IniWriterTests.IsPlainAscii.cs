// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.IsPlainAscii.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that a value is plain ASCII exactly when each of its characters lies between a space and <c>~</c> and
    /// neither its first nor its last is a space, for every character at every position of values either side of the
    /// vector widths and for every short value over the dialect's characters.
    /// </summary>
    [TestMethod]
    public void IsPlainAscii_WhenValueHoldsAnyCharacterAtAnyPosition_ShouldAcceptPrintableAsciiWithoutASpaceAtEitherEnd()
    {
        var failures = new List<string>();
        foreach (string value in PlacedCharacterTexts.Create().Concat(ShortNames()))
        {
            bool expected = value.All(static c => c is >= ' ' and <= '~') && (value.Length == 0 || (value[0] != ' ' && value[^1] != ' '));
            if (Utf8IniWriter.IsPlainAscii(value) != expected)
                failures.Add($"{Escape(value)}: {!expected}, expected {expected}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that every plain ASCII value is one the writer accepts, and that its UTF-8 is one byte for each of its
    /// characters, so that narrowing it gives the bytes encoding it would.
    /// </summary>
    [TestMethod]
    public void IsPlainAscii_WhenValueIsPlainAscii_ShouldBeWritableAndOneByteACharacter()
    {
        var failures = new List<string>();
        foreach (string value in PlacedCharacterTexts.Create().Concat(ShortNames()).Where(Utf8IniWriter.IsPlainAscii))
        {
            if (!Utf8IniWriter.IsWritableValue(value) || Encoding.UTF8.GetByteCount(value) != value.Length)
                failures.Add(Escape(value));
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
