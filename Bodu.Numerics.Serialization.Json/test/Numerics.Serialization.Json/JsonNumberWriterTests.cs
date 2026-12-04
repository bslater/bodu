// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonNumberWriterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Verifies that <see cref="JsonNumberWriter" /> writes the numeric components of the object forms exactly as the code
/// it replaced wrote them.
/// </summary>
[TestClass]
public partial class JsonNumberWriterTests
{
    /// <summary>
    /// Asserts that <see cref="JsonNumberWriter.WriteNumberValue{T}(Utf8JsonWriter, T)" /> writes each of
    /// <paramref name="values" /> exactly as <see cref="ReferenceWriteNumberValue{T}(Utf8JsonWriter, T)" /> does, under
    /// every writer configuration.
    /// </summary>
    /// <typeparam name="T">The numeric type.</typeparam>
    /// <param name="values">The values to write.</param>
    private static void AssertWritesAsBefore<T>(IEnumerable<T> values)
        where T : INumberBase<T>
    {
        foreach (T value in values)
        {
            JsonCompactWriterTests.AssertSameOutput(
                writer => ReferenceWriteNumberValue(writer, value),
                writer => JsonNumberWriter.WriteNumberValue(writer, value),
                $"{typeof(T).Name} {JsonCompactWriterTests.Describe(value)}");
        }
    }

    /// <summary>
    /// Writes <paramref name="value" /> as <c>JsonNumberWriter.WriteNumberValue</c> wrote it before its text could be
    /// formatted into a pooled array: through a 128-byte stack buffer, and through a string when it does not fit.
    /// </summary>
    /// <typeparam name="T">The numeric type.</typeparam>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The value to write.</param>
    /// <remarks>This is the replaced code, unchanged, kept as the oracle.</remarks>
    private static void ReferenceWriteNumberValue<T>(Utf8JsonWriter writer, T value)
        where T : INumberBase<T>
    {
        Span<byte> buffer = stackalloc byte[128];
        if (value.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture))
        {
            if (T.IsFinite(value))
                writer.WriteRawValue(buffer[..written], skipInputValidation: ReferenceIsJsonNumberText<T>());
            else
                writer.WriteStringValue(buffer[..written]);

            return;
        }

        string text = value.ToString(null, CultureInfo.InvariantCulture);
        if (T.IsFinite(value))
            writer.WriteRawValue(text, skipInputValidation: ReferenceIsJsonNumberText<T>());
        else
            writer.WriteStringValue(text);
    }

    /// <summary>
    /// Returns whether the reference skipped the writer's check of the raw text of <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">The numeric type.</typeparam>
    /// <returns>
    /// <see langword="true" /> for the integer types of the BCL, <see cref="BigInteger" />, <see cref="Half" />,
    /// <see cref="float" />, <see cref="double" />, and <see cref="decimal" />; otherwise <see langword="false" />.
    /// </returns>
    private static bool ReferenceIsJsonNumberText<T>() =>
        typeof(T) == typeof(int) || typeof(T) == typeof(long) || typeof(T) == typeof(short) || typeof(T) == typeof(sbyte)
        || typeof(T) == typeof(uint) || typeof(T) == typeof(ulong) || typeof(T) == typeof(ushort) || typeof(T) == typeof(byte)
        || typeof(T) == typeof(nint) || typeof(T) == typeof(nuint) || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
        || typeof(T) == typeof(BigInteger) || typeof(T) == typeof(Half) || typeof(T) == typeof(float)
        || typeof(T) == typeof(double) || typeof(T) == typeof(decimal);
}
