// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeSerializerTests.KeyOrder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Bencode.Nodes;
using Bodu.Text.Bencode.Serialization;
using Bodu.Text.Bencode.Serialization.Converters;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that writing a type's members, or a dictionary's entries, in canonical key order - straight through rather
/// than sorted when the dictionary closes - changes nothing but the speed: the bytes, the order getters and callbacks
/// run in, and the failure reported are those of writing them in declaration order.
/// </summary>
public partial class BencodeSerializerTests
{
    /// <summary>
    /// Verifies that a type whose members are declared out of key order, among them names that order differently as
    /// UTF-16 and as UTF-8, writes the bytes a node tree holding the same entries writes, which the writer sorts when
    /// each dictionary closes, on its first write and on the writes after it.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenMembersDeclaredOutOfKeyOrder_ShouldWriteCanonicalBytes()
    {
        var options = new BencodeSerializerOptions();
        var model = new KeyOrderModel
        {
            Zeta = "z",
            Alpha = 7,
            Emoji = 1,
            Private = 2,
            Mid = [3, 2, 1],
            Map = new Dictionary<string, int>(StringComparer.Ordinal) { ["\U0001F600"] = 1, [""] = 2, ["b"] = 3, ["a"] = 4 },
            Box = new KeyOrderBox(9, 8),
        };

        var expected = new BencodeObject
        {
            ["Zeta"] = "z",
            ["Alpha"] = 7,
            ["\U0001F600"] = 1,
            [""] = 2,
            ["Mid"] = new BencodeArray { 3, 2, 1 },
            ["Map"] = new BencodeObject { ["\U0001F600"] = 1, [""] = 2, ["b"] = 3, ["a"] = 4 },
            ["Box"] = new BencodeObject { ["Wide"] = 9, ["High"] = 8 },
        };
        string canonical = Encoding.Latin1.GetString(expected.ToByteArray());

        for (int write = 0; write < 3; write++)
            Assert.AreEqual(canonical, Encoding.Latin1.GetString(BencodeSerializer.Serialize(model, options)), $"write {write}");

        Assert.IsTrue(GetObjectConverter<KeyOrderModel>(options).WritesSpeculatively(options));
    }

    /// <summary>
    /// Verifies that nested values with serialization callbacks, held by members declared out of key order, have their
    /// callbacks run in declaration order, as they always have, on every write.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenNestedValuesHaveCallbacks_ShouldRunCallbacksInDeclarationOrder()
    {
        var options = new BencodeSerializerOptions();
        var log = new List<string>();
        var model = new CallbackOrderModel
        {
            Zeta = new OrderLoggingCallback(log, "Zeta") { Value = 1 },
            Alpha = new OrderLoggingCallback(log, "Alpha") { Value = 2 },
            Count = 3,
        };

        for (int write = 0; write < 3; write++)
        {
            log.Clear();
            Assert.AreEqual("d5:Alphad5:Valuei2ee5:Counti3e4:Zetad5:Valuei1eee", Encoding.Latin1.GetString(BencodeSerializer.Serialize(model, options)));
            CollectionAssert.AreEqual(new[] { "<Zeta", ">Zeta", "<Alpha", ">Alpha" }, log, $"write {write}");
        }
    }

    /// <summary>
    /// Verifies that getters with side effects are run in declaration order, as they always have been.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenGettersHaveSideEffects_ShouldRunGettersInDeclarationOrder()
    {
        var options = new BencodeSerializerOptions();
        var log = new List<string>();
        var model = new GetterOrderModel(log);

        for (int write = 0; write < 3; write++)
        {
            log.Clear();
            Assert.AreEqual("d5:Alphai2e4:Zetai1ee", Encoding.Latin1.GetString(BencodeSerializer.Serialize(model, options)));
            CollectionAssert.AreEqual(new[] { "Zeta", "Alpha" }, log, $"write {write}");
        }

        Assert.IsFalse(GetObjectConverter<GetterOrderModel>(options).WritesSpeculatively(options));
    }

