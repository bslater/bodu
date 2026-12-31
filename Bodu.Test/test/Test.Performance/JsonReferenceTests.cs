// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonReferenceTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace Bodu.Test.Performance;

/// <summary>
/// Verifies <see cref="JsonReference{T}" />, whose operations a text format's own are timed against.
/// </summary>
[TestClass]
public sealed class JsonReferenceTests
{
    /// <summary>
    /// Verifies that the reference holds the model as JSON, that it reads back whole, and that each writing operation
    /// writes exactly those bytes.
    /// </summary>
    [TestMethod]
    public void Operations_WhenRun_ShouldReadAndWriteTheModel()
    {
        PerformanceCatalog catalog = PerformanceCatalog.Create(3);
        using var reference = new JsonReference<PerformanceCatalog>(catalog);
        string json = Encoding.UTF8.GetString(reference.Utf8Json);

        PerformanceCatalog read = JsonSerializer.Deserialize<PerformanceCatalog>(json)!;
        Assert.AreEqual(json, JsonSerializer.Serialize(read));
        Assert.HasCount(3, read.Services);
        Assert.HasCount(PerformanceCatalog.EndpointsPerService, read.Services[2].Endpoints);

        foreach (Action parse in (Action[])[reference.ReadTokens, reference.ParseDocument, reference.ParseNode, reference.Deserialize])
            parse();

        foreach (Action write in (Action[])[reference.WriteDocument, reference.WriteNode, reference.Serialize])
        {
            write();
            Assert.AreEqual(json, Encoding.UTF8.GetString(reference.Written));
        }
    }

    /// <summary>
    /// Verifies that the catalog is the same whenever it is created, and that its size follows the number of services.
    /// </summary>
    [TestMethod]
    public void Create_WhenCalledTwice_ShouldCreateTheSameCatalog()
    {
        string first = JsonSerializer.Serialize(PerformanceCatalog.Create(10));

        Assert.AreEqual(first, JsonSerializer.Serialize(PerformanceCatalog.Create(10)));
        Assert.HasCount(0, PerformanceCatalog.Create(0).Services);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = PerformanceCatalog.Create(-1);
        });
    }
}
