// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTableTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Ini.Reader;

/// <summary>
/// Provides tests for <see cref="IniEntryTable" />, the normalized document the serializer binds from, held to
/// <see cref="IniNormalizedDocument" />, which it replaced on that path: the same sections, keys and values in the same
/// order under every duplicate policy, and the same exceptions.
/// </summary>
[TestClass]
public sealed partial class IniEntryTableTests
{
    /// <summary>The seed of the random documents, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>Every combination of the duplicate-key and duplicate-section policies.</summary>
    private static readonly IniDocumentOptions[] s_policies =
    [
        .. from IniDuplicateKeyBehavior keys in Enum.GetValues<IniDuplicateKeyBehavior>()
           from IniDuplicateSectionBehavior sections in Enum.GetValues<IniDuplicateSectionBehavior>()
           select new IniDocumentOptions { DuplicateKeyBehavior = keys, DuplicateSectionBehavior = sections },
    ];

    /// <summary>
    /// Documents that exercise the normalization: global keys, merged and repeated sections, duplicate keys, keys that
    /// collide with sections, comments, line endings, white space, a byte order mark, and text beyond ASCII, valid UTF-8
    /// or not.
    /// </summary>
    private static readonly string[] s_documents =
    [
        string.Empty,
        "a=1\n",
        "a=1\nb=2\na=3\n",
        "[s]\nk=v\n[t]\nk=w\n[s]\nk=x\nj=y\n",
        "g=1\n[s]\n[s]\na=b\n",
        "s=global\n[s]\nk=v\n",
        "; comment\n# hash\n[ spaced ]\n key = value with spaces \n\tk2\t=\tv2\t\n",
        "a=1\r\nb=2\r\n[s]\r\nc=3",
        "\uFEFFa=1\n",
        "[Caf\u00E9]\nn\u00E4me=v\u00E4lue\nN\u00C4ME=other\nn\u00E4me=again\n",
        "[x]\na=\nb==\nc=a=b\n",
        "[A]\n[a]\nk=1\nK=2\n",
        "[s]\nk=1\n[s]\nk=2\n",
        "k=1\n[k]\n",
        "[]\na=1\n",
        "[s]\n=v\n",
        "noequals\n",
        "[open\nk=v\n",
        "[s] trailing\n",
    ];

    /// <summary>
    /// Gets the edge documents, as UTF-8.
    /// </summary>
    internal static IEnumerable<byte[]> EdgeDocuments => s_documents.Select(static document => Encoding.UTF8.GetBytes(document));

    /// <summary>
    /// Describes what <see cref="IniEntryTable" /> makes of a document: its sections, keys and values in order, or the
    /// exception it throws.
    /// </summary>
    /// <param name="utf8Ini">The document.</param>
    /// <param name="options">The duplicate policies.</param>
    /// <returns>The description.</returns>
    private static string DescribeTable(byte[] utf8Ini, IniDocumentOptions options)
    {
        var table = new IniEntryTable(utf8Ini);
        try
        {
            table.Fill(options);
            return DescribeFilled(ref table);
        }
        catch (IniFormatException ex)
        {
            return DescribeException(ex);
        }
        finally
        {
            table.Dispose();
        }
    }

    /// <summary>
    /// Describes a filled table: its sections, keys and values in order.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The description.</returns>
    private static string DescribeFilled(scoped ref IniEntryTable table)
    {
        var text = new StringBuilder("global:");
        AppendEntries(ref table, IniEntryTable.GlobalSection, text);
        for (int section = 1; section <= table.NamedSectionCount; section++)
        {
            text.Append(" [").Append(Encoding.UTF8.GetString(table.GetSectionName(section))).Append("]:");
            AppendEntries(ref table, section, text);
        }

        return text.ToString();
    }

    /// <summary>
    /// Describes what <see cref="IniNormalizedDocument" /> makes of a document, in the form of
    /// <see cref="DescribeTable" />.
    /// </summary>
    /// <param name="utf8Ini">The document.</param>
    /// <param name="options">The duplicate policies.</param>
    /// <returns>The description.</returns>
    private static string DescribeDocument(byte[] utf8Ini, IniDocumentOptions options)
    {
        try
        {
            IniNormalizedDocument document = IniNormalizedDocument.Parse(utf8Ini, IniReaderOptions.Default, options);
            var text = new StringBuilder("global:");
            AppendEntries(document.GlobalEntries, text);
            foreach (IniNormalizedSection section in document.Sections)
            {
                text.Append(" [").Append(section.Name).Append("]:");
                AppendEntries(section.Entries, text);
            }

            return text.ToString();
        }
        catch (IniFormatException ex)
        {
            return DescribeException(ex);
        }
    }

