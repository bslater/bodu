// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlElementTests.WriteTo.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Document;

/// <summary>
/// Verifies <see cref="TomlElement.WriteTo" />, which renders a document as it goes when it starts one, against
/// <see cref="WriteThroughPublicCalls" />, which writes the same element through the writer's public methods and so
/// buffers it: the same bytes, byte counts and exceptions, and the same writer afterwards.
/// </summary>
public partial class TomlElementTests
{
    /// <summary>
    /// Gets documents whose layout depends on where their tables and arrays sit, each with the text it is written as.
    /// </summary>
    /// <value>The rows.</value>
    public static IEnumerable<object[]> WrittenLayoutRows
    {
        get
        {
            yield return [new ValidKat<string, string>("empty document", string.Empty, string.Empty)];
            yield return [new ValidKat<string, string>("every scalar kind", "a = 'x'\nb = 1\nc = 1.5\nd = true\ne = 2026-01-02T03:04:05Z\nf = 2026-01-02T03:04:05\ng = 2026-01-02\nh = 03:04:05\n", "a = \"x\"\nb = 1\nc = 1.5\nd = true\ne = 2026-01-02T03:04:05Z\nf = 2026-01-02T03:04:05\ng = 2026-01-02\nh = 03:04:05\n")];
            yield return [new ValidKat<string, string>("array of tables", "a = [{ x = 1 }, { x = 2 }]", "[[a]]\nx = 1\n\n[[a]]\nx = 2\n")];
            yield return [new ValidKat<string, string>("nested arrays of tables", "[[a]]\nx = 1\n[[a.b]]\ny = 2\n[[a.b]]\n[[a]]\n", "[[a]]\nx = 1\n\n[[a.b]]\ny = 2\n\n[[a.b]]\n\n[[a]]\n")];
            yield return [new ValidKat<string, string>("table first, then a scalar", "a = [{ x = 1 }, 2]", "a = [{ x = 1 }, 2]\n")];
            yield return [new ValidKat<string, string>("scalar first, then a table", "a = [2, { x = 1 }]", "a = [2, { x = 1 }]\n")];
            yield return [new ValidKat<string, string>("tables in an inline array", "a = [[{ x = 1 }], [{}]]", "a = [[{ x = 1 }], [{}]]\n")];
            yield return [new ValidKat<string, string>("empty array", "a = []\nb = 1", "a = []\nb = 1\n")];
            yield return [new ValidKat<string, string>("scalar after a sub-table and an array of tables", "t = { x = 1 }\nl = [{ y = 2 }]\nz = 3", "z = 3\n\n[t]\nx = 1\n\n[[l]]\ny = 2\n")];
            yield return [new ValidKat<string, string>("quoted keys", "\"a b\" = [{ \"\" = 1 }]", "[[\"a b\"]]\n\"\" = 1\n")];
        }
    }

