// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.Read.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the token stream produced by <see cref="Utf8YamlReader.Read" />.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Verifies that a document whose mappings and sequences nest to depths up to the maximum a document may nest to is
    /// read to its innermost scalar and back out, each container's start token matched by an end token, at every depth.
    /// </summary>
    /// <param name="depth">The number of nested containers.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(17)]
    [DataRow(63)]
    [DataRow(64)]
    public void Read_WhenContainersNestUpToTheMaximumDepth_ShouldReadEveryLevel(int depth)
    {
        var yaml = new StringBuilder();
        for (int level = 0; level < depth; level++)
            yaml.Append(level % 2 == 0 ? "{a: " : "[");

        yaml.Append('1');
        for (int level = depth - 1; level >= 0; level--)
            yaml.Append(level % 2 == 0 ? "}" : "]");

        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(yaml.ToString()), new YamlReaderOptions { MaxDepth = 128 });
        var transcript = new StringBuilder();
        while (reader.Read())
            transcript.Append(reader.TokenType).Append(' ').Append(reader.CurrentDepth).Append('\n');

        var expected = new StringBuilder();
        for (int level = 0; level < depth; level++)
        {
            expected.Append(level % 2 == 0 ? YamlTokenType.StartMapping : YamlTokenType.StartSequence).Append(' ').Append(level + 1).Append('\n');
            if (level % 2 == 0)
                expected.Append(YamlTokenType.PropertyName).Append(' ').Append(level + 1).Append('\n');
        }

        expected.Append(YamlTokenType.Integer).Append(' ').Append(depth).Append('\n');
        for (int level = depth - 1; level >= 0; level--)
            expected.Append(level % 2 == 0 ? YamlTokenType.EndMapping : YamlTokenType.EndSequence).Append(' ').Append(level).Append('\n');

        Assert.AreEqual(expected.ToString(), transcript.ToString());
    }

    /// <summary>
    /// Verifies that aliases that nest the walk deeper than a document may nest are read to their innermost scalar and
    /// back out, each container's start token matched by an end token, and each container's entries after the alias it
    /// holds read once the alias is, at every depth.
    /// </summary>
    /// <param name="anchors">
    /// The number of anchored mappings, each holding the one before it through an alias; the last nests the walk to a
    /// depth of twice this number, plus one.
    /// </param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(31)]
    [DataRow(32)]
    [DataRow(33)]
    [DataRow(34)]
    [DataRow(48)]
    public void Read_WhenAliasesNestTheWalkPastTheMaximumDepth_ShouldReadEveryLevel(int anchors)
    {
        var yaml = new StringBuilder("l0: &l0 {k: [1, 2], z: 3}\n");
        for (int anchor = 1; anchor < anchors; anchor++)
            yaml.Append('l').Append(anchor).Append(": &l").Append(anchor).Append(" {k: [*l").Append(anchor - 1).Append(", 2], z: 3}\n");

        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(yaml.ToString()));
        var transcript = new StringBuilder();
        while (reader.Read())
        {
            string? value = reader.TokenType switch
            {
                YamlTokenType.PropertyName => reader.GetString(),
                YamlTokenType.Integer => reader.GetInt64().ToString(CultureInfo.InvariantCulture),
                _ => null,
            };

            AppendToken(transcript, reader.TokenType, reader.CurrentDepth, value);
        }

        var expected = new StringBuilder();
        AppendToken(expected, YamlTokenType.StartMapping, 1, null);
        for (int anchor = 0; anchor < anchors; anchor++)
        {
            AppendToken(expected, YamlTokenType.PropertyName, 1, "l" + anchor.ToString(CultureInfo.InvariantCulture));
            AppendAnchored(expected, anchor, 1);
        }

        AppendToken(expected, YamlTokenType.EndMapping, 0, null);
        Assert.AreEqual(expected.ToString(), transcript.ToString());

        // The tokens of an anchored mapping, {k: [<the mapping before it, or 1>, 2], z: 3}, read inside a container
        // at the given depth.
        static void AppendAnchored(StringBuilder expected, int anchor, int depth)
        {
            AppendToken(expected, YamlTokenType.StartMapping, depth + 1, null);
            AppendToken(expected, YamlTokenType.PropertyName, depth + 1, "k");
            AppendToken(expected, YamlTokenType.StartSequence, depth + 2, null);
            if (anchor == 0)
                AppendToken(expected, YamlTokenType.Integer, depth + 2, "1");
            else
                AppendAnchored(expected, anchor - 1, depth + 2);

            AppendToken(expected, YamlTokenType.Integer, depth + 2, "2");
            AppendToken(expected, YamlTokenType.EndSequence, depth + 1, null);
            AppendToken(expected, YamlTokenType.PropertyName, depth + 1, "z");
            AppendToken(expected, YamlTokenType.Integer, depth + 1, "3");
            AppendToken(expected, YamlTokenType.EndMapping, depth, null);
        }

        static void AppendToken(StringBuilder transcript, YamlTokenType tokenType, int depth, string? value)
        {
            transcript.Append(tokenType).Append(' ').Append(depth);
            if (value is not null)
                transcript.Append(' ').Append(value);

            transcript.Append('\n');
        }
    }

    /// <summary>Verifies that a block mapping produces start, property-name/value, and end tokens in order.</summary>
    [TestMethod]
    public void Read_WhenBlockMapping_ShouldEmitTokensInOrder()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("a: 1\nb: hi\n"));
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                YamlTokenType.PropertyName => $"key:{reader.GetString()}",
                YamlTokenType.Integer => $"int:{reader.GetInt64()}",
                YamlTokenType.String => $"str:{reader.GetString()}",
                _ => reader.TokenType.ToString(),
            });
        }

        CollectionAssert.AreEqual(
            new[] { "StartMapping", "key:a", "int:1", "key:b", "str:hi", "EndMapping" },
            tokens);
    }

    /// <summary>Verifies that a nested sequence within a mapping emits correctly ordered structural tokens.</summary>
    [TestMethod]
    public void Read_WhenNestedSequence_ShouldEmitNestedTokens()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("items: [1, 2]\n"));
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                YamlTokenType.PropertyName => $"key:{reader.GetString()}",
                YamlTokenType.Integer => $"int:{reader.GetInt64()}",
                _ => reader.TokenType.ToString(),
            });
        }

        CollectionAssert.AreEqual(
            new[] { "StartMapping", "key:items", "StartSequence", "int:1", "int:2", "EndSequence", "EndMapping" },
            tokens);
    }

    /// <summary>Verifies that a scalar document root emits a single scalar token.</summary>
    [TestMethod]
    public void Read_WhenScalarRoot_ShouldEmitSingleToken()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("42"));

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(YamlTokenType.Integer, reader.TokenType);
        Assert.AreEqual(42L, reader.GetInt64());
        Assert.IsFalse(reader.Read());
    }

    /// <summary>
    /// Verifies that an alias referencing an anchored scalar is resolved transparently, so the token stream repeats the
    /// anchored value with no alias-specific token - pinning that alias resolution happens below the reader surface.
    /// </summary>
    [TestMethod]
    public void Read_WhenAliasReferencesAnchoredScalar_ShouldEmitResolvedValue()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("a: &x 5\nb: *x\n"));
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                YamlTokenType.PropertyName => $"key:{reader.GetString()}",
                YamlTokenType.Integer => $"int:{reader.GetInt64()}",
                _ => reader.TokenType.ToString(),
            });
        }

        CollectionAssert.AreEqual(
            new[] { "StartMapping", "key:a", "int:5", "key:b", "int:5", "EndMapping" },
            tokens);
    }

    /// <summary>
    /// Verifies that an alias referencing an anchored mapping re-emits the whole anchored subtree at the alias site, so
    /// a reader-driven binder observes the same structure the document object model resolves.
    /// </summary>
    [TestMethod]
    public void Read_WhenAliasReferencesAnchoredMapping_ShouldReEmitSubtree()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("base: &b {x: 1}\ncopy: *b\n"));
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                YamlTokenType.PropertyName => $"key:{reader.GetString()}",
                YamlTokenType.Integer => $"int:{reader.GetInt64()}",
                _ => reader.TokenType.ToString(),
            });
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "StartMapping",
                "key:base", "StartMapping", "key:x", "int:1", "EndMapping",
                "key:copy", "StartMapping", "key:x", "int:1", "EndMapping",
                "EndMapping",
            },
            tokens);
    }

    /// <summary>
    /// Verifies that a merge key (<c>&lt;&lt;</c>) is expanded before tokens are emitted, so the merged properties
    /// appear as ordinary property-name/value pairs alongside the mapping's explicit keys.
    /// </summary>
    [TestMethod]
    public void Read_WhenMergeKeyDefault_ShouldEmitExpandedProperties()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("base: &b\n  x: 1\nchild:\n  <<: *b\n  y: 2\n"));
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                YamlTokenType.PropertyName => $"key:{reader.GetString()}",
                YamlTokenType.Integer => $"int:{reader.GetInt64()}",
                _ => reader.TokenType.ToString(),
            });
        }

        Assert.IsTrue(tokens.Contains("key:y"), "explicit key should be present");
        Assert.IsTrue(tokens.Count(static t => t == "key:x") == 2, "merged key should appear in both mappings");
        Assert.IsFalse(tokens.Any(static t => t.Contains("<<", StringComparison.Ordinal)), "merge key must not surface as a token");
    }

    /// <summary>
    /// Verifies that the duplicate-key policy is applied before tokens are emitted: with
    /// <see cref="YamlDuplicateKeyBehavior.UseLast" /> a duplicated key surfaces once, carrying the last value.
    /// </summary>
    [TestMethod]
    public void Read_WhenDuplicateKeyWithUseLast_ShouldEmitLastValueOnce()
    {
        var options = new YamlReaderOptions { DuplicateKeyBehavior = YamlDuplicateKeyBehavior.UseLast };
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("a: 1\na: 2\n"), options);
        var tokens = new List<string>();

        while (reader.Read())
        {
            tokens.Add(reader.TokenType switch
            {
                YamlTokenType.PropertyName => $"key:{reader.GetString()}",
                YamlTokenType.Integer => $"int:{reader.GetInt64()}",
                _ => reader.TokenType.ToString(),
            });
        }

        CollectionAssert.AreEqual(
            new[] { "StartMapping", "key:a", "int:2", "EndMapping" },
            tokens);
    }

    /// <summary>
    /// Verifies that a colon followed by a line break, the end of the input or a space in a plain value, a value
    /// indicator that cannot continue the value, is rejected with <see cref="YamlFormatException" /> at the colon, on
    /// the value's first line and on a continuation line alike.
    /// </summary>
    /// <param name="yaml">A document whose plain value holds a value indicator.</param>
    /// <param name="line">The line of the colon.</param>
    /// <param name="column">The column of the colon.</param>
    /// <param name="offset">The byte offset of the colon.</param>
    [TestMethod]
    [DataRow("a: b:\n", 1, 5, 4, DisplayName = "a colon before a line feed")]
    [DataRow("a: b:", 1, 5, 4, DisplayName = "a colon at the end of the input")]
    [DataRow("a: b:\r\n", 1, 5, 4, DisplayName = "a colon before a carriage return and line feed")]
    [DataRow("a: b: \n", 1, 5, 4, DisplayName = "a colon before a space")]
    [DataRow("a: b: c\n", 1, 5, 4, DisplayName = "a colon before a space and more text")]
    [DataRow("a: b\n  c:\n", 2, 4, 8, DisplayName = "a colon that ends a continuation line")]
    public void Read_WhenAPlainValueHoldsAValueIndicator_ShouldThrowYamlFormatExceptionAtTheIndicator(string yaml, int line, int column, int offset)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(yaml);

        var ex = Assert.ThrowsExactly<YamlFormatException>(() =>
        {
            var reader = new Utf8YamlReader(bytes);
            while (reader.Read())
            {
                // Drain the document; construction or any Read may surface the rejection.
            }
        });

        Assert.AreEqual(line, ex.LineNumber, "LineNumber");
        Assert.AreEqual(column, ex.ColumnNumber, "ColumnNumber");
        Assert.AreEqual(offset, ex.Offset, "Offset");
    }
}
