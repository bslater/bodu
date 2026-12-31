// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLibrary.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Adapts one library's document model to a common shape, so that one check can be asked of every library.
/// </summary>
/// <param name="Name">The library's name.</param>
/// <param name="SelectsVersion">
/// <see langword="true" /> when the library can be told which TOML version to read; otherwise <see langword="false" />.
/// </param>
/// <param name="Load">
/// Reads a document's UTF-8 bytes into the library's own document model, as TOML 1.1 when the flag is set and the
/// library allows the choice.
/// </param>
/// <param name="Convert">
/// Converts a loaded document into tables (<see cref="Dictionary{TKey, TValue}" />), arrays (<see cref="List{T}" />) and
/// scalars.
/// </param>
/// <param name="Write">Writes a loaded document with the library's own writer.</param>
/// <remarks>
/// A library that takes bytes or a stream is given them. Tomlet and Tommy take only text, which is decoded the way
/// <see cref="File.ReadAllText(string)" /> decodes it: an invalid byte sequence becomes U+FFFD.
/// </remarks>
internal sealed record TomlLibrary(string Name, bool SelectsVersion, Func<byte[], bool, object> Load, Func<object, object> Convert, Func<object, string> Write)
{
    /// <summary>
    /// Gets the libraries that read the whole of TOML, in order of downloads after Bodu.
    /// </summary>
    /// <value>Every compared library except Carbon.Toml, which reads only tables, basic strings and string arrays.</value>
    public static IReadOnlyList<TomlLibrary> All { get; } =
    [
        new(
            "Bodu",
            true,
            (utf8, v11) => TomlDocument.Parse(utf8, new TomlDocumentOptions { SpecVersion = v11 ? TomlSpecVersion.V1_1 : TomlSpecVersion.V1_0 }),
            document => FromBodu(((TomlDocument)document).RootElement),
            WriteBodu),
        new(
            "Tomlyn",
            false,
            (utf8, _) => Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(new MemoryStream(utf8))!,
            FromTomlyn,
            document => Tomlyn.TomlSerializer.Serialize((Tomlyn.Model.TomlTable)document)),
        new(
            "Nett",
            false,
            (utf8, _) => Nett.Toml.ReadStream(new MemoryStream(utf8)),
            document => FromNett((Nett.TomlTable)document),
            document => Nett.Toml.WriteString((Nett.TomlTable)document)),
        new(
            "Tomlet",
            true,
            (utf8, v11) => new Tomlet.TomlParser(new Tomlet.TomlParserOptions { SpecVersion = v11 ? Tomlet.TomlSpecVersion.Toml1_1 : Tomlet.TomlSpecVersion.Toml1_0 }).Parse(Decode(utf8)),
            document => FromTomlet((Tomlet.Models.TomlDocument)document),
            document => ((Tomlet.Models.TomlDocument)document).SerializedValue),
        new(
            "Tommy",
            false,
            (utf8, _) => Tommy.TOML.Parse(new StringReader(Decode(utf8))),
            document => FromTommy((Tommy.TomlTable)document),
            WriteTommy),
        new(
            "CsToml",
            true,
            (utf8, v11) => CsToml.CsTomlSerializer.Deserialize<CsToml.TomlDocument>(utf8, CsToml.CsTomlSerializerOptions.Default with { Spec = v11 ? CsToml.TomlSpec.Version110 : CsToml.TomlSpec.Version100 }),
            document => FromObject(((CsToml.TomlDocument)document).ToDictionary<string, object>()),
            WriteCsToml),
    ];

    /// <summary>
    /// Decodes a document as <see cref="File.ReadAllText(string)" /> does, without looking for UTF-16 or UTF-32 marks.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The text, without a leading byte-order mark.</returns>
    private static string Decode(byte[] utf8) =>
        Encoding.UTF8.GetString(utf8.AsSpan().StartsWith("\uFEFF"u8) ? utf8.AsSpan(3) : utf8);

