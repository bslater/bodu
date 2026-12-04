// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.Callbacks.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Serialization;

using Bodu.Text.Serialization;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the serialization callback contract: <see cref="IOnSerializing" /> and
/// <see cref="IOnSerialized" /> fire around writing, <see cref="IOnDeserializing" /> and
/// <see cref="IOnDeserialized" /> fire around reading, and the callbacks observe the documented state - a write
/// callback can influence the emitted text, the deserializing callback runs after construction but before settable
/// members are assigned, and the deserialized callback observes the fully materialized instance.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Verifies that serializing a value invokes <see cref="IOnSerializing.OnSerializing" /> before
    /// <see cref="IOnSerialized.OnSerialized" />, in that order.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenCallbacksImplemented_ShouldFireSerializingThenSerialized()
    {
        var log = new List<string>();
        var model = new SerializeCallbackModel(log) { Value = 1 };

        _ = TomlSerializer.Serialize(model);

        CollectionAssert.AreEqual(new[] { "OnSerializing", "OnSerialized" }, log);
    }

    /// <summary>
    /// Verifies that a mutation performed in <see cref="IOnSerializing.OnSerializing" /> is reflected in the
    /// emitted text, since the callback runs before the members are written.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenOnSerializingMutatesState_ShouldReflectMutationInOutput()
    {
        var model = new MutatingSerializeModel { Value = 1 };

        string text = TomlSerializer.Serialize(model);

        // OnSerializing sets Value to 42 before the table is written.
        Assert.AreEqual("Value = 42\n", text);
    }

    /// <summary>
    /// Verifies that deserializing a value invokes <see cref="IOnDeserializing.OnDeserializing" /> before
    /// <see cref="IOnDeserialized.OnDeserialized" />, in that order.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCallbacksImplemented_ShouldFireDeserializingThenDeserialized()
    {
        DeserializeCallbackModel model = TomlSerializer.Deserialize<DeserializeCallbackModel>("Value = 1\n");

        CollectionAssert.AreEqual(new[] { "OnDeserializing", "OnDeserialized" }, model.Log);
    }

    /// <summary>
    /// Verifies that <see cref="IOnDeserializing.OnDeserializing" /> runs before settable members are assigned, so
    /// it observes the member at its constructed default rather than the value read from the input.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenOnDeserializing_ShouldRunBeforeSettableMembersAssigned()
    {
        DeserializingObservesDefaultModel model = TomlSerializer.Deserialize<DeserializingObservesDefaultModel>("Value = 7\n");

        Assert.AreEqual(0, model.ValueAtDeserializing);
        Assert.AreEqual(7, model.Value);
    }

    /// <summary>
    /// Verifies that <see cref="IOnDeserialized.OnDeserialized" /> runs after every settable member is assigned,
    /// so it observes the value read from the input.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenOnDeserialized_ShouldRunAfterSettableMembersAssigned()
    {
        DeserializedObservesValueModel model = TomlSerializer.Deserialize<DeserializedObservesValueModel>("Value = 7\n");

        Assert.AreEqual(7, model.ValueAtDeserialized);
        Assert.AreEqual(7, model.Value);
    }

    /// <summary>
    /// Verifies that for a type built through a parameterized constructor,
    /// <see cref="IOnDeserializing.OnDeserializing" /> observes the constructor-bound argument, because the
    /// instance does not exist until the constructor has consumed it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenParameterizedConstructorAndOnDeserializing_ShouldObserveConstructorArgument()
    {
        ConstructorDeserializingModel model = TomlSerializer.Deserialize<ConstructorDeserializingModel>("Value = 5\n");

        Assert.AreEqual(5, model.ValueAtDeserializing);
        Assert.AreEqual(5, model.Value);
    }

    /// <summary>
    /// Verifies that a value implementing all four callbacks fires no read callbacks on serialize and no write
    /// callbacks on deserialize, so the two lifecycles stay separate.
    /// </summary>
    [TestMethod]
    public void SerializeDeserialize_WhenAllCallbacks_ShouldFireOnlyRelevantLifecycle()
    {
        var serializeLog = new List<string>();
        var model = new AllCallbacksModel(serializeLog) { Value = 1 };

        string text = TomlSerializer.Serialize(model);
        CollectionAssert.AreEqual(new[] { "OnSerializing", "OnSerialized" }, serializeLog);

        AllCallbacksModel roundTripped = TomlSerializer.Deserialize<AllCallbacksModel>(text);
        CollectionAssert.AreEqual(new[] { "OnDeserializing", "OnDeserialized" }, roundTripped.Log);
    }

    /// <summary>
    /// A model that records its serialize callbacks into an externally supplied log.
    /// </summary>
    private sealed class SerializeCallbackModel
        : IOnSerializing, IOnSerialized
    {
        /// <summary>
        /// The log that records the callback order.
        /// </summary>
        private readonly List<string> _log;

        /// <summary>
        /// Initializes a new instance of the <see cref="SerializeCallbackModel" /> class.
        /// </summary>
        /// <param name="log">The log that records the callback order.</param>
        public SerializeCallbackModel(List<string> log)
        {
            _log = log;
        }

        /// <summary>
        /// Gets or sets the value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <inheritdoc />
        public void OnSerializing() => _log.Add("OnSerializing");

        /// <inheritdoc />
        public void OnSerialized() => _log.Add("OnSerialized");
    }

    /// <summary>
    /// A model whose serializing callback mutates a member before it is written.
    /// </summary>
    private sealed class MutatingSerializeModel
        : IOnSerializing
    {
        /// <summary>
        /// Gets or sets the value, overwritten by <see cref="OnSerializing" /> before the member is written.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <inheritdoc />
        public void OnSerializing() => Value = 42;
    }

    /// <summary>
    /// A model that records its deserialize callbacks into an internal log surfaced for assertion.
    /// </summary>
    private sealed class DeserializeCallbackModel
        : IOnDeserializing, IOnDeserialized
    {
        /// <summary>
        /// Gets the log that records the callback order.
        /// </summary>
        /// <value>The callback log.</value>
        public List<string> Log { get; } = new();

        /// <summary>
        /// Gets or sets the value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <inheritdoc />
        public void OnDeserializing() => Log.Add("OnDeserializing");

        /// <inheritdoc />
        public void OnDeserialized() => Log.Add("OnDeserialized");
    }

    /// <summary>
    /// A model whose deserializing callback captures the member value before any settable member is assigned.
    /// </summary>
    private sealed class DeserializingObservesDefaultModel
        : IOnDeserializing
    {
        /// <summary>
        /// Gets or sets the value read from the input.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <summary>
        /// Gets the value observed when <see cref="OnDeserializing" /> ran.
        /// </summary>
        /// <value>The observed value.</value>
        public int ValueAtDeserializing { get; private set; }

        /// <inheritdoc />
        public void OnDeserializing() => ValueAtDeserializing = Value;
    }

    /// <summary>
    /// A model whose deserialized callback captures the member value after every settable member is assigned.
    /// </summary>
    private sealed class DeserializedObservesValueModel
        : IOnDeserialized
    {
        /// <summary>
        /// Gets or sets the value read from the input.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <summary>
        /// Gets the value observed when <see cref="OnDeserialized" /> ran.
        /// </summary>
        /// <value>The observed value.</value>
        public int ValueAtDeserialized { get; private set; }

        /// <inheritdoc />
        public void OnDeserialized() => ValueAtDeserialized = Value;
    }

    /// <summary>
    /// A model built through a parameterized constructor whose deserializing callback observes the bound argument.
    /// </summary>
    private sealed class ConstructorDeserializingModel
        : IOnDeserializing
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ConstructorDeserializingModel" /> class.
        /// </summary>
        /// <param name="value">The value bound through the constructor.</param>
        public ConstructorDeserializingModel(int value)
        {
            Value = value;
        }

        /// <summary>
        /// Gets the value, supplied through the constructor.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; }

        /// <summary>
        /// Gets the value observed when <see cref="OnDeserializing" /> ran.
        /// </summary>
        /// <value>The observed value.</value>
        public int ValueAtDeserializing { get; private set; }

        /// <inheritdoc />
        public void OnDeserializing() => ValueAtDeserializing = Value;
    }

    /// <summary>
    /// A model implementing all four callbacks, used to confirm the read and write lifecycles do not overlap.
    /// </summary>
    private sealed class AllCallbacksModel
        : IOnSerializing, IOnSerialized, IOnDeserializing, IOnDeserialized
    {
        /// <summary>
        /// The serialize log supplied by the caller, used only when the instance is written.
        /// </summary>
        private readonly List<string>? _serializeLog;

        /// <summary>
        /// Initializes a new instance of the <see cref="AllCallbacksModel" /> class for deserialization.
        /// </summary>
        public AllCallbacksModel()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="AllCallbacksModel" /> class with a serialize log.
        /// </summary>
        /// <param name="serializeLog">The log that records the serialize callbacks.</param>
        public AllCallbacksModel(List<string> serializeLog)
        {
            _serializeLog = serializeLog;
        }

        /// <summary>
        /// Gets the log that records the deserialize callbacks.
        /// </summary>
        /// <value>The deserialize log.</value>
        public List<string> Log { get; } = new();

        /// <summary>
        /// Gets or sets the value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <inheritdoc />
        public void OnSerializing() => _serializeLog?.Add("OnSerializing");

        /// <inheritdoc />
        public void OnSerialized() => _serializeLog?.Add("OnSerialized");

        /// <inheritdoc />
        public void OnDeserializing() => Log.Add("OnDeserializing");

        /// <inheritdoc />
        public void OnDeserialized() => Log.Add("OnDeserialized");
    }

    /// <summary>
    /// Verifies that a member declared as a type that is not sealed, holding an instance of a type derived from it that
    /// implements the callbacks, has them fire around its write, and that a value type implementing them has them fire
    /// too, on every write.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenARuntimeTypeOrAValueTypeImplementsCallbacks_ShouldFireThem()
    {
        var log = new List<string>();
        var model = new CallbackHolderModel { Base = new DerivedCallbackModel(log) { Value = 1 }, Plain = new CallbackBaseModel { Value = 2 }, Struct = new CallbackStruct(log) };

        for (int write = 0; write < 3; write++)
        {
            log.Clear();

            Assert.AreEqual("[Base]\nValue = 1\n\n[Plain]\nValue = 2\n\n[Struct]\nValue = 3\n", TomlSerializer.Serialize(model), $"write {write}");
            CollectionAssert.AreEqual(new[] { "derived: OnSerializing", "derived: OnSerialized", "struct: OnSerializing", "struct: OnSerialized" }, log, $"write {write}");
        }
    }

    /// <summary>
    /// Verifies that on the first write of a type with a set of options the type's serializing callback runs before its
    /// members' names are resolved by the naming policy, and on later writes only the callbacks run.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenTheFirstWriteResolvesNames_ShouldRunTheSerializingCallbackFirst()
    {
        var log = new List<string>();
        var options = new TomlSerializerOptions { PropertyNamingPolicy = new LoggingNamingPolicy(log) };
        var model = new SerializeCallbackModel(log) { Value = 5 };

        _ = TomlSerializer.Serialize(model, options);
        CollectionAssert.AreEqual(new[] { "OnSerializing", "name: Value", "OnSerialized" }, log);

        log.Clear();
        _ = TomlSerializer.Serialize(model, options);
        CollectionAssert.AreEqual(new[] { "OnSerializing", "OnSerialized" }, log);
    }

    /// <summary>
    /// A model holding members whose runtime types differ in how they implement the callbacks.
    /// </summary>
    private sealed class CallbackHolderModel
    {
        /// <summary>
        /// Gets or sets an instance of a derived type that implements the callbacks.
        /// </summary>
        /// <value>The instance, or <see langword="null" />.</value>
        public CallbackBaseModel? Base { get; set; }

        /// <summary>
        /// Gets or sets an instance of the base type, which implements none.
        /// </summary>
        /// <value>The instance, or <see langword="null" />.</value>
        public CallbackBaseModel? Plain { get; set; }

        /// <summary>
        /// Gets or sets a value type that implements the callbacks.
        /// </summary>
        /// <value>The value.</value>
        public CallbackStruct Struct { get; set; }
    }

    /// <summary>
    /// A type that is not sealed and implements no callback.
    /// </summary>
    private class CallbackBaseModel
    {
        /// <summary>
        /// Gets or sets the value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }
    }

    /// <summary>
    /// A type derived from <see cref="CallbackBaseModel" /> that implements both write callbacks.
    /// </summary>
    private sealed class DerivedCallbackModel
        : CallbackBaseModel, IOnSerializing, IOnSerialized
    {
        /// <summary>The log the callbacks record in.</summary>
        private readonly List<string> _log;

        /// <summary>
        /// Initializes a new instance of the <see cref="DerivedCallbackModel" /> class.
        /// </summary>
        /// <param name="log">The log the callbacks record in.</param>
        public DerivedCallbackModel(List<string> log)
        {
            _log = log;
        }

        /// <inheritdoc />
        public void OnSerializing() => _log.Add("derived: OnSerializing");

        /// <inheritdoc />
        public void OnSerialized() => _log.Add("derived: OnSerialized");
    }

    /// <summary>
    /// A value type that implements both write callbacks.
    /// </summary>
    private readonly struct CallbackStruct
        : IOnSerializing, IOnSerialized
    {
        /// <summary>The log the callbacks record in.</summary>
        private readonly List<string>? _log;

        /// <summary>
        /// Initializes a new instance of the <see cref="CallbackStruct" /> struct.
        /// </summary>
        /// <param name="log">The log the callbacks record in.</param>
        public CallbackStruct(List<string> log)
        {
            _log = log;
        }

        /// <summary>
        /// Gets the value.
        /// </summary>
        /// <value>Three.</value>
        public int Value => 3;

        /// <inheritdoc />
        public void OnSerializing() => _log?.Add("struct: OnSerializing");

        /// <inheritdoc />
        public void OnSerialized() => _log?.Add("struct: OnSerialized");
    }

    /// <summary>
    /// A naming policy that records each name it converts and leaves it unchanged.
    /// </summary>
    private sealed class LoggingNamingPolicy
        : NamingPolicy
    {
        /// <summary>The log the policy records in.</summary>
        private readonly List<string> _log;

        /// <summary>
        /// Initializes a new instance of the <see cref="LoggingNamingPolicy" /> class.
        /// </summary>
        /// <param name="log">The log the policy records in.</param>
        public LoggingNamingPolicy(List<string> log)
        {
            _log = log;
        }

        /// <inheritdoc />
        public override string ConvertName(string name)
        {
            _log.Add("name: " + name);
            return name;
        }
    }
}
