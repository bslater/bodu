// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeDocumentTests.Disposal.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Bencode.Document;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that every <see cref="BencodeElement" /> accessor throws <see cref="ObjectDisposedException" /> once the
/// owning <see cref="BencodeDocument" /> has been disposed, including access through an enumerator that was created
/// before disposal.
/// </summary>
public partial class BencodeDocumentTests
{
    /// <summary>
    /// Verifies that <see cref="BencodeElement.GetInt64" /> throws <see cref="ObjectDisposedException" /> after the
    /// owning document is disposed.
    /// </summary>
    [TestMethod]
    public void GetInt64_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("i1e"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.GetInt64();
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.GetString" /> throws <see cref="ObjectDisposedException" /> after the
    /// owning document is disposed.
    /// </summary>
    [TestMethod]
    public void GetString_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("4:spam"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.GetString();
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.GetBytes" /> throws <see cref="ObjectDisposedException" /> after the
    /// owning document is disposed.
    /// </summary>
    [TestMethod]
    public void GetBytes_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("4:spam"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.GetBytes();
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.GetArrayLength" /> throws <see cref="ObjectDisposedException" /> after
    /// the owning document is disposed.
    /// </summary>
    [TestMethod]
    public void GetArrayLength_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("le"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.GetArrayLength();
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.EnumerateArray" /> throws <see cref="ObjectDisposedException" /> after
    /// the owning document is disposed.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("le"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.EnumerateArray();
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.EnumerateObject" /> throws <see cref="ObjectDisposedException" />
    /// after the owning document is disposed.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("de"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.EnumerateObject();
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.GetProperty(string)" /> throws
    /// <see cref="ObjectDisposedException" /> after the owning document is disposed.
    /// </summary>
    [TestMethod]
    public void GetProperty_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("d1:ai1ee"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.GetProperty("a");
        });
    }

    /// <summary>
    /// Verifies that <see cref="BencodeElement.TryGetProperty(string, out BencodeElement)" /> throws
    /// <see cref="ObjectDisposedException" /> after the owning document is disposed.
    /// </summary>
    [TestMethod]
    public void TryGetProperty_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("d1:ai1ee"));
        BencodeElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.TryGetProperty("a", out _);
        });
    }

    /// <summary>
    /// Verifies that the element an array enumerator stood on when its document was disposed throws
    /// <see cref="ObjectDisposedException" /> when its value is accessed afterwards.
    /// </summary>
    [TestMethod]
    public void Current_WhenDocumentDisposedAfterEnumeratorCreated_ShouldThrowOnElementAccess()
    {
        var document = BencodeDocument.Parse(Bytes("li1ee"));
        BencodeElement.ArrayEnumerator enumerator = document.RootElement.EnumerateArray();
        Assert.IsTrue(enumerator.MoveNext());
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = enumerator.Current.ValueKind;
        });
    }

    /// <summary>
    /// Verifies that an array enumerator created before the document is disposed throws
    /// <see cref="ObjectDisposedException" /> when it moves on afterwards, from its start and from an element.
    /// </summary>
    /// <param name="moves">The number of elements the enumerator has passed when the document is disposed.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void MoveNext_WhenDocumentDisposedAfterArrayEnumeratorCreated_ShouldThrowObjectDisposedException(int moves)
    {
        var document = BencodeDocument.Parse(Bytes("li1eli2eei3ee"));
        BencodeElement.ArrayEnumerator enumerator = document.RootElement.EnumerateArray();
        for (int i = 0; i < moves; i++)
            Assert.IsTrue(enumerator.MoveNext());

        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = enumerator.MoveNext();
        });
    }

    /// <summary>
    /// Verifies that an object enumerator created before the document is disposed throws
    /// <see cref="ObjectDisposedException" /> when it moves on afterwards, from its start and from a property.
    /// </summary>
    /// <param name="moves">The number of properties the enumerator has passed when the document is disposed.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void MoveNext_WhenDocumentDisposedAfterObjectEnumeratorCreated_ShouldThrowObjectDisposedException(int moves)
    {
        var document = BencodeDocument.Parse(Bytes("d1:ai1e1:bli2ee1:ci3ee"));
        BencodeElement.ObjectEnumerator enumerator = document.RootElement.EnumerateObject();
        for (int i = 0; i < moves; i++)
            Assert.IsTrue(enumerator.MoveNext());

        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = enumerator.MoveNext();
        });
    }

    /// <summary>
    /// Verifies that disposing a document more than once, from several threads at the same time, returns its buffers once,
    /// so that the documents parsed afterwards, which take those buffers, do not share them.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenCalledFromSeveralThreads_ShouldLeaveLaterDocumentsTheirOwnRows()
    {
        for (int round = 0; round < 200; round++)
        {
            var document = BencodeDocument.Parse(Bytes("li1ei2ei3ee"));
            _ = Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = 4 }, _ => document.Dispose());
            document.Dispose();

            BencodeDocument[] later = Enumerable.Range(0, 6).Select(i => BencodeDocument.Parse(Bytes($"li{i}eli{i}eee"))).ToArray();

            for (int i = 0; i < later.Length; i++)
            {
                Assert.AreEqual(i, later[i].RootElement[0].GetInt64(), $"The first element of document {i} in round {round}.");
                Assert.AreEqual(i, later[i].RootElement[1][0].GetInt64(), $"The nested element of document {i} in round {round}.");
                later[i].Dispose();
            }
        }
    }

    /// <summary>
    /// Verifies that the elements of a disposed document go on throwing <see cref="ObjectDisposedException" /> once a
    /// document parsed afterwards has taken its buffers, rather than reading the later document.
    /// </summary>
    [TestMethod]
    public void GetArrayLength_WhenALaterDocumentTookTheBuffers_ShouldThrowObjectDisposedException()
    {
        var document = BencodeDocument.Parse(Bytes("li1ei2ee"));
        BencodeElement element = document.RootElement;
        document.Dispose();
        using var later = BencodeDocument.Parse(Bytes("li1ei2ei3ee"));

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = element.GetArrayLength();
        });
        Assert.AreEqual(3, later.RootElement.GetArrayLength());
    }

    /// <summary>
    /// Verifies that a document that is refused leaves the documents parsed before and after it their own rows.
    /// </summary>
    [TestMethod]
    public void Parse_WhenAnotherParseFails_ShouldLeaveEachDocumentItsOwnRows()
    {
        using var before = BencodeDocument.Parse(Bytes("li1ei2ee"));
        for (int i = 0; i < 20; i++)
        {
            _ = Assert.ThrowsExactly<BencodeFormatException>(() =>
            {
                _ = BencodeDocument.Parse(Bytes("li9ei9ei9ei9e"));
            });
        }

        using var after = BencodeDocument.Parse(Bytes("li3ei4ei5ee"));

        Assert.AreEqual("1,2", string.Join(',', before.RootElement.EnumerateArray().Select(element => element.GetInt64())));
        Assert.AreEqual("3,4,5", string.Join(',', after.RootElement.EnumerateArray().Select(element => element.GetInt64())));
    }
}
