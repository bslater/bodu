// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.ExitReference.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.ExitReference" /> removes the reference it is given and no other, wherever
/// the reference is, and ignores one not in progress, as removing it from a set would.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that exiting a reference removes exactly that reference, whether it is the last one entered or not, at
    /// every position of a stack of the given depth.
    /// </summary>
    /// <param name="depth">The number of references in progress.</param>
    [TestMethod]
    [DynamicData(nameof(Depths))]
    public void ExitReference_WhenAReferenceAtAnyPositionIsExited_ShouldRemoveOnlyThatReference(int depth)
    {
        for (int exited = 0; exited < depth; exited++)
        {
            var stack = new TomlWriteStack();
            object[] references = Enter(stack, depth);

            stack.ExitReference(references[exited]);

            for (int i = 0; i < depth; i++)
            {
                if (i != exited)
                    Assert.IsFalse(stack.TryEnterReference(references[i]), $"Reference {i} of {depth} left progress when {exited} was exited.");
            }

            Assert.IsTrue(stack.TryEnterReference(references[exited]), $"Reference {exited} of {depth} stayed in progress after it was exited.");
        }
    }

    /// <summary>
    /// Verifies that exiting a reference not in progress leaves every reference in progress in progress.
    /// </summary>
    /// <param name="depth">The number of references in progress.</param>
    [TestMethod]
    [DynamicData(nameof(Depths))]
    public void ExitReference_WhenTheReferenceIsNotInProgress_ShouldLeaveTheOthersInProgress(int depth)
    {
        var stack = new TomlWriteStack();
        object[] references = Enter(stack, depth);

        stack.ExitReference(new object());

        for (int i = 0; i < depth; i++)
            Assert.IsFalse(stack.TryEnterReference(references[i]), $"Reference {i} of {depth} left progress.");
    }
}
