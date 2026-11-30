// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies the write stack the TOML and YAML serializers share: its references in progress, held in an array and,
/// past <see cref="TomlWriteStack.ReferenceScanLimit" />, in a set as well; TOML's path, built as a failed write
/// unwinds; and its reuse across writes on a thread.
/// </summary>
/// <remarks>
/// YAML compiles the same source as <c>YamlWriteStack</c>, so these tests cover its references in progress and its
/// reuse too. YAML keeps its path another way, which its own tests cover.
/// </remarks>
[TestClass]
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Gets the depths the reference tests run at: either side of the array's initial room and of the scan limit, and
    /// well past both.
    /// </summary>
    /// <value>One row per depth.</value>
    public static IEnumerable<object[]> Depths =>
    [
        [1], [2], [7], [8], [9],
        [TomlWriteStack.ReferenceScanLimit - 1],
        [TomlWriteStack.ReferenceScanLimit],
        [TomlWriteStack.ReferenceScanLimit + 1],
        [TomlWriteStack.ReferenceScanLimit + 2],
        [40],
    ];

    /// <summary>
    /// Enters the specified number of new objects as references in progress.
    /// </summary>
    /// <param name="stack">The write stack.</param>
    /// <param name="count">The number of objects.</param>
    /// <returns>The objects, outermost first.</returns>
    private static object[] Enter(TomlWriteStack stack, int count)
    {
        object[] references = new object[count];
        for (int i = 0; i < count; i++)
        {
            references[i] = new object();
            Assert.IsTrue(stack.TryEnterReference(references[i]), $"Reference {i} was reported in progress before it was entered.");
        }

        return references;
    }

    /// <summary>
    /// Records a failure and returns the exception it throws, from which its path is read.
    /// </summary>
    /// <param name="stack">The write stack.</param>
    /// <param name="message">The failure message.</param>
    /// <returns>The recorded failure.</returns>
    private static TomlSerializationException Fail(TomlWriteStack stack, string message)
    {
        stack.SetFailure(message);
        return Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            stack.ThrowIfFailed();
        });
    }
}
