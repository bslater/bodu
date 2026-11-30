// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies how the parser reads documents in the simple block form. Test methods live in the member-specific partial
/// files (for example <c>YamlParserTests.NodePositions.cs</c>).
/// </summary>
[TestClass]
public partial class YamlParserTests
{
    /// <summary>
    /// A mapping of two integer members, to which a node that is not an integer cannot bind.
    /// </summary>
    private sealed class PositionPair
    {
        /// <summary>
        /// Gets or sets the first member.
        /// </summary>
        /// <value>The first member's value.</value>
        public int A { get; set; }

        /// <summary>
        /// Gets or sets the second member.
        /// </summary>
        /// <value>The second member's value.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A mapping of a nested mapping and a sequence of integers.
    /// </summary>
    private sealed class PositionOuter
    {
        /// <summary>
        /// Gets or sets the nested mapping.
        /// </summary>
        /// <value>The nested mapping, or <see langword="null" />.</value>
        public PositionPair? X { get; set; }

        /// <summary>
        /// Gets or sets the sequence of integers.
        /// </summary>
        /// <value>The sequence, or <see langword="null" />.</value>
        public List<int>? Items { get; set; }
    }
}
