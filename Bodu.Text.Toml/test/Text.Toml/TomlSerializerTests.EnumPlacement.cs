// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlSerializerTests.EnumPlacement.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Serialization;
using Bodu.Text.Toml.Serialization;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that an enumeration member, under a wire name that needs no escape, one that needs escapes, one beyond
/// ASCII and an empty one, is written in every place a TOML document holds a value as a writer that buffers its
/// document writes it, and that a wire name holding an unpaired surrogate fails as the writer fails for that text.
/// </summary>
public partial class TomlSerializerTests
{
    /// <summary>
    /// Gets the members of <see cref="PlacedEnum" />.
    /// </summary>
    /// <value>One row per member.</value>
    public static IEnumerable<object[]> PlacedEnumMembers => Enum.GetValues<PlacedEnum>().Select(static member => new object[] { member });

    /// <summary>
    /// Verifies that a member is written on a table's line before and after a section, in a section, in an inline
    /// array, in an array of tables, in an inline table, in an array buffered because its first element is a table,
    /// and as a dictionary's value, as a writer that buffers its document writes it, by the default converter and by a
    /// string converter with a naming policy.
    /// </summary>
    /// <param name="member">The member written everywhere.</param>
    [TestMethod]
    [DynamicData(nameof(PlacedEnumMembers))]
    public void Serialize_WhenAnEnumMemberIsWrittenInEveryPlace_ShouldWriteWhatTheBufferedWriterWrites(PlacedEnum member)
    {
        var policyOptions = new TomlSerializerOptions();
        policyOptions.Converters.Add(new TomlStringEnumConverter(NamingPolicy.KebabCaseUpper, allowIntegerValues: false));

        foreach (TomlSerializerOptions options in (TomlSerializerOptions[])[new(), policyOptions])
        {
            EnumPlaces model = CreateEnumPlaces(member);

            string written = TomlSerializer.Serialize(model, options);

            Assert.AreEqual(WriteThroughBufferedWriter(model, options), written, $"{member}, policy {options.Converters.Count > 0}");
            Assert.AreEqual(written, TomlSerializer.Serialize(model, options), $"{member} written again");
        }
    }

    /// <summary>
    /// Verifies that a member whose wire name a naming policy ends with an unpaired surrogate fails, in every place,
    /// with the <see cref="ArgumentException" /> the writer throws for that text, and that the next write on the thread
    /// writes as before.
    /// </summary>
    [TestMethod]
    public void Serialize_WhenAnEnumWireNameHoldsALoneSurrogate_ShouldThrowTheWritersException()
    {
        var options = new TomlSerializerOptions();
        options.Converters.Add(new TomlStringEnumConverter(new LoneSurrogateSuffixPolicy(), allowIntegerValues: false));
        EnumPlaces model = CreateEnumPlaces(PlacedEnum.Plain);
        string expected = TomlSerializer.Serialize(model);

        _ = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = TomlSerializer.Serialize(model, options);
        });

        Assert.AreEqual(expected, TomlSerializer.Serialize(model));
    }

    /// <summary>
    /// Creates a model holding the specified member in every place.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns>The model.</returns>
    private static EnumPlaces CreateEnumPlaces(PlacedEnum member) =>
        new()
        {
            Top = member,
            Inline = [member, PlacedEnum.Plain, member],
            Section = new EnumSection { Value = member, Values = [member] },
            Late = member,
            Tables = [new EnumSection { Value = member }, new EnumSection { Value = PlacedEnum.Plain, Values = [member, member] }],
            Mixed = [new EnumSection { Value = member }, member, new List<object> { member, new EnumSection { Value = member } }],
            InlineTables = [1L, new EnumSection { Value = member, Values = [member] }],
            Map = new Dictionary<string, PlacedEnum>(StringComparer.Ordinal) { ["first"] = member, ["second key"] = PlacedEnum.Plain },
        };

    /// <summary>
    /// The members written in every place, under wire names that stress the writer's encoding of strings.
    /// </summary>
    public enum PlacedEnum
    {
        /// <summary>A member whose name needs no escape.</summary>
        Plain,

        /// <summary>A member whose wire name holds a quote and a backslash.</summary>
        [StringEnumMemberName("say \"hi\" \\ bye")]
        Quoted,

        /// <summary>A member whose wire name holds control characters.</summary>
        [StringEnumMemberName("tab\there\nline\u0001end\u007f")]
        Control,

        /// <summary>A member whose wire name holds characters beyond ASCII, a pair of surrogates among them.</summary>
        [StringEnumMemberName("café \U0001F600")]
        Unicode,

        /// <summary>A member whose wire name is empty.</summary>
        [StringEnumMemberName("")]
        Empty,

        /// <summary>A member written by its CLR name, which the naming policy changes.</summary>
        SecondValue,
    }

    /// <summary>
    /// A model holding a member in every place a TOML document holds a value.
    /// </summary>
    private sealed class EnumPlaces
    {
        /// <summary>
        /// Gets or sets a member on the root table's line, before any section.
        /// </summary>
        /// <value>The member.</value>
        public PlacedEnum Top { get; set; }

        /// <summary>
        /// Gets or sets members in an inline array.
        /// </summary>
        /// <value>The members, or <see langword="null" />.</value>
        public List<PlacedEnum>? Inline { get; set; }

        /// <summary>
        /// Gets or sets a section holding members.
        /// </summary>
        /// <value>The section, or <see langword="null" />.</value>
        public EnumSection? Section { get; set; }

        /// <summary>
        /// Gets or sets a member on the root table's line after a section, written in front of the sections.
        /// </summary>
        /// <value>The member.</value>
        public PlacedEnum Late { get; set; }

        /// <summary>
        /// Gets or sets an array of tables holding members.
        /// </summary>
        /// <value>The tables, or <see langword="null" />.</value>
        public List<EnumSection>? Tables { get; set; }

        /// <summary>
        /// Gets or sets an array whose first element is a table, which the writer buffers until it closes.
        /// </summary>
        /// <value>The values, or <see langword="null" />.</value>
        public List<object>? Mixed { get; set; }

        /// <summary>
        /// Gets or sets an inline array holding an inline table, its first element being a scalar.
        /// </summary>
        /// <value>The values, or <see langword="null" />.</value>
        public List<object>? InlineTables { get; set; }

        /// <summary>
        /// Gets or sets a dictionary whose values are members, under a bare key and a quoted one.
        /// </summary>
        /// <value>The members by key, or <see langword="null" />.</value>
        public Dictionary<string, PlacedEnum>? Map { get; set; }
    }

    /// <summary>
    /// A table holding a member and an inline array of members.
    /// </summary>
    private sealed class EnumSection
    {
        /// <summary>
        /// Gets or sets a member.
        /// </summary>
        /// <value>The member.</value>
        public PlacedEnum Value { get; set; }

        /// <summary>
        /// Gets or sets members in an inline array.
        /// </summary>
        /// <value>The members, or <see langword="null" />.</value>
        public List<PlacedEnum>? Values { get; set; }
    }
}
