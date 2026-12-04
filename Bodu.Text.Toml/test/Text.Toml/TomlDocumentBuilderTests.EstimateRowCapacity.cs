// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.EstimateRowCapacity.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentBuilder.EstimateRowCapacity" />, the row capacity a build reserves from the length of
/// the source, on either side of its floor and its ceiling, and that a dense document's store is reserved whole.
/// </summary>
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// Verifies that the estimate allows one row per twelve bytes, no fewer than sixteen rows and no more than 2^17.
    /// </summary>
    /// <param name="sourceLength">The length of the source.</param>
    /// <param name="expected">The expected estimate.</param>
    [TestMethod]
    [DataRow(0, 16, DisplayName = "empty")]
    [DataRow(191, 16, DisplayName = "below the floor")]
    [DataRow(192, 16, DisplayName = "at the floor")]
    [DataRow(203, 16, DisplayName = "just above the floor")]
    [DataRow(204, 17, DisplayName = "one row above the floor")]
    [DataRow(12_000, 1_000, DisplayName = "twelve thousand bytes")]
    [DataRow(1_572_863, 131_071, DisplayName = "just below the ceiling")]
    [DataRow(1_572_864, 131_072, DisplayName = "at the ceiling")]
    [DataRow(100_000_000, 131_072, DisplayName = "far above the ceiling")]
    [DataRow(int.MaxValue, 131_072, DisplayName = "largest length")]
    public void EstimateRowCapacity_WhenSourceIsEitherSideOfALimit_ShouldAllowOneRowPerTwelveBytes(int sourceLength, int expected)
    {
        Assert.AreEqual(expected, TomlDocumentBuilder.EstimateRowCapacity(sourceLength));
    }

    /// <summary>
    /// Verifies that a dense document of tables of short values, as a serializer writes, gets a store the estimate
    /// reserved whole: the build's rows fit the capacity rented for the estimate.
    /// </summary>
    [TestMethod]
    public void Build_WhenDocumentIsDense_ShouldFitTheEstimatedStore()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 2_000; i++)
        {
            toml.Append("[[Products]]\nSku = \"SKU-").Append(i.ToString("D6", System.Globalization.CultureInfo.InvariantCulture))
                .Append("\"\nName = \"Product number ").Append(i).Append("\"\nQuantity = 399\nPriceCents = 89600\nState = \"Draft\"\n")
                .Append("Labels = [\"new\", \"eco\"]\nSizes = [16, 47, 17]\n\n[Products.Attributes]\ncolor = \"blue\"\n")
                .Append("material = \"cotton\"\n\n[Products.Size]\nWidth = 94\nHeight = 80\nDepth = 52\n\n");
        }

        byte[] source = Encoding.UTF8.GetBytes(toml.ToString());
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build(source, decodeKeys: false, recordKeyOffsets: false);

        Assert.IsLessThanOrEqualTo(TomlDocumentBuilder.EstimateRowCapacity(source.Length), builder.RowCount);
        builder.Release();
    }
}
