// ---------------------------------------------------------------------------------------------------------------
// <copyright file="InvariantScalarCodecTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for the shared <see cref="InvariantScalarCodec" />, compiled into the test project of each line format
/// that compiles it, under the <see cref="InvariantScalarCodec.Policy.Configuration" /> policy that DotEnv and INI use
/// and the <see cref="InvariantScalarCodec.Policy.Delimited" /> policy: round-trip temporal text, and blank cells that
/// hold no value.
/// </summary>
[TestClass]
public sealed partial class InvariantScalarCodecTests
{
    /// <summary>A UTC instant with sub-second ticks, which only the round-trip form keeps.</summary>
    private static readonly DateTime s_instant =
        new DateTime(2026, 8, 20, 11, 22, 33, DateTimeKind.Utc).AddTicks(1234567);

    /// <summary>
    /// Describes the outcome of a parse for a comparison: the value parsed, with the ticks and the kind of a
    /// <see cref="DateTime" /> and the ticks and the offset of a <see cref="DateTimeOffset" />, or the type and message of
    /// the <see cref="FormatException" /> thrown.
    /// </summary>
    /// <param name="parse">The parse.</param>
    /// <returns>The description.</returns>
    private static string DescribeParse(Func<object?> parse)
    {
        try
        {
            return parse() switch
            {
                DateTime value => string.Create(CultureInfo.InvariantCulture, $"{value.Ticks} {value.Kind}"),
                DateTimeOffset value => string.Create(CultureInfo.InvariantCulture, $"{value.Ticks} {value.Offset}"),
                null => "null",
                object value => FlatScalarCodecsTests.ShowValue(value),
            };
        }
        catch (FormatException ex)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
    }
}
