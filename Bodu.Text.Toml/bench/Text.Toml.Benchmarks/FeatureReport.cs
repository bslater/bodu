// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FeatureReport.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Bodu.Text.Toml.Nodes;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Asks every library the same questions about behavior that an API list does not answer, and prints the answers.
/// </summary>
internal static class FeatureReport
{
    /// <summary>A document whose comments, order, spacing and spellings a rewrite may or may not keep.</summary>
    private const string Formatted = "# Heading comment\nzebra = 0x1F   # trailing comment\napple = 'literal'\n\n[server]   # table comment\n# before port\nport = 8_080\nhosts = [\n  \"a\", # first\n  \"b\",\n]\ninline = { x = 1, y = 2 }\n\n[alpha]\nvalue = 1.50\n";

    /// <summary>A document with a comment in each of the usual places, each with a text of its own.</summary>
    private const string Commented = "# c01\nfirst = 1\n# c02\nsecond = 2 # c03\nlist = [\n  # c04\n  31,\n  32, # c05\n]\n\n# c06\n[server] # c07\n# c08\nhost = 4\n# c09\nport = 5\n\n# c10\n[[step]] # c11\n# c12\nid = 6\n\n# c13\n[[step]]\nid = 7\n# c14\n";

    /// <summary>A document with an error on lines 2 and 4.</summary>
    private const string TwoErrors = "a = 1\nb = @\nc = 3\nd = @\n";

    /// <summary>
    /// Where each comment of <see cref="Commented" /> stands. One on a line of its own belongs to what follows it, and
    /// one at the end of a line to what precedes it there, each given without its white space.
    /// </summary>
    private static readonly (string Comment, string Place, string Neighbor, bool OwnLine)[] s_comments =
    [
        ("# c01", "Above the first key of the document", "first=1", true),
        ("# c02", "Above a later key", "second=2", true),
        ("# c03", "After a value", "second=2", false),
        ("# c04", "Above an array element", "31", true),
        ("# c05", "After an array element", "32", false),
        ("# c06", "Above a `[table]` header", "[server]", true),
        ("# c07", "After a `[table]` header", "[server]", false),
        ("# c08", "Above the first key of a `[table]`", "host=4", true),
        ("# c09", "Above a later key of a `[table]`", "port=5", true),
        ("# c10", "Above the first `[[table]]` header", "[[step]]id=6", true),
        ("# c11", "After a `[[table]]` header", "[[step]]", false),
        ("# c12", "Above the first key of a `[[table]]`", "id=6", true),
        ("# c13", "Above a later `[[table]]` header", "[[step]]id=7", true),
        ("# c14", "At the end of the document", "", true),
    ];

    /// <summary>The mappers' round trips, in the order of <see cref="TomlLibrary.All" /> less Tommy, which has no mapper.</summary>
    private static readonly string[] s_mappers = ["Bodu", "Tomlyn", "Nett", "Tomlet", "CsToml"];

