// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.FlatRead.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Reflection;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Serialization.Converters;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the flat read: a document of key/value pairs read straight from the lexer into a type whose members are
/// all scalars, once the options have read the type before. It binds what the row store binds and throws what the row
/// store throws, runs no code of the caller's until the whole document has been read, and leaves every document it
/// cannot read to the row store, on every thread and at every depth.
/// </summary>
/// <remarks>
/// Each comparison reads a document twice: through options that have never read the type, which read it through the
/// row store, and through options that have, which read it through the flat read when it can. A comparison also asks
/// the flat read directly whether it reads the document, so that every row is known to take the path it tests.
/// </remarks>
public partial class TomlSerializerTests
{
    /// <summary>A document that sets every member of <see cref="FlatReadModel" />.</summary>
    private const string FlatReadFullDocument =
        "Text = \"rec-000123\"\nCount = 42\nBig = 9876543210\nSmall = -12\nTiny = 200\nUnsigned = 4000000000\n"
        + "Huge = 9000000000000000000\nFlag = true\nLetter = \"x\"\nId = \"0f8fad5b-d9cb-469f-a165-70867728950e\"\n"
        + "Link = \"https://example.com/a?b=c\"\nRelease = \"1.2.3.4\"\nSpan = \"1.02:03:04.5000000\"\nRatio = 87.125\n"
        + "Single = 0.3125\nHalfValue = 1.5\nAmount = 12.5\nInstant = 2025-04-01T09:30:15+10:00\n"
        + "Local = 2026-02-03T04:05:06\nDay = 2026-02-03\nTime = 04:05:06.789\nShade = \"Blue\"\nMaybe = 5\nWeight = 12.5\n"
        + "MaybeShade = \"Green\"\nMaybeInstant = 1979-05-27T07:32:00Z\n";

    /// <summary>The calls into the code of the flat-read models on the current thread, in order.</summary>
    [ThreadStatic]
    private static List<string>? s_flatReadLog;

    /// <summary>
    /// An enumeration that the members of the flat-read models take.
    /// </summary>
    public enum FlatReadShade
    {
        /// <summary>The first member.</summary>
        Red,

        /// <summary>The second member.</summary>
        Green,

        /// <summary>A member whose value is not its position.</summary>
        Blue = 4,
    }

    /// <summary>
    /// Verifies that a document the flat read reads, through options that have read the type before, binds the value
    /// the row store binds, with the same calls into the type's code in the same order.
    /// </summary>
    /// <param name="toml">The document.</param>
    [TestMethod]
    [DataRow(FlatReadFullDocument, DisplayName = "every member")]
    [DataRow("Count = 7\nText = \"short\"\n", DisplayName = "two members")]
    [DataRow("Weight = 1.0\nText = \"z\"\nCount = 1\nFlag = false\n", DisplayName = "keys out of order")]
    [DataRow("# a comment\n\nCount = 1 # trailing\n\n# another\nText = 'literal'\n", DisplayName = "comments and blank lines")]
    [DataRow("Count = 1\r\nText = \"crlf\"\r\n", DisplayName = "CRLF")]
    [DataRow("\uFEFFCount = 1\n", DisplayName = "byte-order mark")]
    [DataRow("\"Count\" = 3\n'Text' = \"quoted keys\"\n", DisplayName = "quoted keys")]
    [DataRow("Text = \"tab\\there \\u00e9 \\U0001F600\"\n", DisplayName = "escapes in a value")]
    [DataRow("Text = \"\"\"\nfirst\nsecond\"\"\"\n", DisplayName = "multi-line value")]
    [DataRow("a = 1\nb = \"two\"\nc = 3.0\nd = true\ne = 1979-05-27\nf = 07:32:00\ng = 'g'\nh = 8\nCount = 9\n", DisplayName = "eight unmapped keys")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("Count = 2147483647\nSmall = -32768\nTiny = 255\nUnsigned = 4294967295\nBig = -9223372036854775808\n", DisplayName = "integer limits")]
    [DataRow("Amount = \"12.50\"\n", DisplayName = "decimal from a string")]
    [DataRow("Amount = 12\n", DisplayName = "decimal from an integer")]
    [DataRow("Local = 2025-04-01T09:30:15+10:00\n", DisplayName = "date-time from an offset date-time")]
    [DataRow("Shade = \"blue\"\n", DisplayName = "enumeration name in other case")]
    [DataRow("Shade = \"4\"\nMaybeShade = 1\n", DisplayName = "enumeration numbers")]
    public void Deserialize_WhenFlatReadReadsTheDocument_ShouldBindWhatTheRowStoreBinds(string toml)
    {
        AssertFlatReadMatchesRowStore<FlatReadModel>(toml, expectFlatRead: true, () => new TomlSerializerOptions());
    }