    /// <summary>
    /// Appends the entries of a section of a table to a description.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="section">The section.</param>
    /// <param name="text">The description.</param>
    private static void AppendEntries(scoped ref IniEntryTable table, int section, StringBuilder text)
    {
        for (int entry = table.FirstEntry(section); entry >= 0; entry = table.NextEntry(entry))
        {
            string key = Encoding.UTF8.GetString(table.GetKey(entry));
            Assert.AreEqual(Ascii.IsValid(table.GetKey(entry)), table.IsKeyAscii(entry), key);
            text.Append(' ').Append(key).Append('=').Append(Encoding.UTF8.GetString(table.GetValue(entry))).Append(';');
        }
    }

    /// <summary>
    /// Appends the entries of a section of a normalized document to a description.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="text">The description.</param>
    private static void AppendEntries(List<KeyValuePair<string, string>> entries, StringBuilder text)
    {
        foreach ((string key, string value) in entries)
            text.Append(' ').Append(key).Append('=').Append(value).Append(';');
    }

    /// <summary>
    /// Describes an exception: its type, message, line and offset.
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The description.</returns>
    private static string DescribeException(IniFormatException ex) =>
        string.Create(CultureInfo.InvariantCulture, $"{ex.GetType().Name}: {ex.Message} line {ex.LineNumber} offset {ex.Offset}");

    /// <summary>
    /// Creates a document for each shape of an entry line: spaces and tabs before the key, around the <c>=</c> and after
    /// the value or not; a key that is plain, holds a space, lies beyond ASCII, is empty, or opens a comment or a
    /// section; the <c>=</c> or none; a value that is empty, plain, holds a <c>=</c>, a comment's opening or text beyond
    /// ASCII; and each line ending or none. Each line follows, in turn, nothing, an entry, a comment, a blank line, a
    /// section header or an entry of the same key, and is followed, when it has a line ending, by nothing, another
    /// entry, or itself again.
    /// </summary>
    /// <returns>The documents, as UTF-8.</returns>
    internal static IEnumerable<byte[]> CreateEntryLineDocuments()
    {
        string[] leads = [string.Empty, " \t"];
        string[] keys = ["k", "k k", "\u00E9", string.Empty, ";c", "#h", "[s]"];
        string[] gaps = [string.Empty, " \t"];
        string[] separators = ["=", string.Empty];
        string[] values = [string.Empty, "v", "a=b", "; c", "\u00E9t\u00E9"];
        string[] endings = ["\n", "\r\n", "\r", string.Empty];
        string[] befores = [string.Empty, "a=1\n", "; c\n", "\n", "[s]\n", "k=0\n"];
        int index = 0;
        foreach (string lead in leads)
        {
            foreach (string key in keys)
            {
                foreach (string before in gaps)
                {
                    foreach (string separator in separators)
                    {
                        foreach (string after in gaps)
                        {
                            foreach (string value in values)
                            {
                                foreach (string trail in gaps)
                                {
                                    foreach (string ending in endings)
                                    {
                                        string line = lead + key + before + separator + after + value + trail;
                                        string next = ending.Length == 0 ? string.Empty : (index % 3) switch
                                        {
                                            0 => string.Empty,
                                            1 => "z=9\n",
                                            _ => line + "\n",
                                        };

                                        yield return Encoding.UTF8.GetBytes(befores[index++ % befores.Length] + line + ending + next);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Creates seeded random documents: lines of sections, keys and values drawn from a few names so that sections and
    /// keys repeat, with comments, blank lines, white space, text beyond ASCII and bytes that are not valid UTF-8.
    /// </summary>
    /// <param name="count">The number of documents.</param>
    /// <returns>The documents.</returns>
    internal static List<byte[]> CreateRandomDocuments(int count)
    {
        string[] names = ["a", "A", "b", "s", "S", "k", "x y", "\u00E9", "\u00C9", "s2", string.Empty];
        string[] values = [string.Empty, "1", "v", " v ", "a=b", "\u00E9t\u00E9", "x;y", "#z"];
        var random = new Random(Seed);
        var documents = new List<byte[]>(count);
        for (int d = 0; d < count; d++)
        {
            var bytes = new List<byte>();
            int lines = random.Next(1, 14);
            for (int line = 0; line < lines; line++)
            {
                string text = random.Next(10) switch
                {
                    0 or 1 => "[" + names[random.Next(names.Length)] + "]",
                    2 => "; " + values[random.Next(values.Length)],
                    3 => string.Empty,
                    _ => names[random.Next(names.Length)] + (random.Next(3) == 0 ? " = " : "=") + values[random.Next(values.Length)],
                };

                bytes.AddRange(Encoding.UTF8.GetBytes(text));
                if (random.Next(25) == 0)
                    bytes.Add((byte)(0x80 + random.Next(0x80)));

                bytes.AddRange(random.Next(4) == 0 ? "\r\n"u8.ToArray() : "\n"u8.ToArray());
            }

            documents.Add([.. bytes]);
        }

        return documents;
    }
}
