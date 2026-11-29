// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTableTests.GetKey.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bodu.Text.Ini.Reader;

public sealed partial class IniEntryTableTests
{
    /// <summary>
    /// Verifies that a key and its value are ranges of the source rather than copies, and that a key repeated under
    /// <see cref="IniDuplicateKeyBehavior.LastWins" /> keeps its first range and takes the last value's.
    /// </summary>
    [TestMethod]
    public void GetKey_WhenAKeyRepeatsUnderLastWins_ShouldKeepTheFirstKeyAndTakeTheLastValue()
    {
        byte[] source = "[s]\nk=1\nk=22\n"u8.ToArray();
        var table = new IniEntryTable(source);
        try
        {
            table.Fill(new IniDocumentOptions { DuplicateKeyBehavior = IniDuplicateKeyBehavior.LastWins });
            int entry = table.FirstEntry(1);

            Assert.IsTrue(Unsafe.AreSame(ref MemoryMarshal.GetReference(table.GetKey(entry)), ref source[4]));
            Assert.IsTrue(Unsafe.AreSame(ref MemoryMarshal.GetReference(table.GetValue(entry)), ref source[10]));
            Assert.AreEqual(2, table.GetValue(entry).Length);
            Assert.IsTrue(table.IsKeyAscii(entry));
            Assert.AreEqual(-1, table.NextEntry(entry));
        }
        finally
        {
            table.Dispose();
        }
    }
}