    /// <summary>
    /// Verifies that a document's root element is written with the expected layout to a writer and by the serializer,
    /// and as the writer's public methods write it.
    /// </summary>
    /// <param name="kat">The document and the text it is written as.</param>
    [TestMethod]
    [DynamicData(nameof(WrittenLayoutRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteTo_WhenLayoutDependsOnPosition_ShouldWriteTheExpectedText(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        using TomlDocument document = TomlDocument.Parse(Encoding.UTF8.GetBytes(kat.Input));
        var output = new ArrayBufferWriter<byte>();
        document.RootElement.WriteTo(new Utf8TomlWriter(output));

        Assert.AreEqual(kat.Expected, Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.AreEqual(kat.Expected, TomlSerializer.Serialize(document));
        Assert.AreEqual(kat.Expected, TomlSerializer.Serialize(document.RootElement));
        AssertWritesMatch(kat.Name, document.RootElement);
    }

    /// <summary>
    /// Verifies that every valid v1.0.0 document of the toml-test corpus is written as the writer's public methods
    /// write it, whatever depth the writer allows.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteTo_WhenCorpusDocumentsAreWritten_ShouldMatchTheWritersPublicMethods()
    {
        string corpus = Path.Combine(AppContext.BaseDirectory, "TomlTestCorpus");
        int documents = 0;
        foreach (string line in File.ReadLines(Path.Combine(corpus, "files-toml-1.0.0")))
        {
            if (!line.StartsWith("valid/", StringComparison.Ordinal) || !line.EndsWith(".toml", StringComparison.Ordinal))
                continue;

            using TomlDocument document = TomlDocument.Parse(File.ReadAllBytes(Path.Combine(corpus, line)));
            AssertWritesMatch(line, document.RootElement);
            documents++;
        }

        Assert.IsGreaterThan(200, documents, "The corpus was not found where the test reads it.");
    }

    /// <summary>
    /// Verifies that a write that exceeds the writer's depth part-way, after an array of tables has been written, puts
    /// nothing in the destination and counts no bytes.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTheWriteFails_ShouldLeaveTheDestinationUntouched()
    {
        using TomlDocument document = TomlDocument.Parse("rows = [{ x = 1 }]\ndeep = [[[1]]]\n"u8);
        var output = new ArrayBufferWriter<byte>();
        output.Write("before"u8);
        var writer = new Utf8TomlWriter(output, new TomlWriterOptions { MaxDepth = 3 });

        Assert.AreEqual(nameof(TomlSerializationException), WriteOutcome(ref writer, document.RootElement, buffered: false).Split(':')[0]);
        Assert.AreEqual("before", Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.AreEqual(0, writer.BytesCommitted);
    }

    /// <summary>
    /// Verifies that an element written under a key of a document the caller has begun is written in its place, and that
    /// an array or a scalar written where a document starts is rejected.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTheElementIsNotADocument_ShouldFollowTheWritersPosition()
    {
        using TomlDocument document = TomlDocument.Parse("rows = [{ x = 1 }]\none = 1\n"u8);
        var output = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(output);
        writer.WriteStartTable();
        writer.WriteInteger("before", 1);
        writer.WritePropertyName("copy");
        document.RootElement.WriteTo(writer);
        writer.WriteInteger("after", 2);
        writer.WriteEndTable();

        Assert.AreEqual("before = 1\nafter = 2\n\n[copy]\none = 1\n\n[[copy.rows]]\nx = 1\n", Encoding.UTF8.GetString(output.WrittenSpan));
        foreach (string name in (string[])["rows", "one"])
        {
            InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                document.RootElement.GetProperty(name).WriteTo(new Utf8TomlWriter(new ArrayBufferWriter<byte>()));
            });
            Assert.AreEqual(TomlResourceStrings.Op_Invalid_WriterRootMustBeTable, ex.Message, name);
        }
    }

    /// <summary>
    /// Verifies that writing the default element, which belongs to no document, throws
    /// <see cref="InvalidOperationException" />, and that writing an element of a disposed document throws
    /// <see cref="ObjectDisposedException" /> and leaves the writer able to write a document.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenTheElementHasNoDocument_ShouldThrow()
    {
        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            default(TomlElement).WriteTo(new Utf8TomlWriter(new ArrayBufferWriter<byte>()));
        });
        Assert.AreEqual(TomlResourceStrings.Op_Invalid_DefaultElement, ex.Message);

        TomlDocument document = TomlDocument.Parse("a = 1"u8);
        TomlElement root = document.RootElement;
        document.Dispose();
        var output = new ArrayBufferWriter<byte>();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            var writer = new Utf8TomlWriter(output);
            try
            {
                root.WriteTo(writer);
            }
            finally
            {
                Assert.AreEqual(0, writer.Depth);
                writer.WriteStartTable();
                writer.WriteEndTable();
            }
        });
        Assert.AreEqual(0, output.WrittenCount);
    }

    /// <summary>
    /// Writes an element through the writer's public methods, as <see cref="TomlElement.WriteTo" /> is documented to, so
    /// that a new writer buffers the document.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="element">The element to write.</param>
    private static void WriteThroughPublicCalls(Utf8TomlWriter writer, TomlElement element)
    {
        switch (element.ValueKind)
        {
            case TomlValueKind.Table:
                writer.WriteStartTable();
                foreach (TomlProperty property in element.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    WriteThroughPublicCalls(writer, property.Value);
                }

                writer.WriteEndTable();
                break;

            case TomlValueKind.Array:
                writer.WriteStartArray();
                foreach (TomlElement item in element.EnumerateArray())
                    WriteThroughPublicCalls(writer, item);

                writer.WriteEndArray();
                break;

            default:
                element.WriteTo(writer);
                break;
        }
    }

    /// <summary>
    /// Writes an element and describes how the write ended.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="element">The element to write.</param>
    /// <param name="buffered">Whether to write through the writer's public methods.</param>
    /// <returns>The type and message of the exception thrown, or "written".</returns>
    private static string WriteOutcome(ref Utf8TomlWriter writer, TomlElement element, bool buffered)
    {
        try
        {
            if (buffered)
                WriteThroughPublicCalls(writer, element);
            else
                element.WriteTo(writer);

            return "written";
        }
        catch (Exception ex) when (ex is TomlSerializationException or InvalidOperationException)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    /// <summary>
    /// Writes an element to a new writer, writes it again without and then with a reset, and describes every step.
    /// </summary>
    /// <param name="element">The element to write.</param>
    /// <param name="maxDepth">The depth the writer allows.</param>
    /// <param name="buffered">Whether to write through the writer's public methods.</param>
    /// <returns>The outcome of each step, with the bytes written and counted after it.</returns>
    private static string DescribeWrites(TomlElement element, int maxDepth, bool buffered)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(output, new TomlWriterOptions { MaxDepth = maxDepth });
        var description = new StringBuilder();
        for (int step = 0; step < 3; step++)
        {
            if (step == 2)
                writer.Reset();

            description.AppendLine(WriteOutcome(ref writer, element, buffered));
            description.AppendLine($"{writer.Depth} open, {writer.BytesCommitted} committed").AppendLine(Encoding.UTF8.GetString(output.WrittenSpan));
        }

        return description.ToString();
    }

    /// <summary>
    /// Asserts that an element is written as the writer's public methods write it, and leaves the writer as those leave
    /// it, with room for its whole depth and with less.
    /// </summary>
    /// <param name="name">The name of the element, for a failure message.</param>
    /// <param name="element">The element to write.</param>
    private static void AssertWritesMatch(string name, TomlElement element)
    {
        for (int maxDepth = 1; maxDepth <= 4; maxDepth++)
            Assert.AreEqual(DescribeWrites(element, maxDepth, buffered: true), DescribeWrites(element, maxDepth, buffered: false), $"{name}, depth {maxDepth}");

        Assert.AreEqual(DescribeWrites(element, 0, buffered: true), DescribeWrites(element, 0, buffered: false), name);
    }
}
