// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.Reuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the contract of the deserializers' pooled read: the parse's buffers are rented from the shared pools and
/// returned when the value is bound, so nothing the result holds refers to them, and nothing of one deserialization
/// reaches the next, whether it succeeded, failed, ran within another, or ran on another thread at the same time.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that the elements and documents a deserialization materializes for an element-typed, object-typed and
    /// document-typed member stay valid once the read has returned its buffers, and read their own values after later
    /// deserializations and parses have rented those buffers again.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenMembersAreElementsAndDocuments_ShouldStayValidAfterTheReadEnds()
    {
        const string Toml = "Element = { name = \"elem\", list = [1, 2, 3], \"k\\u00e9y\" = 'v' }\nAny = [true, 2.5, \"any\"]\n"
            + "Doc = { inner = { deep = 1979-05-27T07:32:00Z } }\n";

        ElementsModel model = TomlSerializer.Deserialize<ElementsModel>(Toml);
        for (int i = 0; i < 20; i++)
        {
            _ = TomlSerializer.Deserialize<Dictionary<string, long>>("x = 1\ny = 2\nz = 3\nw = 4\n");
            using var noise = TomlDocument.Parse("noise = \"overwrites rented buffers\"\nlist = [9, 9, 9]\n");
        }

        Assert.AreEqual("elem", model.Element.GetProperty("name").GetString());
        Assert.AreEqual(3, model.Element.GetProperty("list").GetArrayLength());
        Assert.AreEqual(2L, model.Element.GetProperty("list")[1].GetInt64());
        Assert.AreEqual("v", model.Element.GetProperty("k\u00e9y").GetString());
        CollectionAssert.AreEqual(new[] { "name", "list", "k\u00e9y" }, model.Element.EnumerateObject().Select(p => p.Name).ToArray());
        var any = (TomlElement)model.Any!;
        Assert.IsTrue(any[0].GetBoolean());
        Assert.AreEqual(2.5, any[1].GetDouble());
        Assert.AreEqual("any", any[2].GetString());
        Assert.AreEqual(new DateTimeOffset(1979, 5, 27, 7, 32, 0, TimeSpan.Zero), model.Doc!.RootElement.GetProperty("inner").GetProperty("deep").GetDateTimeOffset());

        model.Doc.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = model.Doc.RootElement.ValueKind;
        });
        Assert.AreEqual("elem", model.Element.GetProperty("name").GetString());
    }

    /// <summary>
    /// Verifies that a deserialization whose binding fails once the document has been parsed throws as before, and that
    /// the next deserialization on the thread binds its own document.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenBindingFailsMidway_ShouldLeaveTheNextDeserializeIntact()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 300; i++)
            toml.Append("[[Items]]\nId = ").Append(i).Append("\nName = \"n").Append(i).Append("\"\n");

        toml.Append("[[Items]]\nId = \"not a number\"\n");

        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = TomlSerializer.Deserialize<ReuseItemsModel>(toml.ToString());
        });

        Assert.AreEqual("Items[300].Id", ex.Path);
        ReuseItemsModel next = TomlSerializer.Deserialize<ReuseItemsModel>("[[Items]]\nId = 7\nName = \"seven\"\n");
        Assert.HasCount(1, next.Items);
        Assert.AreEqual(7L, next.Items[0].Id);
        Assert.AreEqual("seven", next.Items[0].Name);
    }

    /// <summary>
    /// Verifies that a converter that deserializes another document within its own read, while the outer read holds the
    /// thread's buffers, binds both documents.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAConverterDeserializesWithinItsRead_ShouldBindBothDocuments()
    {
        const string Toml = "Before = 1\nNested = \"Id = 41\\nName = 'inner'\\n\"\nAfter = \"outer\"\n";

        NestedReadModel model = TomlSerializer.Deserialize<NestedReadModel>(Toml);

        Assert.AreEqual(1L, model.Before);
        Assert.AreEqual(41L, model.Nested!.Id);
        Assert.AreEqual("inner", model.Nested.Name);
        Assert.AreEqual("outer", model.After);
    }

    /// <summary>
    /// Verifies that many threads deserializing at once each bind exactly their own documents.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenManyThreadsDeserializeAtOnce_ShouldBindEachDocument()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int count = 1 + (i % 9 * 25);
            var toml = new StringBuilder();
            for (int j = 0; j < count; j++)
                toml.Append("[[Items]]\nId = ").Append((i * 1_000) + j).Append("\nName = \"t").Append(i).Append('_').Append(j).Append("\"\n");

            ReuseItemsModel model = TomlSerializer.Deserialize<ReuseItemsModel>(toml.ToString());
            if (model.Items.Count != count)
            {
                failures.Add($"Iteration {i} bound {model.Items.Count} items, not {count}.");
                return;
            }

            for (int j = 0; j < count; j++)
            {
                if (model.Items[j].Id != (i * 1_000) + j || model.Items[j].Name != "t" + i.ToString(CultureInfo.InvariantCulture) + "_" + j.ToString(CultureInfo.InvariantCulture))
                    failures.Add($"Iteration {i} bound item {j} wrongly.");
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>
    /// Verifies that what a deserialization allocates does not grow with the document once the pools hold the read's
    /// buffers: binding a type that keeps nothing from a document of a hundred tables and from one of two thousand
    /// allocates the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Deserialize_WhenTheResultKeepsNothing_ShouldAllocateNothingThatGrowsWithTheDocument()
    {
        static string Rows(int count)
        {
            var toml = new StringBuilder();
            for (int i = 0; i < count; i++)
                toml.Append("[[rows]]\nid = ").Append(i).Append("\nname = \"row\"\ntags = [\"a\", \"b\"]\nsub.flag = true\n");

            return toml.ToString();
        }

        byte[] few = Encoding.UTF8.GetBytes(Rows(100));
        byte[] many = Encoding.UTF8.GetBytes(Rows(2_000));
        static long Measure(byte[] bytes)
        {
            _ = TomlSerializer.Deserialize<KeepsNothingModel>(bytes);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = TomlSerializer.Deserialize<KeepsNothingModel>(bytes);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        long fewAllocated = Measure(few);
        long manyAllocated = Measure(many);

        Assert.IsLessThan(256L, manyAllocated - fewAllocated, $"Binding 1,900 more skipped tables allocated {manyAllocated - fewAllocated} bytes more.");
    }

    /// <summary>
    /// A model with an element-typed, an object-typed and a document-typed member, each materialized from the read.
    /// </summary>
    private sealed class ElementsModel
    {
        /// <summary>
        /// Gets or sets the element.
        /// </summary>
        /// <value>The element.</value>
        public TomlElement Element { get; set; }

        /// <summary>
        /// Gets or sets the value read as an object.
        /// </summary>
        /// <value>The value, an element.</value>
        public object? Any { get; set; }

        /// <summary>
        /// Gets or sets the document.
        /// </summary>
        /// <value>The document.</value>
        public TomlDocument? Doc { get; set; }
    }

    /// <summary>
    /// A model of an array of tables, each bound to a <see cref="ReuseItem" />.
    /// </summary>
    private sealed class ReuseItemsModel
    {
        /// <summary>
        /// Gets or sets the items.
        /// </summary>
        /// <value>The items.</value>
        public List<ReuseItem> Items { get; set; } = [];
    }

    /// <summary>
    /// A table of an identifier and a name.
    /// </summary>
    private sealed class ReuseItem
    {
        /// <summary>
        /// Gets or sets the identifier.
        /// </summary>
        /// <value>The identifier.</value>
        public long Id { get; set; }

        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }
    }

    /// <summary>
    /// A model whose middle member is read by a converter that deserializes a document of its own.
    /// </summary>
    private sealed class NestedReadModel
    {
        /// <summary>
        /// Gets or sets the value read before the nested document.
        /// </summary>
        /// <value>The value.</value>
        public long Before { get; set; }

        /// <summary>
        /// Gets or sets the item deserialized from the string the document holds.
        /// </summary>
        /// <value>The item.</value>
        [Bodu.Text.Serialization.Converter(typeof(NestedReadConverter))]
        public ReuseItem? Nested { get; set; }

        /// <summary>
        /// Gets or sets the value read after the nested document.
        /// </summary>
        /// <value>The value.</value>
        public string? After { get; set; }
    }

    /// <summary>
    /// A model with no members, which binds a document by skipping everything it holds.
    /// </summary>
    private sealed class KeepsNothingModel
    {
    }

    /// <summary>
    /// A converter that reads a string holding a TOML document and deserializes it into a <see cref="ReuseItem" />,
    /// starting a parse within the read that holds the thread's buffers.
    /// </summary>
    private sealed class NestedReadConverter
        : TomlConverter<ReuseItem>
    {
        /// <inheritdoc />
        public override ReuseItem Read(ref TomlDocumentReader reader, Type typeToConvert, TomlSerializerOptions options) =>
            TomlSerializer.Deserialize<ReuseItem>(reader.GetString(), options);

        /// <inheritdoc />
        public override void Write(Utf8TomlWriter writer, ReuseItem value, TomlSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
