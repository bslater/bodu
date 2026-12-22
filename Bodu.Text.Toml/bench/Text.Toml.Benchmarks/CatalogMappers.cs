// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CatalogMappers.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Benchmarks;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// The call each mapping library makes to read or write a <see cref="ServiceCatalog" />, over the UTF-8 bytes of a file.
/// </summary>
/// <remarks>
/// Every library runs with its default options, apart from CsToml's writer: its default puts each nested table on one
/// line, so it is asked for the table headers the others write. Tommy and Carbon.Toml map no objects.
/// </remarks>
internal static class CatalogMappers
{
    /// <summary>The CsToml options that write a nested table under a header.</summary>
    private static readonly CsToml.CsTomlSerializerOptions s_csTomlOptions = CsToml.CsTomlSerializerOptions.Default with
    {
        SerializeOptions = new CsToml.SerializeOptions { TableStyle = CsToml.TomlTableStyle.Header },
    };

    /// <summary>
    /// Reads a catalog with Bodu's reflection-based mapper.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The catalog.</returns>
    public static ServiceCatalog ReadBodu(byte[] utf8) =>
        TomlSerializer.Deserialize<ServiceCatalog>(utf8);

    /// <summary>
    /// Reads a catalog with Tomlyn's reflection-based mapper.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The catalog.</returns>
    public static ServiceCatalog ReadTomlyn(byte[] utf8) =>
        Tomlyn.TomlSerializer.Deserialize<ServiceCatalog>(Encoding.UTF8.GetString(utf8))!;

    /// <summary>
    /// Reads a catalog with Tomlyn's source-generated mapper.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The catalog.</returns>
    public static ServiceCatalog ReadTomlynGenerated(byte[] utf8) =>
        Tomlyn.TomlSerializer.Deserialize(Encoding.UTF8.GetString(utf8), TomlynContext.Default.ServiceCatalog)!;

    /// <summary>
    /// Reads a catalog with Nett's reflection-based mapper.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The catalog.</returns>
    public static ServiceCatalog ReadNett(byte[] utf8) =>
        Nett.Toml.ReadString<ServiceCatalog>(Encoding.UTF8.GetString(utf8));

    /// <summary>
    /// Reads a catalog with Tomlet's reflection-based mapper.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The catalog.</returns>
    public static ServiceCatalog ReadTomlet(byte[] utf8) =>
        Tomlet.TomletMain.To<ServiceCatalog>(Encoding.UTF8.GetString(utf8));

    /// <summary>
    /// Reads a catalog with CsToml's source-generated mapper.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The catalog.</returns>
    public static ServiceCatalog ReadCsToml(byte[] utf8) =>
        CsToml.CsTomlSerializer.Deserialize<ServiceCatalog>(utf8);

    /// <summary>
    /// Writes a catalog with Bodu's reflection-based mapper.
    /// </summary>
    /// <param name="destination">The buffer that receives the UTF-8 bytes.</param>
    /// <param name="catalog">The catalog to write.</param>
    public static void WriteBodu(ArrayBufferWriter<byte> destination, ServiceCatalog catalog) =>
        TomlSerializer.Serialize(destination, catalog);

    /// <summary>
    /// Writes a catalog with Tomlyn's reflection-based mapper.
    /// </summary>
    /// <param name="destination">The buffer that receives the UTF-8 bytes.</param>
    /// <param name="catalog">The catalog to write.</param>
    public static void WriteTomlyn(ArrayBufferWriter<byte> destination, ServiceCatalog catalog) =>
        Encoding.UTF8.GetBytes(Tomlyn.TomlSerializer.Serialize(catalog), destination);

    /// <summary>
    /// Writes a catalog with Tomlyn's source-generated mapper.
    /// </summary>
    /// <param name="destination">The buffer that receives the UTF-8 bytes.</param>
    /// <param name="catalog">The catalog to write.</param>
    public static void WriteTomlynGenerated(ArrayBufferWriter<byte> destination, ServiceCatalog catalog) =>
        Encoding.UTF8.GetBytes(Tomlyn.TomlSerializer.Serialize(catalog, TomlynContext.Default.ServiceCatalog), destination);

    /// <summary>
    /// Writes a catalog with Nett's reflection-based mapper.
    /// </summary>
    /// <param name="destination">The buffer that receives the UTF-8 bytes.</param>
    /// <param name="catalog">The catalog to write.</param>
    public static void WriteNett(ArrayBufferWriter<byte> destination, ServiceCatalog catalog) =>
        Encoding.UTF8.GetBytes(Nett.Toml.WriteString(catalog), destination);

    /// <summary>
    /// Writes a catalog with Tomlet's reflection-based mapper.
    /// </summary>
    /// <param name="destination">The buffer that receives the UTF-8 bytes.</param>
    /// <param name="catalog">The catalog to write.</param>
    public static void WriteTomlet(ArrayBufferWriter<byte> destination, ServiceCatalog catalog) =>
        Encoding.UTF8.GetBytes(Tomlet.TomletMain.TomlStringFrom(catalog), destination);

    /// <summary>
    /// Writes a catalog with CsToml's source-generated mapper.
    /// </summary>
    /// <param name="destination">The buffer that receives the UTF-8 bytes.</param>
    /// <param name="catalog">The catalog to write.</param>
    public static void WriteCsToml(ArrayBufferWriter<byte> destination, ServiceCatalog catalog) =>
        CsToml.CsTomlSerializer.Serialize(ref destination, catalog, s_csTomlOptions);
}
