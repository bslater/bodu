// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniSerializerTests.Allocations.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;

namespace Bodu.Text.Ini;

/// <summary>
/// Contains the allocation tests for <see cref="IniSerializer" />, which pin the bytes a call allocates, counted with
/// <see cref="GC.GetAllocatedBytesForCurrentThread" /> after warm-up calls, so that they do not depend on timing.
/// </summary>
public partial class IniSerializerTests
{
    /// <summary>The last object an allocation test made, kept so that the allocation cannot be optimized away.</summary>
    private static object? s_allocated;

    /// <summary>
    /// A POCO of ten text members, which an allocation test serializes beside a dictionary of the same entries.
    /// </summary>
    private sealed class TenMemberConfig
    {
        /// <summary>Gets or sets the value of key <c>A</c>.</summary>
        public string A { get; set; } = "a";

        /// <summary>Gets or sets the value of key <c>B</c>.</summary>
        public string B { get; set; } = "b";

        /// <summary>Gets or sets the value of key <c>C</c>.</summary>
        public string C { get; set; } = "c";

        /// <summary>Gets or sets the value of key <c>D</c>.</summary>
        public string D { get; set; } = "d";

        /// <summary>Gets or sets the value of key <c>E</c>.</summary>
        public string E { get; set; } = "e";

        /// <summary>Gets or sets the value of key <c>F</c>.</summary>
        public string F { get; set; } = "f";

        /// <summary>Gets or sets the value of key <c>G</c>.</summary>
        public string G { get; set; } = "g";

        /// <summary>Gets or sets the value of key <c>H</c>.</summary>
        public string H { get; set; } = "h";

        /// <summary>Gets or sets the value of key <c>I</c>.</summary>
        public string I { get; set; } = "i";

        /// <summary>Gets or sets the value of key <c>J</c>.</summary>
        public string J { get; set; } = "j";

        /// <summary>
        /// Creates a dictionary of the same keys and values as the members.
        /// </summary>
        /// <returns>The dictionary.</returns>
        public Dictionary<string, string> ToDictionary() => new()
        {
            ["A"] = A, ["B"] = B, ["C"] = C, ["D"] = D, ["E"] = E, ["F"] = F, ["G"] = G, ["H"] = H, ["I"] = I, ["J"] = J,
        };
    }

    /// <summary>
    /// A POCO of ten numbers, none of them zero, which an allocation test serializes under two ignore conditions.
    /// </summary>
    private sealed class TenNumberConfig
    {
        /// <summary>Gets or sets the value of key <c>A</c>.</summary>
        public int A { get; set; } = 1;

        /// <summary>Gets or sets the value of key <c>B</c>.</summary>
        public int B { get; set; } = 2;

        /// <summary>Gets or sets the value of key <c>C</c>.</summary>
        public int C { get; set; } = 3;

        /// <summary>Gets or sets the value of key <c>D</c>.</summary>
        public int D { get; set; } = 4;

        /// <summary>Gets or sets the value of key <c>E</c>.</summary>
        public int E { get; set; } = 5;

        /// <summary>Gets or sets the value of key <c>F</c>.</summary>
        public int F { get; set; } = 6;

        /// <summary>Gets or sets the value of key <c>G</c>.</summary>
        public int G { get; set; } = 7;

        /// <summary>Gets or sets the value of key <c>H</c>.</summary>
        public int H { get; set; } = 8;

        /// <summary>Gets or sets the value of key <c>I</c>.</summary>
        public int I { get; set; } = 9;

        /// <summary>Gets or sets the value of key <c>J</c>.</summary>
        public int J { get; set; } = 10;
    }

