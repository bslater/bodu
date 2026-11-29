// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.NamingPolicy.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the property-naming-policy surface of <see cref="YamlSerializer" /> - the backbone the sibling
/// serializers pin in <c>TomlSerializerTests.NamingPolicy</c>: each built-in <see cref="NamingPolicy" /> singleton
/// rewrites mapping keys on write, and a value serialized under a policy round-trips because the read path matches
/// the same rewritten keys.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>
    /// Yields one row per built-in naming policy with the key it produces for the member <c>FirstName</c>.
    /// </summary>
    /// <returns>The naming-policy rows.</returns>
    public static IEnumerable<object[]> NamingPolicyCases()
    {
        yield return [new ValidKat<NamingPolicy, string>("camelCase", NamingPolicy.CamelCase, "firstName")];
        yield return [new ValidKat<NamingPolicy, string>("snake_case_lower", NamingPolicy.SnakeCaseLower, "first_name")];
        yield return [new ValidKat<NamingPolicy, string>("SNAKE_CASE_UPPER", NamingPolicy.SnakeCaseUpper, "FIRST_NAME")];
        yield return [new ValidKat<NamingPolicy, string>("kebab-case-lower", NamingPolicy.KebabCaseLower, "first-name")];
        yield return [new ValidKat<NamingPolicy, string>("KEBAB-CASE-UPPER", NamingPolicy.KebabCaseUpper, "FIRST-NAME")];
    }

    /// <summary>
    /// Verifies that each built-in <see cref="NamingPolicy" /> rewrites a multi-word Pascal-case member name to its
    /// expected mapping key when applied through <see cref="YamlSerializerOptions.PropertyNamingPolicy" />.
    /// </summary>
    /// <param name="kat">The naming-policy scenario carrying the policy and the expected mapping key.</param>
    [TestMethod]
    [DynamicData(nameof(NamingPolicyCases), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Serialize_WhenNamingPolicyApplied_ShouldRewriteKeyToExpectedForm(ValidKat<NamingPolicy, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        var options = new YamlSerializerOptions { PropertyNamingPolicy = kat.Input };
        string yaml = YamlSerializer.Serialize(new TwoWordModel { FirstName = "x" }, options);

        Assert.AreEqual($"{kat.Expected}: x\n", yaml);
    }

    /// <summary>
    /// Verifies that a value serialized under a naming policy round-trips, because the read path matches keys
    /// rewritten by the same policy.
    /// </summary>
    /// <param name="kat">The naming-policy scenario carrying the policy and the expected mapping key.</param>
    [TestMethod]
    [DynamicData(nameof(NamingPolicyCases), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void SerializeDeserialize_WhenNamingPolicyApplied_ShouldRoundTrip(ValidKat<NamingPolicy, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        var options = new YamlSerializerOptions { PropertyNamingPolicy = kat.Input };
        string yaml = YamlSerializer.Serialize(new TwoWordModel { FirstName = "value" }, options);

        TwoWordModel roundTripped = YamlSerializer.Deserialize<TwoWordModel>(yaml, options)!;
        Assert.AreEqual("value", roundTripped.FirstName);
    }

    /// <summary>
    /// Verifies that an explicit <see cref="PropertyNameAttribute" /> key is not rewritten by the options-level
    /// naming policy.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenExplicitNameAndNamingPolicy_ShouldKeepExplicitName()
    {
        var options = new YamlSerializerOptions { PropertyNamingPolicy = NamingPolicy.SnakeCaseLower };
        string yaml = YamlSerializer.Serialize(new Config { ServerHost = "h", ServerPort = 1 }, options);

        Assert.IsTrue(yaml.Contains("port: 1", StringComparison.Ordinal), yaml);
        Assert.IsTrue(yaml.Contains("server_host: h", StringComparison.Ordinal), yaml);
    }

    /// <summary>
    /// Verifies that a converter resolved under one options instance and called with another writes the keys of the
    /// options it is called with, each time it alternates between them, as it writes them under each options instance
    /// alone.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenConverterIsCalledWithOtherOptions_ShouldWriteKeysOfOptionsItIsCalledWith()
    {
        var camel = new YamlSerializerOptions { PropertyNamingPolicy = NamingPolicy.CamelCase };
        var shared = (YamlConverter<TwoWordModel>)camel.GetConverter(typeof(TwoWordModel));
        var snake = new YamlSerializerOptions { PropertyNamingPolicy = NamingPolicy.SnakeCaseLower, Converters = { new BorrowingConverter(shared) } };
        var model = new TwoWordModel { FirstName = "x" };

        for (int round = 0; round < 2; round++)
        {
            Assert.AreEqual("firstName: x\n", YamlSerializer.Serialize(model, camel), $"round {round}, camel case");
            Assert.AreEqual("model:\n  first_name: x\n", YamlSerializer.Serialize(new BorrowingHolder { Model = new BorrowingModel { Inner = model } }, snake), $"round {round}, snake case");
        }
    }

    /// <summary>
    /// A POCO with one multi-word member, used to observe key rewriting.
    /// </summary>
    private sealed class TwoWordModel
    {
        /// <summary>
        /// Gets or sets the first name.
        /// </summary>
        /// <value>The first name.</value>
        public string? FirstName { get; set; }
    }

    /// <summary>
    /// A holder whose member <see cref="BorrowingConverter" /> writes, with a converter resolved under other options.
    /// </summary>
    private sealed class BorrowingHolder
    {
        /// <summary>
        /// Gets or sets the model.
        /// </summary>
        /// <value>The model.</value>
        public BorrowingModel? Model { get; set; }
    }

    /// <summary>
    /// A value that <see cref="BorrowingConverter" /> writes as the <see cref="TwoWordModel" /> it holds.
    /// </summary>
    private sealed class BorrowingModel
    {
        /// <summary>
        /// Gets or sets the model written in this value's place.
        /// </summary>
        /// <value>The model.</value>
        public TwoWordModel? Inner { get; set; }
    }

    /// <summary>
    /// Writes a <see cref="BorrowingModel" /> through a converter resolved under other options, passing it the options
    /// in effect.
    /// </summary>
    private sealed class BorrowingConverter
        : YamlConverter<BorrowingModel>
    {
        /// <summary>The converter resolved under other options.</summary>
        private readonly YamlConverter<TwoWordModel> _shared;

        /// <summary>
        /// Initializes a new instance of the <see cref="BorrowingConverter" /> class.
        /// </summary>
        /// <param name="shared">The converter resolved under other options.</param>
        public BorrowingConverter(YamlConverter<TwoWordModel> shared)
        {
            _shared = shared;
        }

        /// <inheritdoc />
        public override BorrowingModel Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, BorrowingModel value, YamlSerializerOptions options) =>
            _shared.Write(writer, value.Inner!, options);
    }
}