    /// <summary>
    /// Verifies that when two members would fail - a list with a <see langword="null" /> element declared first, and a
    /// dictionary with keys that encode alike, whose key sorts first - the failure reported is the one met first in
    /// declaration order, on the first write and once the type writes speculatively.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenTwoMembersWouldFail_ShouldReportFailureDeclaredFirst()
    {
        var options = new BencodeSerializerOptions();
        _ = BencodeSerializer.Serialize(new FailureOrderModel(), options);
        var model = new FailureOrderModel
        {
            Labels = ["a", null],
            Attributes = new Dictionary<string, int>(StringComparer.Ordinal) { ["a\uD800"] = 1, ["a\uDC00"] = 2 },
        };

        for (int write = 0; write < 2; write++)
        {
            BencodeSerializationException exception = Assert.ThrowsExactly<BencodeSerializationException>(() =>
            {
                _ = BencodeSerializer.Serialize(model, options);
            });

            Assert.AreEqual(BencodeResourceStrings.Op_NotSupported_NullCollectionElement, exception.Message);
        }

        model.Labels = ["a"];
        BencodeSerializationException duplicate = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Serialize(model, options);
        });

        StringAssert.Contains(duplicate.Message, "a�", StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a member whose graph is too deep, declared after a member that fails at once, reports the failure
    /// declared first though its own key sorts first, as writing in declaration order does.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDeepMemberSortsBeforeFailingMember_ShouldReportFailureDeclaredFirst()
    {
        var options = new BencodeSerializerOptions { MaxDepth = 3 };
        _ = BencodeSerializer.Serialize(new DepthOrderModel(), options);
        var model = new DepthOrderModel
        {
            Labels = [null],
            Deep = new DepthOrderModel { Deep = new DepthOrderModel { Deep = new DepthOrderModel() } },
        };

        BencodeSerializationException exception = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            _ = BencodeSerializer.Serialize(model, options);
        });

        Assert.AreEqual(BencodeResourceStrings.Op_NotSupported_NullCollectionElement, exception.Message);
    }

    /// <summary>
    /// Verifies that a string-keyed dictionary is written with its keys in the order of their UTF-8 bytes, which differs
    /// from their UTF-16 order, as a node tree holding the same entries writes them.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryKeysOrderDifferentlyAsUtf16_ShouldOrderThemAsUtf8()
    {
        var value = new Dictionary<string, int>(StringComparer.Ordinal) { [""] = 1, ["\U0001F600"] = 2, ["￿"] = 3, ["z"] = 4, ["é"] = 5 };

        string written = Encoding.Latin1.GetString(BencodeSerializer.Serialize(value));

        var expected = new BencodeObject { [""] = 1, ["\U0001F600"] = 2, ["￿"] = 3, ["z"] = 4, ["é"] = 5 };
        Assert.AreEqual(Encoding.Latin1.GetString(expected.ToByteArray()), written);
    }

    /// <summary>
    /// Verifies that a string-keyed dictionary whose keys encode alike - two keys that differ only in their unpaired
    /// surrogates - throws the exception the writer throws for those keys, naming the key, and passes nothing to the
    /// destination.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenDictionaryKeysEncodeAlike_ShouldThrowDuplicateKey()
    {
        var value = new Dictionary<string, int>(StringComparer.Ordinal) { ["b"] = 0, ["a\uDC00"] = 2, ["a\uD800"] = 1 };
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();

        BencodeSerializationException exception = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            BencodeSerializer.Serialize(buffer, value);
        });

        string expected = string.Format(System.Globalization.CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterDuplicateDictionaryKey, "a�");
        Assert.AreEqual(expected, exception.Message);
        Assert.AreEqual(0, buffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a type whose speculative writes keep being abandoned - a member holding a collection whose
    /// enumeration is not the framework's array or list - writes the same bytes on every write, before and after it
    /// stops writing speculatively, which it does after its fourth abandoned write and not before.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenSpeculativeWritesKeepBeingAbandoned_ShouldWriteSameBytesAndStopSpeculating()
    {
        var options = new BencodeSerializerOptions();
        var model = new AbandoningModel { Zeta = 1, Set = ["b", "a"], Alpha = 2 };
        string expected = "d5:Alphai2e3:Setl1:b1:ae4:Zetai1ee";
        ObjectConverter<AbandoningModel> converter = GetObjectConverter<AbandoningModel>(options);

        for (int write = 1; write <= 6; write++)
        {
            Assert.AreEqual(expected, Encoding.Latin1.GetString(BencodeSerializer.Serialize(model, options)), $"write {write}");

            // The first write builds the plan and speculates; each write after an abandoned one counts it.
            Assert.AreEqual(write < 4, converter.WritesSpeculatively(options), $"after write {write}");
        }
    }

    /// <summary>
    /// Verifies that a type writes speculatively again with another options instance, whose plan has its own count of
    /// abandoned writes, and that a type with extension data, which merges its entries into key order when its
    /// dictionary closes, never writes speculatively and still writes canonical bytes.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenTypeHasExtensionData_ShouldMergeEntriesIntoKeyOrder()
    {
        var options = new BencodeSerializerOptions();
        var model = new ExtensionOrderModel
        {
            Zeta = 1,
            Alpha = 2,
            Extra = new Dictionary<string, BencodeNode?>(StringComparer.Ordinal) { ["Mid"] = 3, ["\U0001F600"] = 4, [""] = 5, ["Omit"] = null },
        };

        string written = Encoding.Latin1.GetString(BencodeSerializer.Serialize(model, options));

        var expected = new BencodeObject { ["Zeta"] = 1, ["Alpha"] = 2, ["Mid"] = 3, ["\U0001F600"] = 4, [""] = 5 };
        Assert.AreEqual(Encoding.Latin1.GetString(expected.ToByteArray()), written);
        Assert.IsFalse(GetObjectConverter<ExtensionOrderModel>(options).WritesSpeculatively(options));
    }

    /// <summary>
    /// Resolves the object converter the options use for <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">The object type.</typeparam>
    /// <param name="options">The serializer options.</param>
    /// <returns>The object converter.</returns>
    private static ObjectConverter<T> GetObjectConverter<T>(BencodeSerializerOptions options) =>
        (ObjectConverter<T>)options.GetConverter(typeof(T));

    /// <summary>
    /// A model whose members, every one read and written without the caller's code, are declared out of key order.
    /// </summary>
    private sealed class KeyOrderModel
    {
        /// <summary>
        /// Gets or sets a string member that sorts after the others but the non-ASCII ones.
        /// </summary>
        /// <value>The string.</value>
        public string? Zeta { get; set; }

        /// <summary>
        /// Gets or sets an integer member that sorts first.
        /// </summary>
        /// <value>The integer.</value>
        public int Alpha { get; set; }

        /// <summary>
        /// Gets or sets a member keyed by a character beyond the Basic Multilingual Plane, which sorts last as UTF-8.
        /// </summary>
        /// <value>The integer.</value>
        [PropertyName("\U0001F600")]
        public int Emoji { get; set; }

        /// <summary>
        /// Gets or sets a member keyed by a private-use character, which sorts before the one beyond the plane as UTF-8
        /// though after it as UTF-16.
        /// </summary>
        /// <value>The integer.</value>
        [PropertyName("")]
        public int Private { get; set; }

        /// <summary>
        /// Gets or sets a list member.
        /// </summary>
        /// <value>The list.</value>
        public List<int>? Mid { get; set; }

        /// <summary>
        /// Gets or sets a dictionary member, written with its keys sorted beforehand.
        /// </summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, int>? Map { get; set; }

        /// <summary>
        /// Gets or sets a nested record, itself written in key order.
        /// </summary>
        /// <value>The record.</value>
        public KeyOrderBox? Box { get; set; }
    }

    /// <summary>
    /// A positional record whose members are declared out of key order.
    /// </summary>
    /// <param name="Wide">The first member, which sorts last.</param>
    /// <param name="High">The second member, which sorts first.</param>
    private sealed record KeyOrderBox(int Wide, int High);

    /// <summary>
    /// A model whose members hold values with serialization callbacks, declared out of key order.
    /// </summary>
    private sealed class CallbackOrderModel
    {
        /// <summary>
        /// Gets or sets the member declared first, which sorts last.
        /// </summary>
        /// <value>The value.</value>
        public OrderLoggingCallback? Zeta { get; set; }

        /// <summary>
        /// Gets or sets the member declared second, which sorts first.
        /// </summary>
        /// <value>The value.</value>
        public OrderLoggingCallback? Alpha { get; set; }

        /// <summary>
        /// Gets or sets a plain member.
        /// </summary>
        /// <value>The count.</value>
        public int Count { get; set; }
    }

    /// <summary>
    /// A value that logs its serialization callbacks under its name.
    /// </summary>
    private sealed class OrderLoggingCallback : IOnSerializing, IOnSerialized
    {
        /// <summary>The log the callbacks append to.</summary>
        private readonly List<string> _log;

        /// <summary>The name the callbacks are logged under.</summary>
        private readonly string _name;

        /// <summary>
        /// Initializes a new instance of the <see cref="OrderLoggingCallback" /> class.
        /// </summary>
        /// <param name="log">The log the callbacks append to.</param>
        /// <param name="name">The name the callbacks are logged under.</param>
        public OrderLoggingCallback(List<string> log, string name)
        {
            _log = log;
            _name = name;
        }

        /// <summary>
        /// Gets or sets the serialized value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <inheritdoc />
        public void OnSerializing() => _log.Add("<" + _name);

        /// <inheritdoc />
        public void OnSerialized() => _log.Add(">" + _name);
    }

    /// <summary>
    /// A model whose getters log that they ran, declared out of key order.
    /// </summary>
    private sealed class GetterOrderModel
    {
        /// <summary>The log the getters append to.</summary>
        private readonly List<string> _log;

        /// <summary>
        /// Initializes a new instance of the <see cref="GetterOrderModel" /> class.
        /// </summary>
        /// <param name="log">The log the getters append to.</param>
        public GetterOrderModel(List<string> log)
        {
            _log = log;
        }

        /// <summary>
        /// Gets the member declared first, which sorts last.
        /// </summary>
        /// <value>One.</value>
        public int Zeta
        {
            get
            {
                _log.Add("Zeta");
                return 1;
            }
        }

        /// <summary>
        /// Gets the member declared second, which sorts first.
        /// </summary>
        /// <value>Two.</value>
        public int Alpha
        {
            get
            {
                _log.Add("Alpha");
                return 2;
            }
        }
    }

    /// <summary>
    /// A model with two members that can fail, the one declared first sorting last.
    /// </summary>
    private sealed class FailureOrderModel
    {
        /// <summary>
        /// Gets or sets a list that fails when it holds a <see langword="null" /> element.
        /// </summary>
        /// <value>The list.</value>
        public List<string?>? Labels { get; set; }

        /// <summary>
        /// Gets or sets a dictionary that fails when two of its keys encode alike.
        /// </summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, int>? Attributes { get; set; }
    }

    /// <summary>
    /// A recursive model whose deep member sorts before a member that fails at once.
    /// </summary>
    private sealed class DepthOrderModel
    {
        /// <summary>
        /// Gets or sets a list that fails when it holds a <see langword="null" /> element.
        /// </summary>
        /// <value>The list.</value>
        public List<string?>? Labels { get; set; }

        /// <summary>
        /// Gets or sets the nested model, which sorts first.
        /// </summary>
        /// <value>The nested model.</value>
        public DepthOrderModel? Deep { get; set; }
    }

    /// <summary>
    /// A model holding a collection whose enumeration is not the framework's array or list, which abandons every
    /// speculative write of it.
    /// </summary>
    private sealed class AbandoningModel
    {
        /// <summary>
        /// Gets or sets the member declared first.
        /// </summary>
        /// <value>The integer.</value>
        public int Zeta { get; set; }

        /// <summary>
        /// Gets or sets a hash set, enumerated in its own order.
        /// </summary>
        /// <value>The set.</value>
        public HashSet<string>? Set { get; set; }

        /// <summary>
        /// Gets or sets the member declared last, which sorts first.
        /// </summary>
        /// <value>The integer.</value>
        public int Alpha { get; set; }
    }

    /// <summary>
    /// A model with extension data, whose entries merge into its members' key order.
    /// </summary>
    private sealed class ExtensionOrderModel
    {
        /// <summary>
        /// Gets or sets the member declared first, which sorts after the other.
        /// </summary>
        /// <value>The integer.</value>
        public int Zeta { get; set; }

        /// <summary>
        /// Gets or sets the member declared second.
        /// </summary>
        /// <value>The integer.</value>
        public int Alpha { get; set; }

        /// <summary>
        /// Gets or sets the extension data.
        /// </summary>
        /// <value>The extension entries.</value>
        [ExtensionData]
        public Dictionary<string, BencodeNode?>? Extra { get; set; }
    }

    /// <summary>
    /// Verifies that a type written in key order, with any of its members omitted - a <see langword="null" /> value,
    /// or a default one when the options omit defaults - wherever they stand in the key order, writes the bytes a node
    /// tree holding the members written writes, which the writer sorts when the dictionary closes.
    /// </summary>
    /// <param name="omitDefaults">Whether the options omit a value equal to its type's default.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Serialize_WhenMembersAreOmittedAnywhereInKeyOrder_ShouldWriteCanonicalBytes(bool omitDefaults)
    {
        var options = new BencodeSerializerOptions
        {
            DefaultIgnoreCondition = omitDefaults ? IgnoreCondition.WhenWritingDefault : IgnoreCondition.Never,
        };

        for (int present = 0; present < 64; present++)
        {
            var model = new OmissionOrderModel
            {
                Delta = (present & 1) != 0 ? "d" : null,
                Alpha = (present & 2) != 0 ? "a" : null,
                Echo = (present & 4) != 0 ? 5 : 0,
                Charlie = (present & 8) != 0 ? "c" : null,
                Bravo = (present & 16) != 0 ? 2 : null,
                Foxtrot = (present & 32) != 0 ? "f" : null,
            };

            var expected = new BencodeObject();
            if (model.Delta is not null)
                expected["Delta"] = model.Delta;

            if (model.Alpha is not null)
                expected["Alpha"] = model.Alpha;

            if (model.Echo != 0 || !omitDefaults)
                expected["Echo"] = model.Echo;

            if (model.Charlie is not null)
                expected["Charlie"] = model.Charlie;

            if (model.Bravo is not null)
                expected["Bravo"] = model.Bravo.Value;

            if (model.Foxtrot is not null)
                expected["Foxtrot"] = model.Foxtrot;

            Assert.AreEqual(
                Encoding.Latin1.GetString(expected.ToByteArray()),
                Encoding.Latin1.GetString(BencodeSerializer.Serialize(model, options)),
                $"members present {present}");
        }

        Assert.IsTrue(GetObjectConverter<OmissionOrderModel>(options).WritesSpeculatively(options));
    }

    /// <summary>
    /// Verifies that a type two of whose members are named alike once encoded - names that differ only in their
    /// unpaired surrogates, which a naming policy gives them - is written in declaration order and fails as the writer
    /// fails for those keys, naming the key, passing nothing to the destination.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenTwoMembersNamesEncodeAlike_ShouldThrowDuplicateKey()
    {
        var options = new BencodeSerializerOptions { PropertyNamingPolicy = new AlikeNamesPolicy() };
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();

        BencodeSerializationException exception = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            BencodeSerializer.Serialize(buffer, new AlikeNamesModel { Low = 1, High = 2, Other = 3 }, options);
        });

        string expected = string.Format(System.Globalization.CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_WriterDuplicateDictionaryKey, "a\uFFFD");
        Assert.AreEqual(expected, exception.Message);
        Assert.AreEqual(0, buffer.WrittenCount);
        Assert.IsFalse(GetObjectConverter<AlikeNamesModel>(options).WritesSpeculatively(options));
    }

    /// <summary>
    /// A model whose members, each of which can be omitted, are declared out of key order.
    /// </summary>
    private sealed class OmissionOrderModel
    {
        /// <summary>
        /// Gets or sets a string declared first, fourth in key order.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? Delta { get; set; }

        /// <summary>
        /// Gets or sets a string first in key order.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? Alpha { get; set; }

        /// <summary>
        /// Gets or sets an integer, fifth in key order, omitted at zero when the options omit defaults.
        /// </summary>
        /// <value>The integer.</value>
        public int Echo { get; set; }

        /// <summary>
        /// Gets or sets a string third in key order.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? Charlie { get; set; }

        /// <summary>
        /// Gets or sets a nullable integer second in key order.
        /// </summary>
        /// <value>The integer, or <see langword="null" />.</value>
        public int? Bravo { get; set; }

        /// <summary>
        /// Gets or sets a string last in key order.
        /// </summary>
        /// <value>The string, or <see langword="null" />.</value>
        public string? Foxtrot { get; set; }
    }

    /// <summary>
    /// A model two of whose members <see cref="AlikeNamesPolicy" /> names alike once encoded, each name holding a
    /// different unpaired surrogate.
    /// </summary>
    private sealed class AlikeNamesModel
    {
        /// <summary>
        /// Gets or sets a member the policy names with a high surrogate alone.
        /// </summary>
        /// <value>The integer.</value>
        public int High { get; set; }

        /// <summary>
        /// Gets or sets a member the policy names with a low surrogate alone.
        /// </summary>
        /// <value>The integer.</value>
        public int Low { get; set; }

        /// <summary>
        /// Gets or sets a member the policy leaves as it is.
        /// </summary>
        /// <value>The integer.</value>
        public int Other { get; set; }
    }

    /// <summary>
    /// Names <see cref="AlikeNamesModel.High" /> and <see cref="AlikeNamesModel.Low" /> <c>a</c> followed by an
    /// unpaired high and low surrogate, which a custom attribute cannot carry, and leaves every other name as it is.
    /// </summary>
    private sealed class AlikeNamesPolicy
        : NamingPolicy
    {
        /// <inheritdoc />
        public override string ConvertName(string name) =>
            name switch
            {
                nameof(AlikeNamesModel.High) => "a\uD800",
                nameof(AlikeNamesModel.Low) => "a\uDC00",
                _ => name,
            };
    }
}
