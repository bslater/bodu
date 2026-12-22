// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ConformanceReport.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Runs the vendored toml-test corpus against every library and prints how many cases each one passes.
/// </summary>
/// <remarks>
/// A valid case passes when the library reads every value the corpus pins, of the pinned kind; an invalid case passes
/// when the library rejects it with any exception. A valid case is rewritten when the library reads it correctly and what
/// it then writes, read by Bodu, still holds every value. A library that cannot select a TOML version is run against each
/// version's list as it is.
/// </remarks>
internal static class ConformanceReport
{
    /// <summary>The time a library is given to read one document.</summary>
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Prints the report as Markdown.
    /// </summary>
    /// <param name="corpus">The directory that holds the corpus.</param>
    /// <param name="listFailures">Whether to list every failing case as well.</param>
    public static void Run(string corpus, bool listFailures)
    {
        Console.WriteLine("| Library | 1.0 valid | 1.0 invalid | 1.0 rewritten | 1.1 valid | 1.1 invalid | 1.1 rewritten |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|---:|");
        var failures = new StringBuilder();
        foreach (TomlLibrary library in TomlLibrary.All)
        {
            var row = new StringBuilder($"| {library.Name} |");
            foreach (string version in (string[])["1.0.0", "1.1.0"])
            {
                string[] cases = [.. File.ReadLines(Path.Combine(corpus, $"files-toml-{version}")).Where(line => line.EndsWith(".toml", StringComparison.Ordinal))];
                foreach (string check in (string[])["valid", "invalid", "rewritten"])
                {
                    string[] selected = [.. cases.Where(line => line.StartsWith(check == "invalid" ? "invalid/" : "valid/", StringComparison.Ordinal))];
                    int passed = 0;
                    foreach (string path in selected)
                    {
                        string? problem = Check(library, corpus, path, version == "1.1.0", check == "rewritten");
                        if (problem is null)
                            passed++;
                        else
                            failures.AppendLine(CultureInfo.InvariantCulture, $"{library.Name}\t{version} {check}\t{path}\t{problem}");
                    }

                    row.Append(CultureInfo.InvariantCulture, $" {passed} / {selected.Length} |");
                }
            }

            Console.WriteLine(row);
        }

        if (listFailures)
            Console.WriteLine($"\n{failures}");
    }

