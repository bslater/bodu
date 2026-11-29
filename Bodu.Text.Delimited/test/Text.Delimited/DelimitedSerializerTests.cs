// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedSerializerTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

using Bodu.Test.Kat;

namespace Bodu.Text.Delimited;

/// <summary>
/// Hosts the shared model types for the <see cref="DelimitedSerializer" /> test backbone.
/// </summary>
[TestClass]
public partial class DelimitedSerializerTests
{
    /// <summary>
    /// The options that bind the lower-case column names the release-note scenarios use (<c>a</c>, <c>b</c>, <c>c</c>)
    /// to the upper-case properties of the record types.
    /// </summary>
    private static readonly DelimitedSerializerOptions s_caseInsensitive = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// The values of the <see cref="CodeRecord.A" /> column.
    /// </summary>
    public enum Code
    {
        /// <summary>The first code.</summary>
        One,

        /// <summary>The second code.</summary>
        Two,

        /// <summary>The third code.</summary>
        Three,
    }

    /// <summary>
    /// The values of the <see cref="KindRecord.A" /> and <see cref="NullableKindRecord.A" /> columns, whose zero member
    /// an empty field must not silently produce.
    /// </summary>
    public enum Kind
    {
        /// <summary>No kind; the zero member.</summary>
        None,

        /// <summary>The first kind.</summary>
        One,
    }

    /// <summary>
    /// A record POCO of up to three text columns, <c>A</c>, <c>B</c> and <c>C</c>.
    /// </summary>
    public sealed class LetterRecord
    {
        /// <summary>Gets or sets the first column.</summary>
        /// <value>The first column's text.</value>
        public string? A { get; set; }

        /// <summary>Gets or sets the second column.</summary>
        /// <value>The second column's text.</value>
        public string? B { get; set; }

        /// <summary>Gets or sets the third column.</summary>
        /// <value>The third column's text.</value>
        public string? C { get; set; }
    }

    /// <summary>
    /// A record POCO that maps only column <c>A</c>, leaving any other column unmapped.
    /// </summary>
    public sealed class ColumnARecord
    {
        /// <summary>Gets or sets the mapped column.</summary>
        /// <value>The column's text.</value>
        public string? A { get; set; }
    }

    /// <summary>
    /// A record POCO with a single text column.
    /// </summary>
    public sealed class NameRecord
    {
        /// <summary>Gets or sets the name.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }
    }

    /// <summary>
    /// A record POCO of two nullable text columns, <c>A</c> and <c>B</c>.
    /// </summary>
    public sealed class StringPairRecord
    {
        /// <summary>Gets or sets the first column.</summary>
        /// <value>The first column's text, or <see langword="null" />.</value>
        public string? A { get; set; }

