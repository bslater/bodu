// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FinancialJsonReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace Bodu.Financial.Serialization.Json;

/// <summary>
/// Reads the values the financial converters share, without allocating intermediate strings.
/// </summary>
internal static class FinancialJsonReader
{
    /// <summary>
    /// Attempts to read the current number or string token as a <see cref="decimal" /> amount.
    /// </summary>
    /// <param name="reader">The reader positioned at the value.</param>
    /// <param name="value">When this method returns <see langword="true" />, the amount.</param>
    /// <returns>
    /// <see langword="true" /> when the token is a number, or a string that parses under
    /// <see cref="NumberStyles.Number" /> and the invariant culture; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="FormatException">The token is a number that does not fit a <see cref="decimal" />.</exception>
    internal static bool TryReadDecimal(ref Utf8JsonReader reader, out decimal value)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            value = reader.GetDecimal();
            return true;
        }

        return JsonTokenReader.TryParseNumber(ref reader, NumberStyles.Number, out value);
    }
}
