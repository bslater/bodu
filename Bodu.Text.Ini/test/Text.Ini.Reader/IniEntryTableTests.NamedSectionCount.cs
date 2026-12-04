// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTableTests.NamedSectionCount.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Ini.Reader;

public sealed partial class IniEntryTableTests
{
    /// <summary>
    /// Verifies that merged sections are counted once each, in the order their names first appear, beside the global
    /// section, which is not counted.
    /// </summary>
    [TestMethod]
    public void NamedSectionCount_WhenSectionsRepeat_ShouldCountEachNameOnce()
    {
        var table = new IniEntryTable("g=0\n[b]\n[a]\nk=1\n[b]\nk=2\n"u8);
        try
        {
            table.Fill(new IniDocumentOptions { DuplicateSectionBehavior = IniDuplicateSectionBehavior.Merge });

            Assert.AreEqual(2, table.NamedSectionCount);
            Assert.AreEqual("b", Encoding.UTF8.GetString(table.GetSectionName(1)));
            Assert.AreEqual("a", Encoding.UTF8.GetString(table.GetSectionName(2)));
        }
        finally
        {
            table.Dispose();
        }
    }
}
