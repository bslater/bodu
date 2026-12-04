// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.TryEnterReference.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.TryEnterReference" /> reports a reference already in progress, at every
/// position and depth, and accepts every other.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that entering any reference already in progress returns <see langword="false" />, at every position of
    /// a stack of the given depth.
    /// </summary>
    /// <param name="depth">The number of references in progress.</param>
    [TestMethod]
    [DynamicData(nameof(Depths))]
    public void TryEnterReference_WhenTheReferenceIsInProgress_ShouldReturnFalse(int depth)
    {
        var stack = new TomlWriteStack();
        object[] references = Enter(stack, depth);

        for (int i = 0; i < depth; i++)
            Assert.IsFalse(stack.TryEnterReference(references[i]), $"Reference {i} of {depth} in progress was entered again.");
    }

    /// <summary>
    /// Verifies that entering a reference not in progress returns <see langword="true" />, including one equal to a
    /// reference in progress but a different instance.
    /// </summary>
    /// <param name="depth">The number of references in progress.</param>
    [TestMethod]
    [DynamicData(nameof(Depths))]
    public void TryEnterReference_WhenTheReferenceIsNotInProgress_ShouldReturnTrue(int depth)
    {
        var stack = new TomlWriteStack();
        string first = new('a', 3);
        Assert.IsTrue(stack.TryEnterReference(first));
        _ = Enter(stack, depth);

        Assert.IsTrue(stack.TryEnterReference(new object()));
        Assert.IsTrue(stack.TryEnterReference(new string('a', 3)));
    }

    /// <summary>
    /// Verifies that a reference can be entered again once it has been exited, at every depth.
    /// </summary>
    /// <param name="depth">The number of references entered and exited.</param>
    [TestMethod]
    [DynamicData(nameof(Depths))]
    public void TryEnterReference_WhenTheReferenceWasExited_ShouldReturnTrue(int depth)
    {
        var stack = new TomlWriteStack();
        object[] references = Enter(stack, depth);
        for (int i = depth - 1; i >= 0; i--)
            stack.ExitReference(references[i]);

        for (int i = 0; i < depth; i++)
            Assert.IsTrue(stack.TryEnterReference(references[i]), $"Reference {i} of {depth} was reported in progress after it was exited.");
    }
}
