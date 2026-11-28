// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonNumberWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Writes the numeric components of the object forms as JSON numbers, without boxing them or allocating their text.
/// </summary>
internal static class JsonNumberWriter
{
    /// <summary>The number of bytes of formatted text written on the stack; longer text is formatted as a string.</summary>
    private const int StackBufferLength = 128;

    /// <summary>
    /// Writes <paramref name="value" /> as a raw JSON number in the invariant culture, or, when it is not finite, as a
    /// JSON string holding the same text.
    /// </summary>
    /// <typeparam name="T">The numeric type of the value.</typeparam>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The value to write.</param>
    /// <remarks>
    /// Writing the text rather than calling one of the writer's typed overloads keeps a value wider or more precise
    /// than those overloads exact. A NaN or infinite value, which JSON has no number for, is written as its name (<c>"NaN"</c>,
    /// <c>"Infinity"</c>, or <c>"-Infinity"</c>), as <c>System.Text.Json</c> writes its named floating-point literals.
    /// </remarks>
    internal static void WriteNumberValue<T>(Utf8JsonWriter writer, T value)
        where T : INumberBase<T>
    {
        Span<byte> buffer = stackalloc byte[StackBufferLength];
        if (value.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture))
        {
            if (T.IsFinite(value))
                writer.WriteRawValue(buffer[..written]);
            else
                writer.WriteStringValue(buffer[..written]);

            return;
        }

        string text = value.ToString(null, CultureInfo.InvariantCulture);
        if (T.IsFinite(value))
            writer.WriteRawValue(text);
        else
            writer.WriteStringValue(text);
    }
}
