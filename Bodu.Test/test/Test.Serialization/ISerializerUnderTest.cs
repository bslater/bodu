// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ISerializerUnderTest.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Serialization;

/// <summary>
/// The two operations of a serializer that tests shared by several formats drive, whatever the format.
/// </summary>
public interface ISerializerUnderTest
{
    /// <summary>
    /// Writes a value with the format's default options.
    /// </summary>
    /// <typeparam name="T">The type the value is declared as.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The UTF-8 text, or the bytes of a binary format.</returns>
    byte[] Serialize<T>(T value);

    /// <summary>
    /// Reads a value with the format's default options.
    /// </summary>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="data">The UTF-8 text, or the bytes of a binary format.</param>
    /// <returns>The value.</returns>
    T Deserialize<T>(byte[] data);
}