        /// <summary>Gets or sets the second column.</summary>
        /// <value>The second column's text, or <see langword="null" />.</value>
        public string? B { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="char" /> column.
    /// </summary>
    public sealed class CharRecord
    {
        /// <summary>Gets or sets the character.</summary>
        /// <value>The character.</value>
        public char C { get; set; }
    }

    /// <summary>
    /// A record POCO with a nullable <see cref="DateTime" /> column.
    /// </summary>
    public sealed class NullableDateTimeRecord
    {
        /// <summary>Gets or sets the date.</summary>
        /// <value>The date, or <see langword="null" />.</value>
        public DateTime? D { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="DateTime" /> column.
    /// </summary>
    public sealed class TimestampRecord
    {
        /// <summary>Gets or sets the instant.</summary>
        /// <value>The instant.</value>
        public DateTime At { get; set; }
    }

    /// <summary>
    /// A record POCO with a column of each temporal type the serializer formats.
    /// </summary>
    public sealed class TemporalRecord
    {
        /// <summary>Gets or sets the date and time.</summary>
        /// <value>The date and time.</value>
        public DateTime At { get; set; }

        /// <summary>Gets or sets the date and time with its offset.</summary>
        /// <value>The date and time with its offset.</value>
        public DateTimeOffset Moment { get; set; }

        /// <summary>Gets or sets the date.</summary>
        /// <value>The date.</value>
        public DateOnly Day { get; set; }

        /// <summary>Gets or sets the time of day.</summary>
        /// <value>The time of day.</value>
        public TimeOnly Time { get; set; }

        /// <summary>Gets or sets the duration.</summary>
        /// <value>The duration.</value>
        public TimeSpan Span { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="double" /> column.
    /// </summary>
    public sealed class DoubleRecord
    {
        /// <summary>Gets or sets the value.</summary>
        /// <value>The value.</value>
        public double X { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="float" /> column.
    /// </summary>
    public sealed class FloatRecord
    {
        /// <summary>Gets or sets the value.</summary>
        /// <value>The value.</value>
        public float X { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="long" /> column.
    /// </summary>
    public sealed class FileSizeRecord
    {
        /// <summary>Gets or sets the file size.</summary>
        /// <value>The file size in bytes.</value>
        public long FileSize { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="Code" /> column and an <see cref="int" /> column.
    /// </summary>
    public sealed class CodeRecord
    {
        /// <summary>Gets or sets the code.</summary>
        /// <value>The code.</value>
        public Code A { get; set; }

        /// <summary>Gets or sets the number.</summary>
        /// <value>The number.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A record POCO with a non-nullable <see cref="Kind" /> column and an <see cref="int" /> column.
    /// </summary>
    public sealed class KindRecord
    {
        /// <summary>Gets or sets the kind.</summary>
        /// <value>The kind.</value>
        public Kind A { get; set; }

        /// <summary>Gets or sets the number.</summary>
        /// <value>The number.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A record POCO with a nullable <see cref="Kind" /> column and an <see cref="int" /> column.
    /// </summary>
    public sealed class NullableKindRecord
    {
        /// <summary>Gets or sets the kind.</summary>
        /// <value>The kind, or <see langword="null" />.</value>
        public Kind? A { get; set; }

        /// <summary>Gets or sets the number.</summary>
        /// <value>The number.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A record POCO of two non-nullable <see cref="int" /> columns, <c>A</c> and <c>B</c>.
    /// </summary>
    public sealed class IntPairRecord
    {
        /// <summary>Gets or sets the first number.</summary>
        /// <value>The first number.</value>
        public int A { get; set; }

        /// <summary>Gets or sets the second number.</summary>
        /// <value>The second number.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A record structure of two columns, <c>Port</c> and <c>Host</c>.
    /// </summary>
    public struct PortRecord
    {
        /// <summary>Gets or sets the port.</summary>
        /// <value>The port.</value>
        public int Port { get; set; }

        /// <summary>Gets or sets the host.</summary>
        /// <value>The host, or <see langword="null" />.</value>
        public string? Host { get; set; }
    }

    /// <summary>
    /// A record POCO of two nullable <see cref="int" /> columns, <c>A</c> and <c>B</c>.
    /// </summary>
    public sealed class NullableIntPairRecord
    {
        /// <summary>Gets or sets the first number.</summary>
        /// <value>The first number, or <see langword="null" />.</value>
        public int? A { get; set; }

        /// <summary>Gets or sets the second number.</summary>
        /// <value>The second number, or <see langword="null" />.</value>
        public int? B { get; set; }
    }

    /// <summary>
    /// A record POCO with a text column and a nullable <see cref="int" /> column.
    /// </summary>
    public sealed class NameValueRecord
    {
        /// <summary>Gets or sets the name.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>Gets or sets the value.</summary>
        /// <value>The value, or <see langword="null" />.</value>
        public int? Value { get; set; }
    }

    /// <summary>
    /// A record POCO with an <see cref="int" /> column followed by a nullable value column and a nullable text column.
    /// </summary>
    public sealed class NullableColumnsRecord
    {
        /// <summary>Gets or sets the identifier.</summary>
        /// <value>The identifier.</value>
        public int Id { get; set; }

        /// <summary>Gets or sets the value.</summary>
        /// <value>The value, or <see langword="null" />.</value>
        public int? Value { get; set; }

        /// <summary>Gets or sets the name.</summary>
        /// <value>The name, or <see langword="null" />.</value>
        public string? Name { get; set; }
    }

    /// <summary>
    /// The trade record of the delimited guide, whose column names the header row is taken from.
    /// </summary>
    public sealed class Trade
    {
        /// <summary>Gets or sets the trade identifier.</summary>
        /// <value>The trade identifier.</value>
        public int TradeId { get; set; }

        /// <summary>Gets or sets the traded symbol.</summary>
        /// <value>The symbol.</value>
        public string? Symbol { get; set; }

        /// <summary>Gets or sets the trade price.</summary>
        /// <value>The price.</value>
        public decimal Price { get; set; }
    }

    /// <summary>
    /// A base record type whose <see cref="int" /> <c>Name</c> column <see cref="HidingRecord" /> hides.
    /// </summary>
    public class NamedBase
    {
        /// <summary>Gets or sets the base name, which a derived type hides.</summary>
        /// <value>The base name.</value>
        public int Name { get; set; }
    }

    /// <summary>
    /// A record POCO whose text <c>Name</c> property hides the base type's <c>Name</c> with the <see langword="new" />
    /// modifier.
    /// </summary>
    public sealed class HidingRecord
        : NamedBase
    {
        /// <summary>Gets or sets the name, hiding the base type's.</summary>
        /// <value>The name.</value>
        public new string? Name { get; set; }
    }

    /// <summary>
    /// A base record type whose text <c>Name</c> property <see cref="SameTypeHidingRecord" /> hides with one of the
    /// same type.
    /// </summary>
    public class TextNamedBase
    {
        /// <summary>Gets or sets the base name, which a derived type hides.</summary>
        /// <value>The base name.</value>
        public string? Name { get; set; }
    }

    /// <summary>
    /// A record POCO whose text <c>Name</c> property hides the base type's text <c>Name</c> with the
    /// <see langword="new" /> modifier.
    /// </summary>
    public sealed class SameTypeHidingRecord
        : TextNamedBase
    {
        /// <summary>Gets or sets the name, hiding the base type's.</summary>
        /// <value>The name.</value>
        public new string? Name { get; set; }
    }

    /// <summary>
    /// A record type whose text <c>Name</c> property hides the <see cref="int" /> <c>Name</c> of
    /// <see cref="NamedBase" />, and which <see cref="TwiceHidingRecord" /> hides in turn.
    /// </summary>
    public class HidingMiddle
        : NamedBase
    {
        /// <summary>Gets or sets the middle name, hiding the base type's and hidden by a derived type.</summary>
        /// <value>The middle name.</value>
        public new string? Name { get; set; }
    }

    /// <summary>
    /// A record POCO whose <see cref="decimal" /> <c>Name</c> property hides a <c>Name</c> that itself hides another,
    /// two levels down.
    /// </summary>
    public sealed class TwiceHidingRecord
        : HidingMiddle
    {
        /// <summary>Gets or sets the name, hiding both base types'.</summary>
        /// <value>The name.</value>
        public new decimal Name { get; set; }
    }

    /// <summary>
    /// A base record type with an <see cref="int" /> <c>Name</c> field, which <see cref="FieldHidingRecord" /> hides.
    /// </summary>
    public class FieldNamedBase
    {
        /// <summary>The base name, which a derived type hides.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1051:Do not declare visible instance fields", Justification = "The serializer maps public fields only with IncludeFields, and this record exists to test that mapping.")]
        public int Name;
    }

    /// <summary>
    /// A record POCO whose text <c>Name</c> field hides the base type's <c>Name</c> field with the
    /// <see langword="new" /> modifier.
    /// </summary>
    public sealed class FieldHidingRecord
        : FieldNamedBase
    {
        /// <summary>The name, hiding the base type's.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1051:Do not declare visible instance fields", Justification = "The serializer maps public fields only with IncludeFields, and this record exists to test that mapping.")]
        public new string? Name;
    }

    /// <summary>
    /// A record POCO whose members are the native-sized integers <see cref="nint" /> and <see cref="nuint" />, one also in
    /// nullable form.
    /// </summary>
    public sealed class NativeIntegerRecord
    {
        /// <summary>Gets or sets the native-sized signed integer.</summary>
        /// <value>The native-sized signed integer.</value>
        public nint Handle { get; set; }

        /// <summary>Gets or sets the native-sized unsigned integer.</summary>
        /// <value>The native-sized unsigned integer.</value>
        public nuint Size { get; set; }

        /// <summary>Gets or sets the optional native-sized signed integer.</summary>
        /// <value>The native-sized signed integer, or <see langword="null" />.</value>
        public nint? MaybeHandle { get; set; }
    }

    /// <summary>
    /// A record POCO whose member is a nullable number, which a value that is not a number cannot be converted to.
    /// </summary>
    public sealed class NullableCountRecord
    {
        /// <summary>Gets or sets the optional count.</summary>
        /// <value>The count, or <see langword="null" />.</value>
        public int? Count { get; set; }
    }

    /// <summary>
    /// A record POCO whose member is declared as <see cref="object" />, so the type of its value is known only at run time.
    /// </summary>
    public sealed class ObjectValueRecord
    {
        /// <summary>Gets or sets the value.</summary>
        /// <value>The value, of any type.</value>
        public object? Value { get; set; }
    }

    /// <summary>
    /// A record POCO with a member whose type is a dictionary, which is not a scalar and maps to no single field.
    /// </summary>
    public sealed class DictionaryMemberRecord
    {
        /// <summary>Gets or sets the name.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>Gets or sets the counts.</summary>
        /// <value>The counts, or <see langword="null" />.</value>
        public Dictionary<string, int>? Counts { get; set; }
    }

    /// <summary>
    /// A record POCO with a get-only member whose type is a dictionary, which is not a scalar.
    /// </summary>
    public sealed class ReadOnlyDictionaryMemberRecord
    {
        /// <summary>Gets or sets the name.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>Gets the counts.</summary>
        /// <value>The counts.</value>
        public Dictionary<string, int> Counts { get; } = [];
    }

    /// <summary>
    /// A record POCO with a set-only member whose type is a dictionary, which is not a scalar.
    /// </summary>
    public sealed class WriteOnlyDictionaryMemberRecord
    {
        /// <summary>The counts the set-only member holds.</summary>
        private Dictionary<string, int>? _counts;

        /// <summary>Gets or sets the name.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>Sets the counts.</summary>
        /// <value>The counts, or <see langword="null" />.</value>
        public Dictionary<string, int>? Counts
        {
            set => _counts = value;
        }

        /// <summary>Gets the counts the set-only member holds.</summary>
        /// <returns>The counts, or <see langword="null" />.</returns>
        public Dictionary<string, int>? GetCounts() => _counts;
    }

    /// <summary>
    /// A record POCO of ten number columns, which the allocation tests write and read in thousands.
    /// </summary>
    public sealed class TenNumberRecord
    {
        /// <summary>Gets or sets the value of column <c>A</c>.</summary>
        /// <value>The value.</value>
        public int A { get; set; } = 0;

        /// <summary>Gets or sets the value of column <c>B</c>.</summary>
        /// <value>The value.</value>
        public int B { get; set; } = 1;

        /// <summary>Gets or sets the value of column <c>C</c>.</summary>
        /// <value>The value.</value>
        public int C { get; set; } = 2;

        /// <summary>Gets or sets the value of column <c>D</c>.</summary>
        /// <value>The value.</value>
        public int D { get; set; } = 3;

        /// <summary>Gets or sets the value of column <c>E</c>.</summary>
        /// <value>The value.</value>
        public int E { get; set; } = 4;

        /// <summary>Gets or sets the value of column <c>F</c>.</summary>
        /// <value>The value.</value>
        public int F { get; set; } = 5;

        /// <summary>Gets or sets the value of column <c>G</c>.</summary>
        /// <value>The value.</value>
        public int G { get; set; } = 6;

        /// <summary>Gets or sets the value of column <c>H</c>.</summary>
        /// <value>The value.</value>
        public int H { get; set; } = 7;

        /// <summary>Gets or sets the value of column <c>I</c>.</summary>
        /// <value>The value.</value>
        public int I { get; set; } = 8;

        /// <summary>Gets or sets the value of column <c>J</c>.</summary>
        /// <value>The value.</value>
        public int J { get; set; } = 9;
    }

    /// <summary>
    /// A record POCO whose two properties are both mapped to the column <c>X</c>.
    /// </summary>
    public sealed class DuplicateColumnRecord
    {
        /// <summary>Gets or sets the first value mapped to <c>X</c>.</summary>
        /// <value>The first value.</value>
        [Bodu.Text.Serialization.PropertyName("X")]
        public string? First { get; set; }

        /// <summary>Gets or sets the second value mapped to <c>X</c>.</summary>
        /// <value>The second value.</value>
        [Bodu.Text.Serialization.PropertyName("X")]
        public string? Second { get; set; }
    }

    /// <summary>
    /// A record POCO whose every property is excluded with <see cref="Bodu.Text.Serialization.IgnoreAttribute" />.
    /// </summary>
    public sealed class IgnoredRecord
    {
        /// <summary>Gets or sets an ignored secret.</summary>
        /// <value>The secret.</value>
        [Bodu.Text.Serialization.Ignore]
        public string? Secret { get; set; }

        /// <summary>Gets or sets an ignored comment.</summary>
        /// <value>The comment.</value>
        [Bodu.Text.Serialization.Ignore]
        public string? Comment { get; set; }
    }

    /// <summary>
    /// A record POCO with one instance property and one static property, which is not a column.
    /// </summary>
    public sealed class StaticPropertyRecord
    {
        /// <summary>Gets the static value, shared by every record.</summary>
        /// <value>The text <c>static</c>.</value>
        public static string StaticValue => "static";

        /// <summary>Gets or sets the instance column.</summary>
        /// <value>The column's text.</value>
        public string? A { get; set; }
    }

    /// <summary>
    /// A record POCO with an <see cref="int" /> identifier and a value column of a chosen type.
    /// </summary>
    /// <typeparam name="TValue">The type of the value column.</typeparam>
    public sealed class IdValueRecord<TValue>
    {
        /// <summary>Gets or sets the identifier.</summary>
        /// <value>The identifier.</value>
        public int Id { get; set; }

        /// <summary>Gets or sets the value.</summary>
        /// <value>The value.</value>
        public TValue? Value { get; set; }
    }

    /// <summary>
    /// A record POCO whose columns are ordered by <see cref="Bodu.Text.Serialization.PropertyOrderAttribute" />, with a
    /// get-only column that is written but never read back.
    /// </summary>
    public sealed class OrderedRecord
    {
        /// <summary>Gets or sets the column ordered last.</summary>
        /// <value>The last column.</value>
        [Bodu.Text.Serialization.PropertyOrder(2)]
        public string? Last { get; set; }

        /// <summary>Gets the computed column, which has no order and so is written first.</summary>
        /// <value>The text <c>computed</c>.</value>
        public string Computed => "computed";

        /// <summary>Gets or sets the column ordered after the computed one.</summary>
        /// <value>The first ordered column.</value>
        [Bodu.Text.Serialization.PropertyOrder(1)]
        public string? First { get; set; }
    }

    /// <summary>
    /// A POCO whose members are the scalars beyond the common set: <see cref="DateOnly" />, <see cref="TimeOnly" />, the
    /// 128-bit and half-precision numbers and <see cref="System.Numerics.BigInteger" />, two of them also in nullable form.
    /// </summary>
    public sealed class ExtendedScalarRecord
    {
        /// <summary>Gets or sets the date.</summary>
        /// <value>The date.</value>
        public DateOnly Day { get; set; }

        /// <summary>Gets or sets the time of day.</summary>
        /// <value>The time of day.</value>
        public TimeOnly Time { get; set; }

        /// <summary>Gets or sets the signed 128-bit number.</summary>
        /// <value>The signed 128-bit number.</value>
        public Int128 Large { get; set; }

        /// <summary>Gets or sets the unsigned 128-bit number.</summary>
        /// <value>The unsigned 128-bit number.</value>
        public UInt128 Unsigned { get; set; }

        /// <summary>Gets or sets the half-precision number.</summary>
        /// <value>The half-precision number.</value>
        public Half Small { get; set; }

        /// <summary>Gets or sets the arbitrary-precision integer.</summary>
        /// <value>The arbitrary-precision integer.</value>
        public System.Numerics.BigInteger Big { get; set; }

        /// <summary>Gets or sets the optional signed 128-bit number.</summary>
        /// <value>The number, or <see langword="null" />.</value>
        public Int128? MaybeLarge { get; set; }

        /// <summary>Gets or sets the optional time of day.</summary>
        /// <value>The time of day, or <see langword="null" />.</value>
        public TimeOnly? MaybeTime { get; set; }
    }

    /// <summary>
    /// A simple record POCO with a string and a typed column.
    /// </summary>
    public sealed class Person
    {
        /// <summary>Gets or sets the person's name.</summary>
        /// <value>The name.</value>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the person's age.</summary>
        /// <value>The age.</value>
        public int Age { get; set; }
    }

    /// <summary>
    /// A record POCO with a <see cref="Uri" /> column, validating the common scalar set.
    /// </summary>
    public sealed class LinkRecord
    {
        /// <summary>Gets or sets the site address.</summary>
        /// <value>The site address.</value>
        public Uri? Site { get; set; }
    }

    /// <summary>
    /// A hand-written <see cref="IDelimitedRecordFactory{TRecord}" /> for <see cref="Person" />, standing in for the
    /// generated factory in the reflection-free serializer overload tests.
    /// </summary>
    private sealed class PersonFactory : IDelimitedRecordFactory<Person>
    {
        /// <inheritdoc />
        public IReadOnlyList<string> Headers { get; } = new[] { "Name", "Age" };

        /// <inheritdoc />
        public string[] GetFields(Person record) =>
            [record.Name, record.Age.ToString(CultureInfo.InvariantCulture)];

        /// <inheritdoc />
        public Person Create(string[] fields, IReadOnlyList<string> headers)
        {
            IReadOnlyList<string> columns = headers.Count > 0 ? headers : Headers;
            var person = new Person();

            for (int i = 0; i < fields.Length && i < columns.Count; i++)
            {
                if (string.Equals(columns[i], "Name", StringComparison.Ordinal))
                    person.Name = fields[i];
                else if (string.Equals(columns[i], "Age", StringComparison.Ordinal))
                    person.Age = int.Parse(fields[i], CultureInfo.InvariantCulture);
            }

            return person;
        }
    }

    /// <summary>
    /// Gets collections whose element type is not a record but a scalar, the nullable form of one, or a collection, each
    /// of which serialization must reject with <see cref="DelimitedSerializationException" />.
    /// </summary>
    /// <value>The rows, each a named collection and the exception it raises.</value>
    public static IEnumerable<object[]> NonRecordCollections =>
    [
        [new InvalidKat<object>("List<int>", new List<int> { 1, 2 }, typeof(DelimitedSerializationException), MessageContains: "System.Int32")],
        [new InvalidKat<object>("empty List<int>", new List<int>(), typeof(DelimitedSerializationException), MessageContains: "System.Int32")],
        [new InvalidKat<object>("List<int?>", new List<int?> { 1 }, typeof(DelimitedSerializationException), MessageContains: "System.Nullable")],
        [new InvalidKat<object>("List<string>", new List<string> { "ab" }, typeof(DelimitedSerializationException), MessageContains: "System.String")],
        [new InvalidKat<object>("List<decimal>", new List<decimal> { 1.5m }, typeof(DelimitedSerializationException), MessageContains: "System.Decimal")],
        [new InvalidKat<object>("List<DateTime>", new List<DateTime> { new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) }, typeof(DelimitedSerializationException), MessageContains: "System.DateTime")],
        [new InvalidKat<object>("List<Guid>", new List<Guid> { Guid.Empty }, typeof(DelimitedSerializationException), MessageContains: "System.Guid")],
        [new InvalidKat<object>("List<Uri>", new List<Uri> { new("https://example.com/") }, typeof(DelimitedSerializationException), MessageContains: "System.Uri")],
        [new InvalidKat<object>("Code[]", new[] { Code.One }, typeof(DelimitedSerializationException), MessageContains: "Code")],
        [new InvalidKat<object>("List<int[]>", new List<int[]> { new[] { 1, 2 } }, typeof(DelimitedSerializationException), MessageContains: "System.Int32[]")],
        [new InvalidKat<object>("List<List<string>>", new List<List<string>> { new() { "a" } }, typeof(DelimitedSerializationException), MessageContains: "System.Collections.Generic.List")],
    ];

    /// <summary>
    /// A record POCO with a column <c>A</c> and no public parameterless constructor, which deserialization cannot create.
    /// </summary>
    public sealed class ConstructedRecord
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ConstructedRecord" /> class.
        /// </summary>
        /// <param name="a">The first column's text.</param>
        public ConstructedRecord(string a) =>
            A = a;

        /// <summary>Gets or sets the first column.</summary>
        /// <value>The first column's text.</value>
        public string A { get; set; }
    }

    /// <summary>
    /// A record of one member of a given type, which the binding tests write and read for every scalar type.
    /// </summary>
    /// <typeparam name="T">The type of the member.</typeparam>
    public sealed class One<T>
    {
        /// <summary>Gets or sets the member.</summary>
        /// <value>The value.</value>
        public T Value { get; set; } = default!;
    }

    /// <summary>
    /// A record that logs its construction, its deserialization callbacks and each setter it runs, in the order they run.
    /// </summary>
    public sealed class OrderLoggingRecord : Bodu.Text.Serialization.IOnDeserializing, Bodu.Text.Serialization.IOnDeserialized
    {
        /// <summary>The number of instances made on the current thread.</summary>
        [ThreadStatic]
        private static int s_constructed;

        /// <summary>The events, in the order they ran.</summary>
        private readonly List<string> _log = [];

        /// <summary>The value of <see cref="First" />.</summary>
        private int _first;

        /// <summary>The value of <see cref="Second" />.</summary>
        private string _second = string.Empty;

        /// <summary>The value of <see cref="Third" />.</summary>
        private double? _third;

        /// <summary>
        /// Initializes a new instance of the <see cref="OrderLoggingRecord" /> class, logging its construction.
        /// </summary>
        public OrderLoggingRecord()
        {
            s_constructed++;
            _log.Add("ctor");
        }

        /// <summary>Gets the number of instances made on the current thread.</summary>
        /// <value>The number of instances.</value>
        public static int Constructed => s_constructed;

        /// <summary>Gets or sets the first member, logging each value set.</summary>
        /// <value>The value.</value>
        public int First
        {
            get => _first;
            set
            {
                _log.Add("First=" + value.ToString(CultureInfo.InvariantCulture));
                _first = value;
            }
        }

        /// <summary>Gets or sets the second member, logging each value set.</summary>
        /// <value>The value.</value>
        public string Second
        {
            get => _second;
            set
            {
                _log.Add("Second=" + value);
                _second = value;
            }
        }

        /// <summary>Gets or sets the third member, logging each value set.</summary>
        /// <value>The value.</value>
        public double? Third
        {
            get => _third;
            set
            {
                _log.Add("Third=" + (value?.ToString("R", CultureInfo.InvariantCulture) ?? "null"));
                _third = value;
            }
        }

        /// <summary>Gets the events logged, in the order they ran.</summary>
        /// <returns>The events.</returns>
        public IReadOnlyList<string> GetLog() => _log;

        /// <inheritdoc />
        public void OnDeserializing() => _log.Add("OnDeserializing");

        /// <inheritdoc />
        public void OnDeserialized() => _log.Add("OnDeserialized");
    }

    /// <summary>
    /// A record whose getter throws for one value, so that a test can stop a serialization in the middle of a record.
    /// </summary>
    public sealed class ThrowingGetterRecord
    {
        /// <summary>The value of <see cref="Second" />.</summary>
        private int _second;

        /// <summary>Gets or sets the first column.</summary>
        /// <value>The value.</value>
        public int First { get; set; }

        /// <summary>Gets or sets the second column, whose getter throws for 13.</summary>
        /// <value>The value.</value>
        /// <exception cref="InvalidOperationException">The value is 13.</exception>
        public int Second
        {
            get => _second == 13 ? throw new InvalidOperationException("The getter failed.") : _second;
            set => _second = value;
        }
    }

    /// <summary>
    /// A record of forty columns.
    /// </summary>
    public sealed class FortyMemberRecord
    {
        /// <summary>Gets or sets column 0.</summary>
        /// <value>The value.</value>
        public int M00 { get; set; }

        /// <summary>Gets or sets column 1.</summary>
        /// <value>The value.</value>
        public int M01 { get; set; }

        /// <summary>Gets or sets column 2.</summary>
        /// <value>The value.</value>
        public int M02 { get; set; }

        /// <summary>Gets or sets column 3.</summary>
        /// <value>The value.</value>
        public int M03 { get; set; }

        /// <summary>Gets or sets column 4.</summary>
        /// <value>The value.</value>
        public int M04 { get; set; }

        /// <summary>Gets or sets column 5.</summary>
        /// <value>The value.</value>
        public int M05 { get; set; }

        /// <summary>Gets or sets column 6.</summary>
        /// <value>The value.</value>
        public int M06 { get; set; }

        /// <summary>Gets or sets column 7.</summary>
        /// <value>The value.</value>
        public int M07 { get; set; }

        /// <summary>Gets or sets column 8.</summary>
        /// <value>The value.</value>
        public int M08 { get; set; }

        /// <summary>Gets or sets column 9.</summary>
        /// <value>The value.</value>
        public int M09 { get; set; }

        /// <summary>Gets or sets column 10.</summary>
        /// <value>The value.</value>
        public int M10 { get; set; }

        /// <summary>Gets or sets column 11.</summary>
        /// <value>The value.</value>
        public int M11 { get; set; }

        /// <summary>Gets or sets column 12.</summary>
        /// <value>The value.</value>
        public int M12 { get; set; }

        /// <summary>Gets or sets column 13.</summary>
        /// <value>The value.</value>
        public int M13 { get; set; }

        /// <summary>Gets or sets column 14.</summary>
        /// <value>The value.</value>
        public int M14 { get; set; }

        /// <summary>Gets or sets column 15.</summary>
        /// <value>The value.</value>
        public int M15 { get; set; }

        /// <summary>Gets or sets column 16.</summary>
        /// <value>The value.</value>
        public int M16 { get; set; }

        /// <summary>Gets or sets column 17.</summary>
        /// <value>The value.</value>
        public int M17 { get; set; }

        /// <summary>Gets or sets column 18.</summary>
        /// <value>The value.</value>
        public int M18 { get; set; }

        /// <summary>Gets or sets column 19.</summary>
        /// <value>The value.</value>
        public int M19 { get; set; }

        /// <summary>Gets or sets column 20.</summary>
        /// <value>The value.</value>
        public int M20 { get; set; }

        /// <summary>Gets or sets column 21.</summary>
        /// <value>The value.</value>
        public int M21 { get; set; }

        /// <summary>Gets or sets column 22.</summary>
        /// <value>The value.</value>
        public int M22 { get; set; }

        /// <summary>Gets or sets column 23.</summary>
        /// <value>The value.</value>
        public int M23 { get; set; }

        /// <summary>Gets or sets column 24.</summary>
        /// <value>The value.</value>
        public int M24 { get; set; }

        /// <summary>Gets or sets column 25.</summary>
        /// <value>The value.</value>
        public int M25 { get; set; }

        /// <summary>Gets or sets column 26.</summary>
        /// <value>The value.</value>
        public int M26 { get; set; }

        /// <summary>Gets or sets column 27.</summary>
        /// <value>The value.</value>
        public int M27 { get; set; }

        /// <summary>Gets or sets column 28.</summary>
        /// <value>The value.</value>
        public int M28 { get; set; }

        /// <summary>Gets or sets column 29.</summary>
        /// <value>The value.</value>
        public int M29 { get; set; }

        /// <summary>Gets or sets column 30.</summary>
        /// <value>The value.</value>
        public int M30 { get; set; }

        /// <summary>Gets or sets column 31.</summary>
        /// <value>The value.</value>
        public int M31 { get; set; }

        /// <summary>Gets or sets column 32.</summary>
        /// <value>The value.</value>
        public int M32 { get; set; }

        /// <summary>Gets or sets column 33.</summary>
        /// <value>The value.</value>
        public int M33 { get; set; }

        /// <summary>Gets or sets column 34.</summary>
        /// <value>The value.</value>
        public int M34 { get; set; }

        /// <summary>Gets or sets column 35.</summary>
        /// <value>The value.</value>
        public int M35 { get; set; }

        /// <summary>Gets or sets column 36.</summary>
        /// <value>The value.</value>
        public int M36 { get; set; }

        /// <summary>Gets or sets column 37.</summary>
        /// <value>The value.</value>
        public int M37 { get; set; }

        /// <summary>Gets or sets column 38.</summary>
        /// <value>The value.</value>
        public int M38 { get; set; }

        /// <summary>Gets or sets column 39.</summary>
        /// <value>The value.</value>
        public int M39 { get; set; }
    }
}