    /// <summary>
    /// The member types probed. The stack holds one element, because a mapper that reads its elements in order reverses it.
    /// </summary>
    private static readonly (string Name, Func<string, string?> Probe)[] s_types =
    [
        Probe((sbyte)-5),
        Probe(5UL),
        Probe((nint)5),
        Probe((Int128)5),
        Probe(new BigInteger(5)),
        Probe((Half)1.5),
        Probe(1.5m),
        Probe('c'),
        Probe(DayOfWeek.Friday),
        Probe<int?>(5),
        Probe(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e")),
        Probe(new Uri("https://example.com/a")),
        Probe(new Version(1, 2, 3)),
        Probe(TimeSpan.FromMinutes(90)),
        Probe(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified)),
        Probe(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(10))),
        Probe(new DateOnly(2026, 1, 2)),
        Probe(new TimeOnly(3, 4, 5)),
        Probe<byte[]>([1, 2, 3]),
        Probe<int[]>([1, 2]),
        Probe<int[][]>([[1], [2, 3]]),
        Probe<List<int>>([1, 2]),
        Probe<IReadOnlyList<int>>([1, 2]),
        Probe<IEnumerable<int>>([1, 2]),
        Probe<Collection<int>>([1, 2]),
        Probe<ObservableCollection<int>>([1, 2]),
        Probe(new LinkedList<int>([1, 2])),
        Probe(new Queue<int>([1, 2])),
        Probe(new Stack<int>([1])),
        Probe(new ConcurrentBag<int>([1])),
        Probe<HashSet<int>>([1, 2]),
        Probe<ISet<int>>(new HashSet<int> { 1, 2 }),
        Probe<IReadOnlySet<int>>(new HashSet<int> { 1, 2 }),
        Probe<ImmutableArray<int>>([1, 2]),
        Probe<ImmutableList<int>>([1, 2]),
        Probe<ImmutableHashSet<int>>([1, 2]),
        Probe(new[] { 1, 2 }.ToFrozenSet()),
        Probe(new Dictionary<string, int> { ["a"] = 1 }),
        Probe<IReadOnlyDictionary<string, int>>(new Dictionary<string, int> { ["a"] = 1 }),
        Probe(new Dictionary<int, int> { [1] = 2 }),
        Probe(new SortedDictionary<string, int> { ["a"] = 1 }),
        Probe(new ConcurrentDictionary<string, int> { ["a"] = 1 }),
        Probe(ImmutableDictionary<string, int>.Empty.Add("a", 1)),
        Probe(new Dictionary<string, int> { ["a"] = 1 }.ToFrozenDictionary()),
        Probe(new KeyValuePair<string, int>("a", 1)),
        Probe((1, "two")),
    ];

    /// <summary>
    /// Prints every report.
    /// </summary>
    public static void Run()
    {
        ReportRewrites();
        ReportComments();
        ReportErrors();
        ReportDepth();
        ReportTypes();
    }

    /// <summary>
    /// Reads a deeply nested array; run in a process of its own, because a stack overflow ends the process.
    /// </summary>
    /// <param name="name">The library's name.</param>
    /// <param name="depth">The number of arrays to nest.</param>
    public static void ReadNested(string name, int depth)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes($"a = {new string('[', depth)}{new string(']', depth)}\n");
        TomlLibrary library = TomlLibrary.All.Single(item => item.Name == name);
        try
        {
            object document = library.Load(utf8, false);
            Console.Write("reads it");
            Console.Out.Flush();
            _ = library.Write(document);
            Console.Write(" and writes it");
        }
        catch (Exception ex)
        {
            Console.Write($"{ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}");
        }
    }

    /// <summary>
    /// Prints what each document model keeps of a formatted document when it is read and written back.
    /// </summary>
    private static void ReportRewrites()
    {
        Console.WriteLine("## Read and write back\n\n| Library | Comments kept (of 5) | Order kept | Byte for byte |\n|---|---:|---|---|");
        byte[] utf8 = Encoding.UTF8.GetBytes(Formatted);
        var written = new StringBuilder();
        foreach ((string name, Func<byte[], string> rewrite) in Rewriters())
        {
            string output = rewrite(utf8);
            int comments = ((string[])["# Heading comment", "# trailing comment", "# table comment", "# before port", "# first"]).Count(output.Contains);
            bool ordered = output.IndexOf("zebra", StringComparison.Ordinal) < output.IndexOf("apple", StringComparison.Ordinal) && output.IndexOf("server", StringComparison.Ordinal) < output.IndexOf("alpha", StringComparison.Ordinal);
            Console.WriteLine($"| {name} | {comments} | {YesNo(ordered)} | {YesNo(output == Formatted)} |");
            written.AppendLine(CultureInfo.InvariantCulture, $"--- {name}\n{output}");
        }

        Console.WriteLine($"\n```text\n{written}```\n");
    }

    /// <summary>
    /// Prints where each comment of <see cref="Commented" /> stands after each document model has read and written it.
    /// </summary>
    private static void ReportComments()
    {
        (string Name, string Output)[] outputs = [.. Rewriters().Select(item => (item.Name, item.Rewrite(Encoding.UTF8.GetBytes(Commented))))];
        Console.WriteLine("## Where each comment goes\n");
        Console.WriteLine($"| Comment | {string.Join(" | ", outputs.Select(item => item.Name))} |\n|---|{string.Concat(outputs.Select(_ => "---|"))}");
        foreach ((string comment, string place, string neighbor, bool ownLine) in s_comments)
            Console.WriteLine($"| {place} | {string.Join(" | ", outputs.Select(item => FindComment(item.Output, comment, neighbor, ownLine)))} |");

        Console.WriteLine($"\n```text\n{string.Join('\n', outputs.Select(item => $"--- {item.Name}\n{item.Output}"))}```\n");
    }

    /// <summary>
    /// Determines whether a comment is still in a document, and still beside what it was written beside.
    /// </summary>
    /// <param name="output">The document written.</param>
    /// <param name="comment">The comment.</param>
    /// <param name="neighbor">
    /// What the comment stood beside, without white space; empty for the end of the document.
    /// </param>
    /// <param name="ownLine"><see langword="true" /> when the comment had a line of its own.</param>
    /// <returns>"kept", "moved" or "lost".</returns>
    private static string FindComment(string output, string comment, string neighbor, bool ownLine)
    {
        int start = output.IndexOf(comment, StringComparison.Ordinal);
        if (start < 0)
            return "lost";

        string before = Compact(output[(output.LastIndexOf('\n', start) + 1)..start]);
        string after = Compact(output[start..]);
        bool kept = ownLine
            ? before.Length == 0 && (neighbor.Length == 0 ? after.Length == 0 : after.StartsWith(neighbor, StringComparison.Ordinal))
            : before.Contains(neighbor, StringComparison.Ordinal);
        return kept ? "kept" : "moved";
    }

    /// <summary>
    /// Removes the comments and the white space of part of a document.
    /// </summary>
    /// <param name="text">The text, which holds no number sign but those that start a comment.</param>
    /// <returns>What is left.</returns>
    private static string Compact(string text) =>
        string.Concat(text.Split('\n').Select(line => line.Split('#')[0]).SelectMany(line => line).Where(character => !char.IsWhiteSpace(character)));

    /// <summary>
    /// Lists the ways of reading a document into a model and writing it back.
    /// </summary>
    /// <returns>Each way's name and the function that rewrites a document's UTF-8 bytes.</returns>
    private static IEnumerable<(string Name, Func<byte[], string> Rewrite)> Rewriters() =>
        TomlLibrary.All
            .Select(library => (library.Name, (Func<byte[], string>)(bytes => library.Write(library.Load(bytes, false)))))
            .Append(("Bodu, comments preserved", RewriteBoduWithComments))
            .Append(("Tomlyn, metadata store", RewriteTomlynWithMetadata))
            .Append(("Tomlyn, syntax tree", bytes => Tomlyn.Parsing.SyntaxParser.Parse(Encoding.UTF8.GetString(bytes)).ToString()!));

    /// <summary>
    /// Rewrites a document through Bodu's mutable model, asked to preserve comments.
    /// </summary>
    /// <param name="bytes">The document's UTF-8 bytes.</param>
    /// <returns>The document written.</returns>
    private static string RewriteBoduWithComments(byte[] bytes) =>
        TomlNode.Parse(bytes, new TomlNodeOptions { PreserveComments = true })!.ToString();

    /// <summary>
    /// Prints how each library reports a document with two errors.
    /// </summary>
    private static void ReportErrors()
    {
        Console.WriteLine("## A document with errors on lines 2 and 4\n");
        byte[] utf8 = Encoding.UTF8.GetBytes(TwoErrors);
        foreach (TomlLibrary library in TomlLibrary.All)
        {
            try
            {
                _ = library.Load(utf8, false);
                Console.WriteLine($"- {library.Name}: accepted");
            }
            catch (Exception ex)
            {
                string details = ex switch
                {
                    TomlFormatException bodu => $"line {bodu.LineNumber}, column {bodu.ColumnNumber}, offset {bodu.Offset}",
                    Tomlyn.TomlException tomlyn => $"line {tomlyn.Line}, column {tomlyn.Column}, offset {tomlyn.Offset}; {tomlyn.Diagnostics.Count} diagnostics",
                    Tommy.TomlParseException tommy => string.Join("; ", tommy.SyntaxErrors.Select(error => $"line {error.Line}, column {error.Column}")),
                    CsToml.Error.CsTomlSerializeException csToml => string.Join("; ", csToml.ParseExceptions!.Select(error => $"line {error.LineNumber}")),
                    _ => "no position members",
                };
                Console.WriteLine($"- {library.Name}: {ex.GetType().Name} [{details}] {ex.Message.ReplaceLineEndings(" ")}");
            }
        }

        Console.WriteLine($"- Tomlyn syntax tree: {Tomlyn.Parsing.SyntaxParser.Parse(TwoErrors).Diagnostics.Count} diagnostics\n");
    }

    /// <summary>
    /// Prints what each library does with arrays nested too deeply for a recursive reader's stack.
    /// </summary>
    private static void ReportDepth()
    {
        Console.WriteLine("## Nested arrays\n");
        foreach (TomlLibrary library in TomlLibrary.All)
        {
            foreach (int depth in (int[])[60, 1_000, 100_000])
            {
                string result = RunChild("nested", library.Name, depth);
                Console.WriteLine($"- {library.Name}, {depth}: {result[..Math.Min(200, result.Length)]}");
            }
        }

        Console.WriteLine();
    }

    /// <summary>
    /// Writes and reads one member with one mapper; run in a process of its own, because a stack overflow ends the process.
    /// </summary>
    /// <param name="mapper">The mapper's library.</param>
    /// <param name="index">The member's position in <see cref="s_types" />.</param>
    public static void ProbeType(string mapper, int index)
    {
        try
        {
            Console.Write(s_types[index].Probe(mapper) ?? "yes");
        }
        catch (Exception ex)
        {
            Exception root = ex is System.Reflection.TargetInvocationException or TypeInitializationException ? ex.InnerException! : ex;
            Console.Write($"{root.GetType().Name}: {root.Message.ReplaceLineEndings(" ")}");
        }
    }

    /// <summary>
    /// Prints which member types each mapper writes and reads back unchanged.
    /// </summary>
    private static void ReportTypes()
    {
        string[,] answers = new string[s_types.Length, s_mappers.Length];
        Parallel.For(0, answers.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, cell =>
            answers[cell / s_mappers.Length, cell % s_mappers.Length] = RunChild("type", s_mappers[cell % s_mappers.Length], cell / s_mappers.Length));

        Console.WriteLine($"## Member types\n\n| Type | {string.Join(" | ", s_mappers)} |\n|---|{string.Concat(s_mappers.Select(_ => "---|"))}");
        var notes = new StringBuilder();
        for (int type = 0; type < s_types.Length; type++)
        {
            Console.Write($"| `{s_types[type].Name}` |");
            for (int mapper = 0; mapper < s_mappers.Length; mapper++)
            {
                string answer = answers[type, mapper];
                Console.Write($" {YesNo(answer == "yes")} |");
                if (answer != "yes")
                    notes.AppendLine(CultureInfo.InvariantCulture, $"{s_mappers[mapper]} {s_types[type].Name}: {answer[..Math.Min(260, answer.Length)]}");
            }

            Console.WriteLine();
        }

        Console.WriteLine($"\n```text\n{notes}```");
    }

    /// <summary>
    /// Runs one probe in a process of its own.
    /// </summary>
    /// <param name="verb">The probe.</param>
    /// <param name="library">The library's name.</param>
    /// <param name="number">The probe's number.</param>
    /// <returns>What the probe printed, followed by how the process ended when it did not end by itself.</returns>
    private static string RunChild(string verb, string library, int number)
    {
        using Process child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [typeof(FeatureReport).Assembly.Location, verb, library, number.ToString(CultureInfo.InvariantCulture)]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> error = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromSeconds(20)))
        {
            child.Kill();
            return $"{output.Result} did not finish".TrimStart();
        }

        return child.ExitCode == 0 ? output.Result : $"{output.Result} process ended: {error.Result.Split('\n')[0]}".TrimStart();
    }

    /// <summary>
    /// Describes the probe of one member type.
    /// </summary>
    /// <typeparam name="T">The member's type.</typeparam>
    /// <param name="value">The member's value.</param>
    /// <returns>The type's name, and the function that returns what a mapper gets wrong or <see langword="null" />.</returns>
    private static (string Name, Func<string, string?> Probe) Probe<T>(T value) =>
        (Name(typeof(T)), mapper =>
        {
            string expected = Describe(value);
            string actual = Describe(RoundTrip(mapper, new ValueHolder<T> { Value = value }).Value);
            return actual == expected ? null : $"wrote and read {actual} for {expected}";
        });

    /// <summary>
    /// Rewrites a document through Tomlyn's document model with a metadata store, which carries comments and spellings.
    /// </summary>
    /// <param name="utf8">The document's UTF-8 bytes.</param>
    /// <returns>The document Tomlyn writes.</returns>
    private static string RewriteTomlynWithMetadata(byte[] utf8)
    {
        var options = new Tomlyn.TomlSerializerOptions { MetadataStore = new Tomlyn.Serialization.TomlMetadataStore() };
        return Tomlyn.TomlSerializer.Serialize(Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(new MemoryStream(utf8), options)!, options);
    }

    /// <summary>
    /// Writes a holder with a mapper and reads it back.
    /// </summary>
    /// <typeparam name="T">The holder's type.</typeparam>
    /// <param name="mapper">The mapper's library.</param>
    /// <param name="value">The holder.</param>
    /// <returns>The holder read back.</returns>
    private static T RoundTrip<T>(string mapper, T value)
    {
        switch (mapper)
        {
            case "Bodu":
                return TomlSerializer.Deserialize<T>(TomlSerializer.Serialize(value));

            case "Tomlyn":
                return Tomlyn.TomlSerializer.Deserialize<T>(Tomlyn.TomlSerializer.Serialize(value))!;

            case "Nett":
                return Nett.Toml.ReadString<T>(Nett.Toml.WriteString(value));

            case "Tomlet":
                return Tomlet.TomletMain.To<T>(Tomlet.TomletMain.TomlStringFrom(value)!);

            default:
                var buffer = new ArrayBufferWriter<byte>();
                CsToml.CsTomlSerializer.Serialize(ref buffer, value);
                return CsToml.CsTomlSerializer.Deserialize<T>(buffer.WrittenSpan);
        }
    }

    /// <summary>
    /// Describes a value so that two of them can be compared.
    /// </summary>
    /// <typeparam name="T">The value's declared type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The value's text.</returns>
    private static string Describe<T>(T value) =>
        value switch
        {
            null => "null",
            DateTime moment => moment.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset moment => moment.ToString("O", CultureInfo.InvariantCulture),
            string or IFormattable or Uri or Version or System.Runtime.CompilerServices.ITuple => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => JsonSerializer.Serialize(value),
        };

    /// <summary>
    /// Spells a type as C# does.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The spelling.</returns>
    private static string Name(Type type)
    {
        if (type.IsArray) return $"{Name(type.GetElementType()!)}[]";
        if (Nullable.GetUnderlyingType(type) is Type underlying) return $"{Name(underlying)}?";
        if (!type.IsGenericType) return type.Name;

        return $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>";
    }

    /// <summary>
    /// Spells an answer.
    /// </summary>
    /// <param name="value">The answer.</param>
    /// <returns>The word.</returns>
    private static string YesNo(bool value) =>
        value ? "yes" : "no";
}
