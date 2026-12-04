// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeSerializerTests.Deserialize.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Test.Assertions;
using Bodu.Test.IO;
using Bodu.Test.Kat;
using Bodu.Text.Bencode.Document;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Serialization;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Deserializes Bencode bytes to a value.
/// </summary>
public partial class BencodeSerializerTests
{
    /// <summary>
    /// Verifies that deserializing a negative Bencode integer into a <see cref="ulong" /> member throws
    /// <see cref="BencodeSerializationException" />, matching the overflow contract of the other fixed-width integer
    /// types.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNegativeIntegerIntoUInt64_ShouldThrowBencodeSerializationException()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei-1ee");

        Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<ULongModel>(bytes);
        });
    }

    /// <summary>
    /// Verifies that on a 64-bit process a Bencode integer above <see cref="long.MaxValue" /> binds to a
    /// <see cref="nuint" /> member through the unsigned surface, matching <see cref="ulong" /> rather than the signed
    /// path's overflow.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerAboveInt64IntoNUInt_ShouldBindThroughUnsignedSurface()
    {
        if (!Environment.Is64BitProcess)
            return;

        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei18446744073709551615ee");

        NUIntModel result = BencodeSerializer.Deserialize<NUIntModel>(bytes);

        Assert.AreEqual(unchecked((nuint)ulong.MaxValue), result.Value);
    }

    /// <summary>
    /// Verifies that deserializing a negative Bencode integer into a <see cref="nuint" /> member throws
    /// <see cref="BencodeSerializationException" />, matching the overflow contract of the other fixed-width integer
    /// types.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNegativeIntegerIntoNUInt_ShouldThrowBencodeSerializationException()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei-1ee");

        Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<NUIntModel>(bytes);
        });
    }

    /// <summary>
    /// Verifies that a serialization error reports the offending token's start offset, matching the offset convention
    /// of the reader's <see cref="BencodeFormatException" /> diagnostics.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenRootIsNotDictionary_ShouldReportTokenStartOffset()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("le");

        var ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<LongModel>(bytes);
        });

        Assert.AreEqual(0, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that a mid-document type mismatch reports the offending value token's start offset rather than the
    /// position after it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenMemberTokenMismatch_ShouldReportTokenStartOffset()
    {
        // The list value for "Value" starts at offset 8: d(0) 5:Value(1-7) l(8) e(9) e(10).
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuelee");

        var ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<LongModel>(bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that an integer outside the range of a <see cref="byte" /> member is reported at the start of the
    /// integer token, where the shared integer converter rejects it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerOverflowsByte_ShouldReportTokenStartOffset()
    {
        // The integer for "Value" starts at offset 8: d(0) 5:Value(1-7) i(8).
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei300ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<ByteModel>(bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that an integer outside the range of a <see cref="byte" /> member is reported with the checked
    /// conversion's <see cref="OverflowException" /> as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerOverflowsByte_ShouldKeepOverflowExceptionAsInnerException()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei300ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<ByteModel>(bytes);
        });

        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<OverflowException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a negative integer given for a <see cref="ulong" /> member is reported at the start of the
    /// integer token.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNegativeIntegerIntoUInt64_ShouldReportTokenStartOffset()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei-1ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<ULongModel>(bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that, in a 32-bit process, an integer above the range of a <see cref="nuint" /> member is reported at
    /// the start of the integer token; in a 64-bit process every integer Bencode reads fits, so the test is
    /// inconclusive there.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerOverflowsNUIntIn32BitProcess_ShouldReportTokenStartOffset()
    {
        if (Environment.Is64BitProcess)
            Assert.Inconclusive("Every integer Bencode reads fits a nuint in a 64-bit process.");

        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei4294967296ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<NUIntModel>(bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that a negative integer given for a <see cref="nuint" /> member is reported at the start of the
    /// integer token.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNegativeIntegerIntoNUInt_ShouldReportTokenStartOffset()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei-1ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<NUIntModel>(bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that a negative integer given for a <see cref="UInt128" /> member is reported at the start of the
    /// integer token.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNegativeIntegerIntoUInt128_ShouldReportTokenStartOffset()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei-1ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<SingleValueModel<UInt128>>(bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that deserializing a Bencode integer whose value overflows the target integer type throws
    /// <see cref="BencodeSerializationException" />.
    /// </summary>
    /// <param name="name">The scenario label.</param>
    /// <param name="encoded">The Bencode document to read.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("byte > 255", "d5:Valuei300ee")]
    [DataRow("byte negative", "d5:Valuei-1ee")]
    public void Deserialize_WhenIntegerOverflowsByte_ShouldThrowBencodeSerializationException(string name, string encoded)
    {
        _ = name;
        byte[] bytes = Encoding.Latin1.GetBytes(encoded);

        Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<ByteModel>(bytes);
        });
    }

    /// <summary>
    /// Verifies that a well-formed Bencode integer beyond <see cref="long.MaxValue" />, given for a member read through
    /// the signed 64-bit surface, throws <see cref="BencodeSerializationException" /> at the start of the integer
    /// token, as a value outside the member's range, rather than <see cref="BencodeFormatException" />, which reports
    /// malformed bytes.
    /// </summary>
    /// <param name="memberType">The member's type: <c>long</c>, <c>int</c>, <c>uint</c> or <c>Int128</c>.</param>
    /// <param name="digits">The integer's digits, beyond <see cref="long.MaxValue" />.</param>
    [TestMethod]
    [DataRow("long", "9223372036854775808", DisplayName = "long, long.MaxValue + 1")]
    [DataRow("long", "18446744073709551615", DisplayName = "long, ulong.MaxValue")]
    [DataRow("int", "9223372036854775808", DisplayName = "int, long.MaxValue + 1")]
    [DataRow("uint", "18446744073709551615", DisplayName = "uint, ulong.MaxValue")]
    [DataRow("Int128", "9223372036854775808", DisplayName = "Int128, long.MaxValue + 1")]
    public void Deserialize_WhenIntegerExceedsInt64RangeIntoSignedSurface_ShouldThrowBencodeSerializationException(
        string memberType,
        string digits)
    {
        // The integer for "Value" starts at offset 8: d(0) 5:Value(1-7) i(8).
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei" + digits + "ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = DeserializeSignedSurfaceMember(memberType, bytes);
        });

        Assert.AreEqual(8, ex.BytesOffset);
    }

    /// <summary>
    /// Verifies that a Bencode integer beyond <see cref="long.MaxValue" />, which an <see cref="Int128" /> member could
    /// hold but the signed 64-bit surface it is read through cannot, is reported as outside that signed 64-bit range
    /// rather than outside the representable range of <see cref="Int128" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerExceedsInt64RangeIntoInt128_ShouldNameSignedRangeInMessage()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei9223372036854775808ee");

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<SingleValueModel<Int128>>(bytes);
        });

        Assert.IsTrue(ex.Message.Contains("signed 64-bit range", StringComparison.Ordinal), ex.Message);
        Assert.IsFalse(ex.Message.Contains("representable range", StringComparison.Ordinal), ex.Message);
    }

    /// <summary>
    /// Verifies that deserializing a Bencode integer literal beyond <see cref="ulong.MaxValue" /> throws
    /// <see cref="BencodeFormatException" />, surfacing at the reader before the converter is consulted.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerExceedsUInt64Range_ShouldThrowBencodeFormatException()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei18446744073709551616ee");

        Assert.ThrowsExactly<BencodeFormatException>(() =>
        {
            _ = BencodeSerializer.Deserialize<ULongModel>(bytes);
        });
    }

    /// <summary>
    /// Verifies that deserializing a non-byte-string token into a memory-of-byte member throws
    /// <see cref="BencodeSerializationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerIntoMemoryOfByte_ShouldThrowBencodeSerializationException()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei5ee");

        Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<SingleValueModel<Memory<byte>>>(bytes);
        });
    }

    /// <summary>
    /// Verifies that deserializing a negative Bencode integer into a <see cref="UInt128" /> member throws
    /// <see cref="BencodeSerializationException" />, matching the overflow contract of <see cref="ulong" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNegativeIntegerIntoUInt128_ShouldThrowBencodeSerializationException()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valuei-1ee");

        Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<SingleValueModel<UInt128>>(bytes);
        });
    }

    /// <summary>
    /// Verifies that a model whose member is one of the types Bencode cannot natively represent throws
    /// <see cref="NotSupportedException" /> on deserialization when no converter is registered for that type.
    /// </summary>
    /// <param name="kat">The unsupported-type scenario.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DynamicData(nameof(UnsupportedTypeCases), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Deserialize_WhenMemberTypeHasNoBuiltInConverter_ShouldThrowNotSupportedException(UnsupportedTypeKat kat)
    {
        Assert.ThrowsExactly<NotSupportedException>(kat.Deserialize);
    }

    /// <summary>
    /// Verifies that deserializing into an <see cref="object" />-typed member yields a <see cref="BencodeElement" />
    /// carrying the matching <see cref="BencodeValueKind" /> for each Bencode value kind.
    /// </summary>
    /// <param name="encoded">The Bencode document carrying the value.</param>
    /// <param name="kind">The expected value kind of the surfaced element.</param>
    [TestMethod]
    [DataRow("d5:Value5:helloe", BencodeValueKind.ByteString, DisplayName = "byte string")]
    [DataRow("d5:Valuei5ee", BencodeValueKind.Integer, DisplayName = "integer")]
    [DataRow("d5:Valueli1eee", BencodeValueKind.Array, DisplayName = "list")]
    [DataRow("d5:Valued1:Ai1eee", BencodeValueKind.Object, DisplayName = "dictionary")]
    public void Deserialize_WhenObjectMember_ShouldSurfaceBencodeElement(string encoded, BencodeValueKind kind)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(encoded);

        object actual = BencodeSerializer.Deserialize<SingleValueModel<object>>(bytes).Value!;

        Assert.IsInstanceOfType<BencodeElement>(actual);
        Assert.AreEqual(kind, ((BencodeElement)actual).ValueKind);
    }

    /// <summary>
    /// Verifies that deserializing a whole document into <see cref="object" /> yields a dictionary-kind
    /// <see cref="BencodeElement" /> exposing the document's properties.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectRoot_ShouldSurfaceDictionaryElement()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d1:Ai1ee");

        object actual = BencodeSerializer.Deserialize<object>(bytes);

        Assert.IsInstanceOfType<BencodeElement>(actual);

        var element = (BencodeElement)actual;
        Assert.AreEqual(BencodeValueKind.Object, element.ValueKind);
        Assert.AreEqual(1L, element.GetProperty("A").GetInt64());
    }

    /// <summary>
    /// Verifies that a deserialized <see cref="BencodeElement" /> remains readable after deserialization completes,
    /// because the bridge backs it with a non-pooled internal document that never requires disposal.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenBencodeElementMember_ShouldRemainReadableAfterwards()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valueli1ei2ei3eee");

        BencodeElement element = BencodeSerializer.Deserialize<SingleValueModel<BencodeElement>>(bytes).Value;

        Assert.AreEqual(3, element.GetArrayLength());
        Assert.AreEqual(2L, element[1].GetInt64());
    }

    /// <summary>
    /// Verifies that the serializer's dictionary-key leniency flows into the bridge's re-parse, so an unsorted
    /// dictionary accepted by the serializer also materializes as an element.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenUnsortedKeysAllowed_ShouldMaterializeElement()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("d5:Valued1:Bi1e1:Ai2eee");
        var options = new BencodeSerializerOptions { AllowUnsortedKeys = true };

        BencodeElement element = BencodeSerializer.Deserialize<SingleValueModel<BencodeElement>>(bytes, options).Value;

        Assert.AreEqual(2L, element.GetProperty("A").GetInt64());
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(Stream, BencodeSerializerOptions?)" /> reads a value
    /// from a stream positioned at a canonical document.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenStreamSource_ShouldReturnValue()
    {
        using var source = new MemoryStream(Encoding.Latin1.GetBytes("d2:Idi7e5:Label1:xe"));

        StreamModel model = BencodeSerializer.Deserialize<StreamModel>(source);

        Assert.AreEqual(7, model.Id);
        Assert.AreEqual("x", model.Label);
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(byte[], BencodeSerializerOptions?)" /> throws
    /// <see cref="ArgumentNullException" /> with <c>ParamName</c> <c>data</c> when the array is
    /// <see langword="null" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDataIsNull_ShouldThrowArgumentNullException()
    {
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentNullException>(() =>
        {
            _ = BencodeSerializer.Deserialize<int>((byte[])null!);
        }, "data");
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(Stream, BencodeSerializerOptions?)" /> throws
    /// <see cref="ArgumentNullException" /> with <c>ParamName</c> <c>source</c> when the stream is
    /// <see langword="null" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSourceIsNull_ForStreamOverload_ShouldThrowArgumentNullException()
    {
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentNullException>(() =>
        {
            _ = BencodeSerializer.Deserialize<int>((Stream)null!);
        }, "source");
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(Stream, BencodeSerializerOptions?)" /> throws
    /// <see cref="ArgumentException" /> with <c>ParamName</c> <c>source</c> when the stream does not support reading.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSourceIsNotReadable_ShouldThrowArgumentException()
    {
        using var source = new NonReadableStream();

        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentException>(() =>
        {
            _ = BencodeSerializer.Deserialize<int>(source);
        }, "source");
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(Stream, BencodeSerializerOptions?)" /> and
    /// <see cref="BencodeSerializer.DeserializeAsync{T}(Stream, BencodeSerializerOptions?, CancellationToken)" /> read a
    /// document from a stream that can neither seek nor report its length.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task Deserialize_WhenStreamIsNotSeekable_ShouldReturnValue()
    {
        byte[] data = Encoding.ASCII.GetBytes("d2:Idi7e5:Label1:xe");
        using var source = new NonSeekableStream(data);
        using var asyncSource = new NonSeekableStream(data);

        StreamModel model = BencodeSerializer.Deserialize<StreamModel>(source);
        StreamModel asyncModel = await BencodeSerializer.DeserializeAsync<StreamModel>(asyncSource);

        Assert.AreEqual(7, model.Id);
        Assert.AreEqual("x", model.Label);
        Assert.AreEqual(7, asyncModel.Id);
        Assert.AreEqual("x", asyncModel.Label);
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(Stream, BencodeSerializerOptions?)" /> reports a
    /// truncated document read from a stream that can neither seek nor report its length with
    /// <see cref="BencodeFormatException" />.
    /// </summary>
    /// <param name="name">The scenario label.</param>
    /// <param name="encoded">The truncated document.</param>
    [TestMethod]
    [DataRow("a length prefix with no separator", "0")]
    [DataRow("no value at all", "")]
    public void Deserialize_WhenNotSeekableStreamIsTruncated_ShouldThrowBencodeFormatException(string name, string encoded)
    {
        _ = name;
        using var source = new NonSeekableStream(Encoding.ASCII.GetBytes(encoded));

        Assert.ThrowsExactly<BencodeFormatException>(() =>
        {
            _ = BencodeSerializer.Deserialize<StreamModel>(source);
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeSerializer.Deserialize{T}(Stream, BencodeSerializerOptions?)" /> reads a whole
    /// byte string from a stream that returns at most two bytes per read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenStreamReturnsShortReads_ShouldReturnValue()
    {
        using var source = new FixedChunkStream(Encoding.ASCII.GetBytes("d5:Value10:abcdefghije"), 2);

        StringModel model = BencodeSerializer.Deserialize<StringModel>(source);

        Assert.AreEqual("abcdefghij", model.Value);
    }

    /// <summary>
    /// Verifies that deserializing empty input, which holds no root value, throws <see cref="BencodeFormatException" />,
    /// as every Bencode reader does, rather than <see cref="BencodeSerializationException" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDataIsEmpty_ShouldThrowBencodeFormatException()
    {
        Assert.ThrowsExactly<BencodeFormatException>(() =>
        {
            _ = BencodeSerializer.Deserialize<StreamModel>(ReadOnlySpan<byte>.Empty);
        });
    }

    /// <summary>
    /// Verifies that a key whose property a derived type hides with <see langword="new" /> and a property of another
    /// type binds the derived property and leaves the hidden one at its initial value.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenPropertyIsHiddenByAnotherType_ShouldBindTheDerivedProperty()
    {
        HiddenPropertyDerivedModel model = BencodeSerializer.Deserialize<HiddenPropertyDerivedModel>("d5:Value4:texte"u8);

        Assert.AreEqual(("text", 1), (model.Value, ((HiddenPropertyBaseModel)model).Value));
    }

    /// <summary>
    /// Deserializes a document into the single-member model whose member has the named type, one of the types read
    /// through the signed 64-bit surface.
    /// </summary>
    /// <param name="memberType">The member's type: <c>long</c>, <c>int</c>, <c>uint</c> or <c>Int128</c>.</param>
    /// <param name="bytes">The document.</param>
    /// <returns>The bound model.</returns>
    private static object DeserializeSignedSurfaceMember(string memberType, byte[] bytes) =>
        memberType switch
        {
            "long" => BencodeSerializer.Deserialize<LongModel>(bytes),
            "int" => BencodeSerializer.Deserialize<IntModel>(bytes),
            "uint" => BencodeSerializer.Deserialize<UIntModel>(bytes),
            "Int128" => BencodeSerializer.Deserialize<SingleValueModel<Int128>>(bytes),
            _ => throw new ArgumentOutOfRangeException(nameof(memberType), memberType, null),
        };

    /// <summary>
    /// Verifies that a custom converter of a reference type is passed that type, the instance <c>typeof</c> gives, as
    /// the type to convert whenever it reads a member, an array element or a dictionary value.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCustomConverterReadsMemberElementAndEntry_ShouldPassTheDeclaredType()
    {
        var converter = new DeclaredTypeRecordingConverter();
        var options = new BencodeSerializerOptions { Converters = { converter } };

        DeclaredTypeModel model = BencodeSerializer.Deserialize<DeclaredTypeModel>("d8:Elementsli2ei3ee7:Entriesd1:ai4ee6:Memberi1ee"u8, options);

        Assert.IsNotNull(model);
        Assert.AreEqual(4, converter.Types.Count, "The number of reads.");
        foreach (Type type in converter.Types)
            Assert.AreSame(typeof(DeclaredTypeValue), type);
    }

    /// <summary>
    /// Verifies that a root value that a converter with no typed form returns as another type than the one it claims
    /// throws <see cref="BencodeSerializationException" />, as the same value one level down does, naming the type, at
    /// the root value's offset, and with the failed cast as its inner exception (bslater/bodu#1412).
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenRootConverterReturnsAnotherType_ShouldThrowBencodeSerializationException()
    {
        var options = new BencodeSerializerOptions { Converters = { new RootResultConverter(typeof(int), "text") } };

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<int>("i42e"u8, options);
        });

        Assert.AreEqual("The value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual(0, ex.BytesOffset, "BytesOffset");
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that <see langword="null" />, returned for a root value type that is not nullable by a converter with
    /// no typed form, throws <see cref="BencodeSerializationException" /> naming the type, at the root value's offset,
    /// with no inner exception (bslater/bodu#1412).
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenRootConverterReturnsNullForAValueType_ShouldThrowBencodeSerializationException()
    {
        var options = new BencodeSerializerOptions { Converters = { new RootResultConverter(typeof(int), null) } };

        BencodeSerializationException ex = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Deserialize<int>("i42e"u8, options);
        });

        Assert.AreEqual("The value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual(0, ex.BytesOffset, "BytesOffset");
        Assert.IsNull(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a root enumeration value that a converter with no typed form returns as its underlying value is
    /// cast to the enumeration, as a cast of the boxed value takes it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenRootConverterReturnsTheUnderlyingValueOfAnEnumeration_ShouldReturnTheEnumerationValue()
    {
        var options = new BencodeSerializerOptions { Converters = { new RootResultConverter(typeof(RootKind), 1) } };

        RootKind value = BencodeSerializer.Deserialize<RootKind>("i1e"u8, options);

        Assert.AreEqual(RootKind.One, value);
    }

    /// <summary>
    /// Verifies that <see langword="null" />, returned for a root nullable value type by a converter with no typed
    /// form, is returned as <see langword="null" />.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenRootConverterReturnsNullForANullableValueType_ShouldReturnNull()
    {
        var options = new BencodeSerializerOptions { Converters = { new RootResultConverter(typeof(int?), null) } };

        int? value = BencodeSerializer.Deserialize<int?>("i42e"u8, options);

        Assert.IsNull(value);
    }

    /// <summary>A value a custom converter reads from an integer.</summary>
    private sealed class DeclaredTypeValue
    {
        /// <summary>Gets or sets the integer read for it.</summary>
        /// <value>The integer.</value>
        public long Value { get; set; }
    }

    /// <summary>A model holding a <see cref="DeclaredTypeValue" /> as a member, as array elements and as table values.</summary>
    private sealed class DeclaredTypeModel
    {
        /// <summary>Gets or sets the member value.</summary>
        /// <value>The member value.</value>
        public DeclaredTypeValue? Member { get; set; }

        /// <summary>Gets or sets the array elements.</summary>
        /// <value>The elements.</value>
        public List<DeclaredTypeValue> Elements { get; set; } = [];

        /// <summary>Gets or sets the table values.</summary>
        /// <value>The entries.</value>
        public Dictionary<string, DeclaredTypeValue> Entries { get; set; } = [];
    }

    /// <summary>Reads a <see cref="DeclaredTypeValue" /> from an integer and records the type it is asked to convert.</summary>
    private sealed class DeclaredTypeRecordingConverter
        : BencodeConverter<DeclaredTypeValue>
    {
        /// <summary>Gets the types the converter was asked to convert, in the order of its reads.</summary>
        /// <value>The types.</value>
        public List<Type> Types { get; } = [];

        /// <inheritdoc />
        public override DeclaredTypeValue Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options)
        {
            Types.Add(typeToConvert);
            return new DeclaredTypeValue { Value = reader.GetInt64() };
        }

        /// <inheritdoc />
        public override void Write(Utf8BencodeWriter writer, DeclaredTypeValue value, BencodeSerializerOptions options) =>
            writer.WriteInteger(value.Value);
    }

    /// <summary>An enumeration a converter returns as its underlying value.</summary>
    private enum RootKind
    {
        /// <summary>The value zero.</summary>
        None,

        /// <summary>The value one.</summary>
        One,
    }

    /// <summary>
    /// Claims one type and reads it only as an object, skipping the value and returning a fixed result that need not be
    /// of that type.
    /// </summary>
    private sealed class RootResultConverter
        : BencodeConverter<object>
    {
        /// <summary>The type the converter claims.</summary>
        private readonly Type _claimedType;

        /// <summary>The value every read returns.</summary>
        private readonly object? _result;

        /// <summary>
        /// Initializes a new instance of the <see cref="RootResultConverter" /> class.
        /// </summary>
        /// <param name="claimedType">The type the converter claims.</param>
        /// <param name="result">The value every read returns.</param>
        public RootResultConverter(Type claimedType, object? result)
        {
            _claimedType = claimedType;
            _result = result;
        }

        /// <inheritdoc />
        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert == _claimedType;

        /// <inheritdoc />
        public override object Read(ref Utf8BencodeReader reader, Type typeToConvert, BencodeSerializerOptions options)
        {
            reader.Skip();
            return _result!;
        }

        /// <inheritdoc />
        public override void Write(Utf8BencodeWriter writer, object value, BencodeSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
