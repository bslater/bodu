// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonTokenWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;

#if NUMERICS_JSON
namespace Bodu.Numerics.Serialization.Json;
#elif FINANCIAL_JSON
namespace Bodu.Financial.Serialization.Json;
#endif

/// <summary>
/// Supplies the converters' property names, encoded once, in the form the writer they are written to would give them.
/// </summary>
/// <remarks>
/// This file lives in <c>shared/Serialization.Json/</c> and is source-compiled into
/// <c>Bodu.Numerics.Serialization.Json</c> and <c>Bodu.Financial.Serialization.Json</c>, as
/// <see cref="JsonTokenReader" /> is.
/// </remarks>
internal static class JsonTokenWriter
{
    /// <summary>
    /// Returns <paramref name="name" /> escaped as <paramref name="writer" /> escapes a property name it is given as
    /// text.
    /// </summary>
    /// <param name="writer">The writer the name is written to.</param>
    /// <param name="name">The name, encoded once with the default encoder.</param>
    /// <returns>
    /// <paramref name="name" /> itself when the writer escapes as the default or the relaxed encoder does; otherwise
    /// the name encoded with the writer's encoder.
    /// </returns>
    /// <remarks>
    /// The default and the relaxed encoders leave the ASCII letters the names are made of as they are, so the encoding
    /// made once is the one the writer would make. Another encoder may escape even a letter, so the name is encoded
    /// with that encoder, as the writer would encode the string.
    /// </remarks>
    internal static JsonEncodedText EncodedFor(Utf8JsonWriter writer, JsonEncodedText name)
    {
        JavaScriptEncoder? encoder = writer.Options.Encoder;
        return encoder is null
            || ReferenceEquals(encoder, JavaScriptEncoder.Default)
            || ReferenceEquals(encoder, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)
            ? name
            : JsonEncodedText.Encode(name.Value, encoder);
    }
}
