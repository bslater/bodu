// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatHashTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for the shared <see cref="FlatHash" />, the hash of ASCII keys and names, compiled into the test project
/// of each line format that compiles it.
/// </summary>
[TestClass]
public sealed partial class FlatHashTests
{
    /// <summary>The seed of the random texts, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>
    /// Draws a random ASCII text of the given length.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <param name="length">The length.</param>
    /// <returns>The text's bytes.</returns>
    private static byte[] RandomAscii(Random random, int length)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)random.Next(0x80);

        return bytes;
    }
}