    /// <summary>
    /// Verifies that a valid document the flat read declines - a header, a dotted key, a key spelled with escapes, an
    /// array or an inline table, or more unmapped keys than it remembers - binds, through options that have read the
    /// type before, the value the row store binds.
    /// </summary>
    /// <param name="toml">The document.</param>
    [TestMethod]
    [DataRow("Count = 1\n[Extra]\na = 1\n", DisplayName = "header")]
    [DataRow("Count = 1\n[[Extra]]\na = 1\n", DisplayName = "array-of-tables header")]
    [DataRow("Count = 1\nExtra.a = 1\n", DisplayName = "dotted key")]
    [DataRow("\"Co\\u0075nt\" = 5\n", DisplayName = "key with escapes")]
    [DataRow("Count = 1\nExtra = [1, 2]\n", DisplayName = "array")]
    [DataRow("Count = 1\nExtra = { a = 1 }\n", DisplayName = "inline table")]
    [DataRow("a = 1\nb = 2\nc = 3\nd = 4\ne = 5\nf = 6\ng = 7\nh = 8\ni = 9\nCount = 10\n", DisplayName = "nine unmapped keys")]
    public void Deserialize_WhenFlatReadDeclinesTheDocument_ShouldBindWhatTheRowStoreBinds(string toml)
    {
        AssertFlatReadMatchesRowStore<FlatReadModel>(toml, expectFlatRead: false, () => new TomlSerializerOptions());
    }

    /// <summary>
    /// Verifies that an invalid document, through options that have read the type before, throws the exception the
    /// row store throws, with the same message, position and path, before any code of the type's runs; a format error
    /// anywhere in the document is reported over a value its member cannot take.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="formatError">
    /// Whether the document is not valid TOML, rather than valid TOML that cannot be bound.
    /// </param>
    [TestMethod]
    [DataRow("Count = 1\nText = \"x\"\nbad\n", true, DisplayName = "lexical error at the end")]
    [DataRow("Count = 1\nText = \"x\"\nCount = 2\n", true, DisplayName = "member key repeated")]
    [DataRow("x = 1\nCount = 1\nx = 2\n", true, DisplayName = "unmapped key repeated")]
    [DataRow("Count = \"x\"\nText = 'ok'\n= 1\n", true, DisplayName = "binding error before a format error")]
    [DataRow("Text = \"unterminated\n", true, DisplayName = "unterminated string")]
    [DataRow("Instant = 2025-04-01T23:59:60Z\n", true, DisplayName = "leap second")]
    [DataRow("Count = 1\n[Extra]\na = 1\na = 2\n", true, DisplayName = "repeated key after a header")]
    [DataRow("Count = \"x\"\n", false, DisplayName = "string for an integer")]
    [DataRow("Text = \"ok\"\nSmall = 40000\n", false, DisplayName = "integer out of range")]
    [DataRow("Letter = \"ab\"\n", false, DisplayName = "two letters for a char")]
    [DataRow("Shade = \"Purple\"\n", false, DisplayName = "unknown enumeration name")]
    [DataRow("Id = \"not a guid\"\n", false, DisplayName = "malformed GUID")]
    [DataRow("Ratio = 1\n", false, DisplayName = "integer for a double")]
    [DataRow("Single = 1e300\n", false, DisplayName = "double beyond a float")]
    [DataRow("Count = 1\nFlag = 1\n", false, DisplayName = "integer for a Boolean")]
    public void Deserialize_WhenDocumentIsInvalid_ShouldThrowWhatTheRowStoreThrowsBeforeTypeCodeRuns(string toml, bool formatError)
    {
        AssertFlatReadMatchesRowStore<FlatReadModel>(toml, expectFlatRead: false, () => new TomlSerializerOptions());

        TomlSerializerOptions options = WarmFlatReadOptions<FlatReadModel>(new TomlSerializerOptions());
        TakeFlatReadLog();
        Exception ex = formatError
            ? Assert.ThrowsExactly<TomlFormatException>(() =>
            {
                _ = TomlSerializer.Deserialize<FlatReadModel>(toml, options);
            })
            : Assert.ThrowsExactly<TomlSerializationException>(() =>
            {
                _ = TomlSerializer.Deserialize<FlatReadModel>(toml, options);
            });

        Assert.IsNotNull(ex);
        Assert.AreEqual(string.Empty, TakeFlatReadLog());
    }