    /// <summary>
    /// Runs one case.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="corpus">The directory that holds the corpus.</param>
    /// <param name="path">The case's path within the corpus.</param>
    /// <param name="v11">Whether to read the document as TOML 1.1.</param>
    /// <param name="rewrite">Whether to check what the library writes as well as what it reads.</param>
    /// <returns>What is wrong, or <see langword="null" /> when the case passes.</returns>
    private static string? Check(TomlLibrary library, string corpus, string path, bool v11, bool rewrite)
    {
        byte[] utf8 = File.ReadAllBytes(Path.Combine(corpus, path));
        bool valid = path.StartsWith("valid/", StringComparison.Ordinal);
        Task<object> read = Task.Run(() => library.Load(utf8, v11));
        try
        {
            if (!read.Wait(s_timeout))
                return "did not finish";
        }
        catch (AggregateException ex)
        {
            Exception error = ex.InnerException!;
            return valid ? $"rejected: {error.GetType().Name}: {error.Message.ReplaceLineEndings(" ")}" : null;
        }

        if (!valid)
            return "accepted";

        using JsonDocument expected = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(corpus, Path.ChangeExtension(path, ".json"))));
        string? problem = Compare(expected.RootElement, library.Convert(read.Result), "$");
        if (!rewrite || problem is not null) return problem;

        try
        {
            string written = library.Write(read.Result);
            TomlLibrary bodu = TomlLibrary.All[0];
            return Compare(expected.RootElement, bodu.Convert(bodu.Load(Encoding.UTF8.GetBytes(written), true)), "$");
        }
        catch (Exception ex)
        {
            return $"cannot be written and read back: {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}";
        }
    }

    /// <summary>
    /// Compares a value with the corpus's tagged JSON.
    /// </summary>
    /// <param name="expected">The expected value.</param>
    /// <param name="actual">The value read.</param>
    /// <param name="at">The value's location in the document.</param>
    /// <returns>The first difference, or <see langword="null" /> when the values match.</returns>
    private static string? Compare(JsonElement expected, object actual, string at)
    {
        if (expected.ValueKind == JsonValueKind.Array)
        {
            if (actual is not List<object> list) return $"{at}: {actual.GetType().Name} for an array";
            if (list.Count != expected.GetArrayLength()) return $"{at}: {list.Count} items for {expected.GetArrayLength()}";

            return expected.EnumerateArray().Select((item, index) => Compare(item, list[index], $"{at}[{index}]")).FirstOrDefault(problem => problem is not null);
        }

        JsonProperty[] properties = [.. expected.EnumerateObject()];
        if (properties.Length == 2 && properties.All(property => property.Value.ValueKind == JsonValueKind.String && property.Name is "type" or "value"))
        {
            string type = expected.GetProperty("type").GetString()!;
            string text = expected.GetProperty("value").GetString()!;
            return Matches(type, text, actual) ? null : $"{at}: {actual.GetType().Name} '{Convert.ToString(actual, CultureInfo.InvariantCulture)}' for {type} '{text}'";
        }

        if (actual is not Dictionary<string, object> table) return $"{at}: {actual.GetType().Name} for a table";
        if (table.Count != properties.Length) return $"{at}: {table.Count} keys for {properties.Length}";

        return properties
            .Select(property => table.TryGetValue(property.Name, out object? child) ? Compare(property.Value, child, $"{at}.{property.Name}") : $"{at}: no key '{property.Name}'")
            .FirstOrDefault(problem => problem is not null);
    }

    /// <summary>
    /// Determines whether a scalar has the kind and value the corpus pins.
    /// </summary>
    /// <param name="type">The pinned kind.</param>
    /// <param name="text">The pinned value.</param>
    /// <param name="actual">The scalar read.</param>
    /// <returns><see langword="true" /> when both match; otherwise <see langword="false" />.</returns>
    private static bool Matches(string type, string text, object actual) =>
        (type, actual) switch
        {
            ("string", string value) => value == text,
            ("integer", long value) => value == long.Parse(text, CultureInfo.InvariantCulture),
            ("float", double value) => value.Equals(ParseFloat(text)),
            ("bool", bool value) => value == bool.Parse(text),
            ("datetime", DateTimeOffset value) => value.UtcTicks == DateTimeOffset.Parse(Truncate(text), CultureInfo.InvariantCulture).UtcTicks,
            ("datetime-local", DateTime value) => value.Ticks == DateTime.Parse(Truncate(text), CultureInfo.InvariantCulture).Ticks,
            ("date-local", DateOnly value) => value == DateOnly.Parse(text, CultureInfo.InvariantCulture),
            ("time-local", TimeOnly value) => value == TimeOnly.Parse(Truncate(text), CultureInfo.InvariantCulture),
            _ => false,
        };

    /// <summary>
    /// Reads a float in the corpus's spelling.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number.</returns>
    private static double ParseFloat(string text) =>
        text switch
        {
            "inf" or "+inf" => double.PositiveInfinity,
            "-inf" => double.NegativeInfinity,
            "nan" or "+nan" or "-nan" => double.NaN,
            _ => double.Parse(text, CultureInfo.InvariantCulture),
        };

    /// <summary>
    /// Shortens a fraction of a second to the seven digits a tick can hold.
    /// </summary>
    /// <param name="text">The date and time.</param>
    /// <returns>The text with at most seven fractional digits.</returns>
    private static string Truncate(string text)
    {
        int dot = text.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0) return text;

        int end = dot + 1;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
            end++;

        return end - dot <= 8 ? text : text.Remove(dot + 8, end - dot - 8);
    }
}
