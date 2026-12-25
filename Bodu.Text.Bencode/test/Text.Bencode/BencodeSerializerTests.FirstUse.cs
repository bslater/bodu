// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeSerializerTests.FirstUse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode;

// The first read or write in a process pays for everything it loads and compiles.
public partial class BencodeSerializerTests
{
    /// <summary>
    /// Verifies that the library does not use expression trees, since loading their compiler and compiling the first one
    /// costs the first read or write in a process more than the rest of mapping a type does.
    /// </summary>
    [TestMethod]
    public void Library_WhenReferencesAreListed_ShouldNotIncludeExpressionTrees()
    {
        string?[] references = [.. typeof(BencodeSerializer).Assembly.GetReferencedAssemblies().Select(static name => name.Name)];

        CollectionAssert.DoesNotContain(references, "System.Linq.Expressions");
    }
}