    /// <summary>
    /// Verifies that a type with a required member throws, when the member is missing, what the row store throws, and
    /// binds what it binds when the member is present.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="expectFlatRead">Whether the flat read reads the document.</param>
    [TestMethod]
    [DataRow("Count = 1\nName = \"n\"\n", true, DisplayName = "present")]
    [DataRow("Count = 1\n", false, DisplayName = "missing")]
    public void Deserialize_WhenTypeHasARequiredMember_ShouldDoWhatTheRowStoreDoes(string toml, bool expectFlatRead)
    {
        AssertFlatReadMatchesRowStore<FlatReadRequiredModel>(toml, expectFlatRead, () => new TomlSerializerOptions());
    }

    /// <summary>
    /// Verifies that a key no member matches, under options that disallow such keys, throws what the row store throws.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenUnmappedKeysAreDisallowed_ShouldThrowWhatTheRowStoreThrows()
    {
        AssertFlatReadMatchesRowStore<FlatReadModel>(
            "Count = 1\nStray = 2\n",
            expectFlatRead: false,
            () => new TomlSerializerOptions { UnmappedMemberHandling = UnmappedMemberHandling.Disallow });
    }

    /// <summary>
    /// Verifies that, under options that ignore case, keys that match a member in any case bind as the row store binds
    /// them, and two keys that differ only in case and match one member throw what the row store throws.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="expectFlatRead">Whether the flat read reads the document.</param>
    [TestMethod]
    [DataRow("count = 1\nTEXT = \"upper\"\n", true, DisplayName = "keys in other case")]
    [DataRow("Count = 1\ncount = 2\n", false, DisplayName = "one member twice in two cases")]
    public void Deserialize_WhenOptionsIgnoreCase_ShouldDoWhatTheRowStoreDoes(string toml, bool expectFlatRead)
    {
        AssertFlatReadMatchesRowStore<FlatReadModel>(toml, expectFlatRead, () => new TomlSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    /// <summary>
    /// Verifies that a record built through its parameterized constructor, a struct, and a type with a field bind what
    /// the row store binds, with the same calls into their code.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTypeIsARecordAStructOrHasAField_ShouldBindWhatTheRowStoreBinds()
    {
        AssertFlatReadMatchesRowStore<FlatReadRecord>("Count = 9\nName = \"rec\"\nNote = \"after\"\n", expectFlatRead: true, () => new TomlSerializerOptions());
        AssertFlatReadMatchesRowStore<FlatReadRecord>("Name = \"defaults the count\"\n", expectFlatRead: true, () => new TomlSerializerOptions());
        AssertFlatReadMatchesRowStore<FlatReadRecord>("Note = \"no name, which the constructor requires\"\n", expectFlatRead: false, () => new TomlSerializerOptions());
        AssertFlatReadMatchesRowStore<FlatReadPoint>("X = 1\nY = 2\n", expectFlatRead: true, () => new TomlSerializerOptions());
        AssertFlatReadMatchesRowStore<FlatReadPoint>("Y = 2\n", expectFlatRead: true, () => new TomlSerializerOptions());
        AssertFlatReadMatchesRowStore<FlatReadFieldModel>("Value = 3\nCount = 4\n", expectFlatRead: true, () => new TomlSerializerOptions { IncludeFields = true });
    }

    /// <summary>
    /// Verifies that a deserialization the type's code starts, while the flat read of another document of the same
    /// type binds it, binds its own document, and the outer one binds its own.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTypeCodeDeserializesTheSameType_ShouldBindBothDocuments()
    {
        var options = new TomlSerializerOptions();
        _ = TomlSerializer.Deserialize<FlatReadReentrantModel>("Count = 1\n", options);

        Assert.IsTrue(ObjectConverter<FlatReadReentrantModel>.TryDeserializeFlat("Count = 2\nInner = \"Count = 3\"\n"u8, options, out FlatReadReentrantModel? outer));
        Assert.AreEqual(2, outer!.Count);
        Assert.AreEqual(3, outer.Nested!.Count);
        Assert.IsNull(outer.Nested.Nested);
    }

    /// <summary>
    /// Verifies that deserializations on many threads at once, through shared options and mixing documents the flat
    /// read reads, documents it declines and invalid documents, each bind or throw what the row store binds or throws.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenReadOnManyThreads_ShouldBindEachDocumentAsTheRowStoreDoes()
    {
        string[] documents =
        [
            FlatReadFullDocument,
            "Count = 1\nText = \"a\"\n",
            "Count = 1\n[Extra]\na = 1\n",
            "Count = \"x\"\n",
            "Count = 1\nCount = 2\n",
            "Text = \"b\"\nWeight = 2.5\nShade = \"Green\"\n",
        ];

        string[] expected = documents.Select(toml => DescribeFlatRead(() => TomlSerializer.Deserialize<FlatReadModel>(toml, new TomlSerializerOptions()))).ToArray();
        TomlSerializerOptions options = WarmFlatReadOptions<FlatReadModel>(new TomlSerializerOptions());
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, worker =>
        {
            for (int i = 0; i < 300; i++)
            {
                int index = (i + worker) % documents.Length;
                string actual = DescribeFlatRead(() => TomlSerializer.Deserialize<FlatReadModel>(documents[index], options));
                if (actual != expected[index])
                    failures.Add($"{index}: {actual}");
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures.Take(3)));
    }

    /// <summary>
    /// Verifies that a document the flat read reads, after many it declined through the same options, binds what the
    /// row store binds whether or not the flat read is then tried.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenFlatReadsKeepBeingDeclined_ShouldBindEveryDocumentAsTheRowStoreDoes()
    {
        string expectedDeclined = DescribeFlatRead(() => TomlSerializer.Deserialize<FlatReadModel>("Count = 1\n[Extra]\na = 1\n", new TomlSerializerOptions()));
        string expectedFlat = DescribeFlatRead(() => TomlSerializer.Deserialize<FlatReadModel>("Count = 2\n", new TomlSerializerOptions()));
        TomlSerializerOptions options = WarmFlatReadOptions<FlatReadModel>(new TomlSerializerOptions());
        for (int i = 0; i < 100; i++)
            Assert.AreEqual(expectedDeclined, DescribeFlatRead(() => TomlSerializer.Deserialize<FlatReadModel>("Count = 1\n[Extra]\na = 1\n", options)));

        for (int i = 0; i < 100; i++)
            Assert.AreEqual(expectedFlat, DescribeFlatRead(() => TomlSerializer.Deserialize<FlatReadModel>("Count = 2\n", options)));
    }

    /// <summary>
    /// Asserts that a document binds or throws, through options that have read the type before, what it binds or
    /// throws through options that have not, and that the flat read reads it or declines it as expected.
    /// </summary>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="toml">The document.</param>
    /// <param name="expectFlatRead">Whether the flat read is expected to read the document.</param>
    /// <param name="createOptions">Creates options that have not read the type.</param>
    private static void AssertFlatReadMatchesRowStore<T>(string toml, bool expectFlatRead, Func<TomlSerializerOptions> createOptions)
    {
        string rowStore = DescribeFlatRead(() => TomlSerializer.Deserialize<T>(toml, createOptions()));

        TomlSerializerOptions options = WarmFlatReadOptions<T>(createOptions());
        for (int i = 0; i < 3; i++)
            Assert.AreEqual(rowStore, DescribeFlatRead(() => TomlSerializer.Deserialize<T>(toml, options)), toml);

        TomlSerializerOptions probe = WarmFlatReadOptions<T>(createOptions());
        byte[] utf8 = Encoding.UTF8.GetBytes(toml);
        Assert.AreEqual(expectFlatRead, ObjectConverter<T>.TryDeserializeFlat(utf8, probe, out _), toml);
        TakeFlatReadLog();
    }

    /// <summary>
    /// Readies options for the flat read of a type by deserializing an empty document of it, which resolves its
    /// converter and metadata.
    /// </summary>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="options">Options that have not read the type.</param>
    /// <returns>The options, which have now read the type.</returns>
    private static TomlSerializerOptions WarmFlatReadOptions<T>(TomlSerializerOptions options)
    {
        try
        {
            _ = TomlSerializer.Deserialize<T>("Count = 1\nName = \"warm\"\n", options);
        }
        catch (TomlSerializationException)
        {
            // The warming read resolves the converter and the metadata before it binds, which may fail.
        }

        TakeFlatReadLog();
        return options;
    }

    /// <summary>
    /// Describes what a deserialization binds or throws, and the calls into the type's code it makes.
    /// </summary>
    /// <typeparam name="T">The type read.</typeparam>
    /// <param name="read">The deserialization.</param>
    /// <returns>The description.</returns>
    private static string DescribeFlatRead<T>(Func<T> read)
    {
        TakeFlatReadLog();
        string outcome;
        try
        {
            outcome = "value " + DescribeFlatReadValue(read());
        }
        catch (TomlFormatException ex)
        {
            outcome = $"format {ex.Message} at {ex.LineNumber}:{ex.ColumnNumber}@{ex.Offset}";
        }
        catch (TomlSerializationException ex)
        {
            outcome = $"binding {ex.Message} path {ex.Path} at {ex.LineNumber}:{ex.ColumnNumber}@{ex.Offset} inner {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}";
        }

        return outcome + " | " + TakeFlatReadLog();
    }

    /// <summary>
    /// Describes a value by each of its public properties and fields, in name order.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The description.</returns>
    private static string DescribeFlatReadValue(object? value)
    {
        if (value is null)
            return "null";

        var text = new StringBuilder(value.GetType().Name).Append('(');
        foreach (MemberInfo member in value.GetType().GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Where(static member => member is FieldInfo || (member is PropertyInfo property && property.GetIndexParameters().Length == 0))
            .OrderBy(static member => member.Name, StringComparer.Ordinal))
        {
            object? memberValue = member is FieldInfo field ? field.GetValue(value) : ((PropertyInfo)member).GetValue(value);
            text.Append(member.Name).Append('=').Append(FormatFlatReadValue(memberValue)).Append(';');
        }

        return text.Append(')').ToString();
    }

    /// <summary>
    /// Formats a member's value for a description, exactly: floating-point values by their bits, and date-times with
    /// their kind.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The formatted value.</returns>
    private static string FormatFlatReadValue(object? value) =>
        value switch
        {
            null => "null",
            string text => "\"" + text + "\"",
            double number => "d" + BitConverter.DoubleToInt64Bits(number).ToString("X16", CultureInfo.InvariantCulture),
            float number => "f" + BitConverter.SingleToInt32Bits(number).ToString("X8", CultureInfo.InvariantCulture),
            Half number => "h" + BitConverter.HalfToInt16Bits(number).ToString("X4", CultureInfo.InvariantCulture),
            DateTime instant => instant.ToString("o", CultureInfo.InvariantCulture) + "/" + instant.Kind,
            DateTimeOffset instant => instant.ToString("o", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "null",
        };

    /// <summary>
    /// Records a call into the code of a flat-read model.
    /// </summary>
    /// <param name="entry">The call.</param>
    private static void LogFlatRead(string entry) =>
        (s_flatReadLog ??= []).Add(entry);

    /// <summary>
    /// Returns the calls into the code of the flat-read models recorded on the current thread, and forgets them.
    /// </summary>
    /// <returns>The calls, in order, separated by commas.</returns>
    private static string TakeFlatReadLog()
    {
        List<string> log = s_flatReadLog ??= [];
        string text = string.Join(",", log);
        log.Clear();
        return text;
    }

    /// <summary>
    /// Records the assignment of a member of a flat-read model and returns the value assigned.
    /// </summary>
    /// <typeparam name="TValue">The member's type.</typeparam>
    /// <param name="name">The member's name.</param>
    /// <param name="value">The value assigned.</param>
    /// <returns><paramref name="value" />.</returns>
    private static TValue LogFlatReadSet<TValue>(string name, TValue value)
    {
        LogFlatRead("set:" + name + "=" + FormatFlatReadValue(value));
        return value;
    }

    /// <summary>
    /// A model of every scalar a flat read reads, whose construction, assignments and callbacks are logged.
    /// </summary>
    public sealed class FlatReadModel : IOnDeserializing, IOnDeserialized
    {
        /// <summary>The backing field of <see cref="Text" />.</summary>
        private string? _text;

        /// <summary>The backing field of <see cref="Count" />.</summary>
        private int _count;

        /// <summary>The backing field of <see cref="Shade" />.</summary>
        private FlatReadShade _shade;

        /// <summary>The backing field of <see cref="Weight" />.</summary>
        private double? _weight;

        /// <summary>
        /// Initializes a new instance of the <see cref="FlatReadModel" /> class, logging the construction.
        /// </summary>
        public FlatReadModel() => LogFlatRead("ctor:FlatReadModel");

        /// <summary>Gets or sets a string, logging the assignment.</summary>
        public string? Text { get => _text; set => _text = LogFlatReadSet(nameof(Text), value); }

        /// <summary>Gets or sets a 32-bit integer, logging the assignment.</summary>
        public int Count { get => _count; set => _count = LogFlatReadSet(nameof(Count), value); }

        /// <summary>Gets or sets a 64-bit integer.</summary>
        public long Big { get; set; }

        /// <summary>Gets or sets a 16-bit integer.</summary>
        public short Small { get; set; }

        /// <summary>Gets or sets a byte.</summary>
        public byte Tiny { get; set; }

        /// <summary>Gets or sets an unsigned 32-bit integer.</summary>
        public uint Unsigned { get; set; }

        /// <summary>Gets or sets an unsigned 64-bit integer.</summary>
        public ulong Huge { get; set; }

        /// <summary>Gets or sets a Boolean.</summary>
        public bool Flag { get; set; }

        /// <summary>Gets or sets a character.</summary>
        public char Letter { get; set; }

        /// <summary>Gets or sets a GUID.</summary>
        public Guid Id { get; set; }

        /// <summary>Gets or sets a URI.</summary>
        public Uri? Link { get; set; }

        /// <summary>Gets or sets a version.</summary>
        public Version? Release { get; set; }

        /// <summary>Gets or sets a time span.</summary>
        public TimeSpan Span { get; set; }

        /// <summary>Gets or sets a double.</summary>
        public double Ratio { get; set; }

        /// <summary>Gets or sets a single.</summary>
        public float Single { get; set; }

        /// <summary>Gets or sets a half.</summary>
        public Half HalfValue { get; set; }

        /// <summary>Gets or sets a decimal.</summary>
        public decimal Amount { get; set; }

        /// <summary>Gets or sets an offset date-time.</summary>
        public DateTimeOffset Instant { get; set; }

        /// <summary>Gets or sets a date-time.</summary>
        public DateTime Local { get; set; }

        /// <summary>Gets or sets a date.</summary>
        public DateOnly Day { get; set; }

        /// <summary>Gets or sets a time.</summary>
        public TimeOnly Time { get; set; }

        /// <summary>Gets or sets an enumeration value, logging the assignment.</summary>
        public FlatReadShade Shade { get => _shade; set => _shade = LogFlatReadSet(nameof(Shade), value); }

        /// <summary>Gets or sets a nullable integer.</summary>
        public int? Maybe { get; set; }

        /// <summary>Gets or sets a nullable double, logging the assignment.</summary>
        public double? Weight { get => _weight; set => _weight = LogFlatReadSet(nameof(Weight), value); }

        /// <summary>Gets or sets a nullable enumeration value.</summary>
        public FlatReadShade? MaybeShade { get; set; }

        /// <summary>Gets or sets a nullable offset date-time.</summary>
        public DateTimeOffset? MaybeInstant { get; set; }

        /// <inheritdoc />
        public void OnDeserializing() => LogFlatRead("deserializing");

        /// <inheritdoc />
        public void OnDeserialized() => LogFlatRead("deserialized");
    }

    /// <summary>
    /// A flat-read model with a required member.
    /// </summary>
    public sealed class FlatReadRequiredModel
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="FlatReadRequiredModel" /> class, logging the construction.
        /// </summary>
        public FlatReadRequiredModel() => LogFlatRead("ctor:FlatReadRequiredModel");

        /// <summary>Gets or sets a member that may be missing.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets a member that must be present.</summary>
        [Required]
        public string? Name { get; set; }
    }

    /// <summary>
    /// A record a flat read binds through its parameterized constructor, with a member assigned after it.
    /// </summary>
    /// <param name="Name">The name, bound to a constructor parameter.</param>
    /// <param name="Count">The count, bound to a constructor parameter with a default.</param>
    public sealed record FlatReadRecord(string? Name, int Count = 3)
    {
        /// <summary>The backing field of <see cref="Note" />.</summary>
        private string? _note;

        /// <summary>Gets or sets a member assigned after construction, logging the assignment.</summary>
        public string? Note { get => _note; set => _note = LogFlatReadSet(nameof(Note), value); }
    }

    /// <summary>
    /// A struct a flat read binds, whose assignments are logged.
    /// </summary>
    public struct FlatReadPoint
    {
        /// <summary>The backing field of <see cref="X" />.</summary>
        private int _x;

        /// <summary>The backing field of <see cref="Y" />.</summary>
        private int _y;

        /// <summary>Gets or sets the first coordinate, logging the assignment.</summary>
        public int X { readonly get => _x; set => _x = LogFlatReadSet(nameof(X), value); }

        /// <summary>Gets or sets the second coordinate, logging the assignment.</summary>
        public int Y { readonly get => _y; set => _y = LogFlatReadSet(nameof(Y), value); }
    }

    /// <summary>
    /// A flat-read model with a public field, read under options that include fields.
    /// </summary>
    private sealed class FlatReadFieldModel
    {
        /// <summary>A field, which keeps its initial value unless the document sets it.</summary>
        public int Value = -1;

        /// <summary>Gets or sets a property beside the field.</summary>
        public int Count { get; set; }
    }

    /// <summary>
    /// A flat-read model whose member deserializes another instance of the model when it is assigned, through the
    /// default options.
    /// </summary>
    public sealed class FlatReadReentrantModel
    {
        /// <summary>The options the assignment of <see cref="Inner" /> deserializes with, which have read the type.</summary>
        private static readonly TomlSerializerOptions s_innerOptions = WarmFlatReadOptions<FlatReadReentrantModel>(new TomlSerializerOptions());

        /// <summary>The backing field of <see cref="Inner" />.</summary>
        private string? _inner;

        /// <summary>Gets or sets a count.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets a document of this type, deserialized into <see cref="Nested" /> when assigned.</summary>
        public string? Inner
        {
            get => _inner;
            set
            {
                _inner = value;
                Nested = value is null ? null : TomlSerializer.Deserialize<FlatReadReentrantModel>(value, s_innerOptions);
            }
        }

        /// <summary>Gets the instance <see cref="Inner" /> was deserialized into, which is not a member.</summary>
        [Bodu.Text.Serialization.Ignore]
        public FlatReadReentrantModel? Nested { get; private set; }
    }
}
