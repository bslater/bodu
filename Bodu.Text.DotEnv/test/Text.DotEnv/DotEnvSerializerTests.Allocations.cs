// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DotEnvSerializerTests.Allocations.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv;

/// <summary>
/// Contains the allocation tests for <see cref="DotEnvSerializer" />, which pin the bytes a call allocates, counted with
/// <see cref="GC.GetAllocatedBytesForCurrentThread" /> after warm-up calls, so that they do not depend on timing.
/// </summary>
public partial class DotEnvSerializerTests
{
    /// <summary>The last object an allocation test made, kept so that the allocation cannot be optimized away.</summary>
    private static object? s_allocated;

    /// <summary>
    /// A POCO of ten text members, which an allocation test serializes beside a dictionary of the same entries.
    /// </summary>
    public sealed class TenMemberConfig
    {
        /// <summary>Gets or sets the value of key <c>A</c>.</summary>
        /// <value>The value.</value>
        public string A { get; set; } = "a";

        /// <summary>Gets or sets the value of key <c>B</c>.</summary>
        /// <value>The value.</value>
        public string B { get; set; } = "b";

        /// <summary>Gets or sets the value of key <c>C</c>.</summary>
        /// <value>The value.</value>
        public string C { get; set; } = "c";

        /// <summary>Gets or sets the value of key <c>D</c>.</summary>
        /// <value>The value.</value>
        public string D { get; set; } = "d";

        /// <summary>Gets or sets the value of key <c>E</c>.</summary>
        /// <value>The value.</value>
        public string E { get; set; } = "e";

        /// <summary>Gets or sets the value of key <c>F</c>.</summary>
        /// <value>The value.</value>
        public string F { get; set; } = "f";

        /// <summary>Gets or sets the value of key <c>G</c>.</summary>
        /// <value>The value.</value>
        public string G { get; set; } = "g";

        /// <summary>Gets or sets the value of key <c>H</c>.</summary>
        /// <value>The value.</value>
        public string H { get; set; } = "h";

        /// <summary>Gets or sets the value of key <c>I</c>.</summary>
        /// <value>The value.</value>
        public string I { get; set; } = "i";

        /// <summary>Gets or sets the value of key <c>J</c>.</summary>
        /// <value>The value.</value>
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
    public sealed class TenNumberConfig
    {
        /// <summary>Gets or sets the value of key <c>A</c>.</summary>
        /// <value>The value.</value>
        public int A { get; set; } = 1;

        /// <summary>Gets or sets the value of key <c>B</c>.</summary>
        /// <value>The value.</value>
        public int B { get; set; } = 2;

        /// <summary>Gets or sets the value of key <c>C</c>.</summary>
        /// <value>The value.</value>
        public int C { get; set; } = 3;

        /// <summary>Gets or sets the value of key <c>D</c>.</summary>
        /// <value>The value.</value>
        public int D { get; set; } = 4;

        /// <summary>Gets or sets the value of key <c>E</c>.</summary>
        /// <value>The value.</value>
        public int E { get; set; } = 5;

        /// <summary>Gets or sets the value of key <c>F</c>.</summary>
        /// <value>The value.</value>
        public int F { get; set; } = 6;

        /// <summary>Gets or sets the value of key <c>G</c>.</summary>
        /// <value>The value.</value>
        public int G { get; set; } = 7;

        /// <summary>Gets or sets the value of key <c>H</c>.</summary>
        /// <value>The value.</value>
        public int H { get; set; } = 8;

        /// <summary>Gets or sets the value of key <c>I</c>.</summary>
        /// <value>The value.</value>
        public int I { get; set; } = 9;

        /// <summary>Gets or sets the value of key <c>J</c>.</summary>
        /// <value>The value.</value>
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

        long pocoBytes = MeasureAllocations(() => DotEnvSerializer.Serialize(poco));
        long dictionaryBytes = MeasureAllocations(() => DotEnvSerializer.Serialize(dictionary));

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
        var whenWritingDefault = new DotEnvSerializerOptions { DefaultIgnoreCondition = IgnoreCondition.WhenWritingDefault };
        var never = new DotEnvSerializerOptions { DefaultIgnoreCondition = IgnoreCondition.Never };

        long whenWritingDefaultBytes = MeasureAllocations(() => DotEnvSerializer.Serialize(poco, whenWritingDefault));
        long neverBytes = MeasureAllocations(() => DotEnvSerializer.Serialize(poco, never));

        Assert.IsLessThanOrEqualTo(neverBytes + 64, whenWritingDefaultBytes, $"WhenWritingDefault: {whenWritingDefaultBytes} B; Never: {neverBytes} B; .NET {Environment.Version}.");
    }

    /// <summary>
    /// Verifies that deserializing a POCO of ten numbers from UTF-8 allocates only the POCO itself: its members are bound
    /// from the bytes, without a string, a boxed value or a list of entries.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenThePocoHasTenNumbers_ShouldAllocateOnlyTheResult()
    {
        byte[] document = System.Text.Encoding.UTF8.GetBytes(DotEnvSerializer.Serialize(new TenNumberConfig()));

        long resultBytes = MeasureAllocations(() => s_allocated = new TenNumberConfig());
        long deserializeBytes = MeasureAllocations(() => s_allocated = DotEnvSerializer.Deserialize<TenNumberConfig>(document));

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
            DotEnvSerializer.Serialize(buffer, poco);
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