    /// <summary>
    /// Verifies that serializing a POCO of ten text members allocates no more than serializing a dictionary of the same
    /// entries, within 1 KiB, rather than reflecting over the POCO's members on every call.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenThePocoHasTenMembers_ShouldAllocateNoMoreThanForADictionaryOfTheSameEntries()
    {
        var poco = new TenMemberConfig();
        Dictionary<string, string> dictionary = poco.ToDictionary();

        long pocoBytes = MeasureAllocations(() => IniSerializer.Serialize(poco));
        long dictionaryBytes = MeasureAllocations(() => IniSerializer.Serialize(dictionary));

        Assert.IsLessThanOrEqualTo(dictionaryBytes + 1024, pocoBytes, $"POCO: {pocoBytes} B; dictionary: {dictionaryBytes} B; .NET {Environment.Version}.");
    }

    /// <summary>
    /// Verifies that serializing a POCO of ten non-zero numbers with <see cref="IgnoreCondition.WhenWritingDefault" />
    /// allocates no more than with <see cref="IgnoreCondition.Never" />, within 64 bytes, rather than boxing a new
    /// default value for every member it tests.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenTheConditionIsWhenWritingDefault_ShouldAllocateNoMoreThanWithNever()
    {
        var poco = new TenNumberConfig();
        var whenWritingDefault = new IniSerializerOptions { DefaultIgnoreCondition = IgnoreCondition.WhenWritingDefault };
        var never = new IniSerializerOptions { DefaultIgnoreCondition = IgnoreCondition.Never };

        long whenWritingDefaultBytes = MeasureAllocations(() => IniSerializer.Serialize(poco, whenWritingDefault));
        long neverBytes = MeasureAllocations(() => IniSerializer.Serialize(poco, never));

        Assert.IsLessThanOrEqualTo(neverBytes + 64, whenWritingDefaultBytes, $"WhenWritingDefault: {whenWritingDefaultBytes} B; Never: {neverBytes} B; .NET {Environment.Version}.");
    }

    /// <summary>
    /// Verifies that deserializing a POCO of ten numbers from UTF-8 allocates only the POCO itself: its members are bound
    /// from ranges of the input, without a string, a boxed value or a document of entries.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenThePocoHasTenNumbers_ShouldAllocateOnlyTheResult()
    {
        byte[] document = System.Text.Encoding.UTF8.GetBytes(IniSerializer.Serialize(new TenNumberConfig()));

        long resultBytes = MeasureAllocations(() => s_allocated = new TenNumberConfig());
        long deserializeBytes = MeasureAllocations(() => s_allocated = IniSerializer.Deserialize<TenNumberConfig>(document));

        Assert.AreEqual(resultBytes, deserializeBytes, $".NET {Environment.Version}.");
        Assert.IsInstanceOfType<TenNumberConfig>(s_allocated);
    }

    /// <summary>
    /// Verifies that serializing a POCO of ten numbers to a buffer writer allocates nothing: each number is formatted into
    /// the output as UTF-8, without a string or a boxed value.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenThePocoHasTenNumbers_ForABufferWriter_ShouldAllocateNothing()
    {
        var poco = new TenNumberConfig();
        var buffer = new System.Buffers.ArrayBufferWriter<byte>(4096);

        long bytes = MeasureAllocations(() =>
        {
            buffer.ResetWrittenCount();
            IniSerializer.Serialize(buffer, poco);
        });

        Assert.AreEqual(0L, bytes, $".NET {Environment.Version}.");
    }

    /// <summary>
    /// Calls an action three times to warm up and once measured, and returns the bytes the measured call allocated on
    /// the current thread.
    /// </summary>
    /// <param name="action">The action to measure.</param>
    /// <returns>The bytes allocated by the measured call.</returns>
    /// <remarks>
    /// Reflection generates the code of a property's getter or setter on its second call, so the warm-up calls each
    /// accessor more than once and the measured call sees only the steady state.
    /// </remarks>
    private static long MeasureAllocations(Action action)
    {
        for (int i = 0; i < 3; i++)
            action();

        long before = GC.GetAllocatedBytesForCurrentThread();
        action();

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
