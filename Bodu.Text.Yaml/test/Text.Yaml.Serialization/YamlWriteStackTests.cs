// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlWriteStackTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Serialization;

/// <summary>
/// Verifies the path YAML's write stack keeps: the segments each container level pushes before it writes the value
/// under it and pops once the value is written, which a failure captures when it is recorded.
/// </summary>
/// <remarks>
/// The write stack's source is shared with TOML, whose tests cover the references in progress and the reuse across
/// writes that both compile. TOML builds its path differently, so YAML's is tested here.
/// </remarks>
[TestClass]
public sealed partial class YamlWriteStackTests
{
    /// <summary>
    /// Records a failure and returns the exception it throws, from which its path is read.
    /// </summary>
    /// <param name="stack">The write stack.</param>
    /// <param name="message">The failure message.</param>
    /// <returns>The recorded failure.</returns>
    private static YamlSerializationException Fail(YamlWriteStack stack, string message)
    {
        stack.SetFailure(message);
        return Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            stack.ThrowIfFailed();
        });
    }
}