    /// <summary>
    /// Writes a document with Bodu.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The document Bodu writes.</returns>
    private static string WriteBodu(object document)
    {
        var buffer = new ArrayBufferWriter<byte>();
        ((TomlDocument)document).RootElement.WriteTo(new Utf8TomlWriter(buffer));
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Writes a document with Tommy.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The document Tommy writes.</returns>
    private static string WriteTommy(object document)
    {
        using var writer = new StringWriter();
        ((Tommy.TomlTable)document).WriteTo(writer);
        return writer.ToString();
    }

    /// <summary>
    /// Writes a document with CsToml.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The document CsToml writes.</returns>
    private static string WriteCsToml(object document)
    {
        var buffer = new ArrayBufferWriter<byte>();
        CsToml.CsTomlSerializer.Serialize(ref buffer, (CsToml.TomlDocument)document);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Converts a Bodu element.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The common shape of the element.</returns>
    private static object FromBodu(TomlElement element)
    {
        switch (element.ValueKind)
        {
            case TomlValueKind.Table:
                var table = new Dictionary<string, object>();
                foreach (TomlProperty property in element.EnumerateObject())
                    table.Add(property.Name, FromBodu(property.Value));

                return table;

            case TomlValueKind.Array:
                var array = new List<object>();
                foreach (TomlElement item in element.EnumerateArray())
                    array.Add(FromBodu(item));

                return array;

            case TomlValueKind.String: return element.GetString();
            case TomlValueKind.Integer: return element.GetInt64();
            case TomlValueKind.Float: return element.GetDouble();
            case TomlValueKind.Boolean: return element.GetBoolean();
            case TomlValueKind.OffsetDateTime: return element.GetDateTimeOffset();
            case TomlValueKind.LocalDateTime: return element.GetDateTime();
            case TomlValueKind.LocalDate: return element.GetDateOnly();
            case TomlValueKind.LocalTime: return element.GetTimeOnly();
            default: throw new NotSupportedException(element.ValueKind.ToString());
        }
    }

    /// <summary>
    /// Converts a value of Tomlyn's document model.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The common shape of the value.</returns>
    private static object FromTomlyn(object value) =>
        value switch
        {
            Tomlyn.Model.TomlTable table => table.ToDictionary(pair => pair.Key, pair => FromTomlyn(pair.Value)),
            Tomlyn.Model.TomlTableArray tables => tables.Select(FromTomlyn).ToList(),
            Tomlyn.Model.TomlArray array => array.Select(item => FromTomlyn(item!)).ToList(),
            Tomlyn.TomlDateTime { Kind: Tomlyn.TomlDateTimeKind.LocalDateTime } local => local.DateTime.DateTime,
            Tomlyn.TomlDateTime { Kind: Tomlyn.TomlDateTimeKind.LocalDate } date => DateOnly.FromDateTime(date.DateTime.DateTime),
            Tomlyn.TomlDateTime { Kind: Tomlyn.TomlDateTimeKind.LocalTime } time => TimeOnly.FromDateTime(time.DateTime.DateTime),
            Tomlyn.TomlDateTime offset => offset.DateTime,
            _ => value,
        };

    /// <summary>
    /// Converts a value of Nett's document model.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The common shape of the value.</returns>
    private static object FromNett(Nett.TomlObject value) =>
        value switch
        {
            Nett.TomlTable table => table.Rows.ToDictionary(pair => pair.Key, pair => FromNett(pair.Value)),
            Nett.TomlTableArray tables => tables.Items.Select(FromNett).ToList(),
            Nett.TomlArray array => array.Items.Select(FromNett).ToList(),
            Nett.TomlString text => text.Value,
            Nett.TomlInt integer => integer.Value,
            Nett.TomlFloat number => number.Value,
            Nett.TomlBool boolean => boolean.Value,
            Nett.TomlOffsetDateTime offset => offset.Value,
            Nett.TomlLocalDateTime local => local.Value,
            Nett.TomlLocalDate date => DateOnly.FromDateTime(date.Value),
            Nett.TomlLocalTime time => TimeOnly.FromTimeSpan(time.Value),
            _ => throw new NotSupportedException(value.ReadableTypeName),
        };

    /// <summary>
    /// Converts a value of Tomlet's document model.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The common shape of the value.</returns>
    private static object FromTomlet(Tomlet.Models.TomlValue value) =>
        value switch
        {
            Tomlet.Models.TomlTable table => table.Entries.ToDictionary(pair => pair.Key, pair => FromTomlet(pair.Value)),
            Tomlet.Models.TomlArray array => array.ArrayValues.Select(FromTomlet).ToList(),
            Tomlet.Models.TomlString text => text.Value,
            Tomlet.Models.TomlLong integer => integer.Value,
            Tomlet.Models.TomlDouble number => number.Value,
            Tomlet.Models.TomlBoolean boolean => boolean.Value,
            Tomlet.Models.TomlOffsetDateTime offset => offset.Value,
            Tomlet.Models.TomlLocalDateTime local => local.Value,
            Tomlet.Models.TomlLocalDate date => DateOnly.FromDateTime(date.Value),
            Tomlet.Models.TomlLocalTime time => TimeOnly.FromTimeSpan(time.Value),
            _ => throw new NotSupportedException(value.GetType().Name),
        };

    /// <summary>
    /// Converts a node of Tommy's document model.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The common shape of the node.</returns>
    private static object FromTommy(Tommy.TomlNode node) =>
        node switch
        {
            Tommy.TomlTable table => table.RawTable.ToDictionary(pair => pair.Key, pair => FromTommy(pair.Value)),
            Tommy.TomlArray array => array.RawArray.Select(FromTommy).ToList(),
            Tommy.TomlString text => text.Value,
            Tommy.TomlInteger integer => integer.Value,
            Tommy.TomlFloat number => number.Value,
            Tommy.TomlBoolean boolean => boolean.Value,
            Tommy.TomlDateTimeOffset offset => offset.Value,
            Tommy.TomlDateTimeLocal { Style: Tommy.TomlDateTimeLocal.DateTimeStyle.Date } date => DateOnly.FromDateTime(date.Value),
            Tommy.TomlDateTimeLocal { Style: Tommy.TomlDateTimeLocal.DateTimeStyle.Time } time => TimeOnly.FromDateTime(time.Value),
            Tommy.TomlDateTimeLocal local => local.Value,
            _ => throw new NotSupportedException(node.GetType().Name),
        };

    /// <summary>
    /// Converts the plain objects CsToml reads a document into.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The common shape of the value.</returns>
    private static object FromObject(object value)
    {
        switch (value)
        {
            case string:
                return value;

            case System.Collections.IDictionary dictionary:
                var table = new Dictionary<string, object>();
                foreach (System.Collections.DictionaryEntry entry in dictionary)
                    table.Add(entry.Key.ToString()!, FromObject(entry.Value!));

                return table;

            case System.Collections.IEnumerable sequence:
                return sequence.Cast<object>().Select(FromObject).ToList();

            default:
                return value;
        }
    }
}
