// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberDescriptorTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for the shared <see cref="FlatMemberDescriptor" />, compiled into the test project of each line format
/// that compiles it.
/// </summary>
[TestClass]
public sealed partial class FlatMemberDescriptorTests
{
    /// <summary>
    /// A record with a renamed required property, an ordered property and a read-only field.
    /// </summary>
    private sealed class MemberSample
    {
        /// <summary>A read-only field, which can be read but not written.</summary>
        public readonly int ImmutableField = 12;

        /// <summary>
        /// Gets or sets a required property written under another name.
        /// </summary>
        [Required]
        [PropertyName("CUSTOM_KEY")]
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets a property with an explicit serialization order.
        /// </summary>
        [PropertyOrder(2)]
        public int Number { get; set; }

        /// <summary>
        /// Gets or sets an optional date, written under the naming policy's name.
        /// </summary>
        public DateOnly? MaybeDay { get; set; }
    }

    /// <summary>
    /// A record whose property is declared with the C# <see langword="required" /> keyword.
    /// </summary>
    private sealed class RequiredKeywordSample
    {
        /// <summary>
        /// Gets or sets a property the keyword makes required.
        /// </summary>
        public required int Count { get; set; }
    }

    /// <summary>
    /// A record with a property written under a name beyond ASCII, and a property that is not a scalar.
    /// </summary>
    private sealed class NonAsciiSample
    {
        /// <summary>
        /// Gets or sets a value written under a name with an accented letter.
        /// </summary>
        [PropertyName("Caf\u00E9")]
        public int Value { get; set; }

        /// <summary>
        /// Gets or sets a list, which no line format writes as a scalar.
        /// </summary>
        public List<int> Items { get; set; } = [];
    }
}
