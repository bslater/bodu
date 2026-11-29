// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReaderTests.Nesting.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Bencode.Reader;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies how <see cref="Utf8BencodeReader" /> tracks open containers at every depth up to the hard ceiling: the
/// type and depth of every token of lists, dictionaries and both nested alternately, a container that goes on after
/// one nested in it closes included, and where and how it rejects the container that would nest past the configured
/// maximum depth.
/// </summary>
public partial class Utf8BencodeReaderTests
{
    /// <summary>
    /// Verifies that each token of containers nested to every depth up to <see cref="BencodeLimits.AbsoluteMaxDepth" />
    /// has the type its byte gives it and leaves <see cref="Utf8BencodeReader.CurrentDepth" /> at the number of
    /// containers open once it is read, so that a container closing hands the reader back the state of the container
    /// around it.
    /// </summary>
    /// <param name="shape">
    /// The containers to nest: <c>list</c>, <c>dictionary</c>, <c>alternating</c> (lists outermost), or
    /// <c>alternating dictionary</c> (dictionaries outermost).
    /// </param>
    /// <param name="twin">
    /// Whether the outermost container holds two chains of the rest, so that it goes on after the first closes.
    /// </param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("list", false)]
    [DataRow("dictionary", false)]
    [DataRow("alternating", false)]
    [DataRow("alternating dictionary", false)]
    [DataRow("list", true)]
    [DataRow("dictionary", true)]
    [DataRow("alternating", true)]
    [DataRow("alternating dictionary", true)]
    public void Read_WhenContainersNestToAnyDepth_ShouldReportTheTypeAndDepthOfEveryToken(string shape, bool twin)
    {
        for (int depth = 1; depth <= BencodeLimits.AbsoluteMaxDepth; depth++)
        {
            byte[] data = NestedDocument(shape, depth, twin, out List<string> expected, out _);
            var reader = new Utf8BencodeReader(data);
            var actual = new List<string>();
            while (reader.Read())
                actual.Add(string.Create(CultureInfo.InvariantCulture, $"{reader.TokenType}:{reader.CurrentDepth}"));

            Assert.AreEqual(string.Join(",", expected), string.Join(",", actual), string.Create(CultureInfo.InvariantCulture, $"{shape} nested {depth} deep, twin {twin}"));
        }
    }

    /// <summary>
    /// Verifies that the container that would nest one level past the configured maximum depth is rejected at its
    /// opening byte with the nesting error naming the maximum, for every maximum up to and past the hard ceiling.
    /// </summary>
    /// <param name="shape">
    /// The containers to nest: <c>list</c>, <c>dictionary</c>, <c>alternating</c> (lists outermost), or
    /// <c>alternating dictionary</c> (dictionaries outermost).
    /// </param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow("list")]
    [DataRow("dictionary")]
    [DataRow("alternating")]
    [DataRow("alternating dictionary")]
    public void Read_WhenContainersNestPastTheMaximumDepth_ShouldThrowBencodeFormatException(string shape)
    {
        foreach (int maxDepth in Enumerable.Range(1, BencodeLimits.AbsoluteMaxDepth).Append(1000))
        {
            int effective = Math.Min(maxDepth, BencodeLimits.AbsoluteMaxDepth);
            byte[] data = NestedDocument(shape, effective + 1, twin: false, out _, out List<int> openers);
            string label = string.Create(CultureInfo.InvariantCulture, $"{shape}, maximum depth {maxDepth}");

            BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                () =>
                {
                    var reader = new Utf8BencodeReader(data, new BencodeReaderOptions { MaxDepth = maxDepth });
                    while (reader.Read())
                    {
                        // Read to the container that nests too deep.
                    }
                },
                label);

            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeNestingTooDeep, effective), ex.Message, label);
            Assert.AreEqual(openers[effective], ex.Offset, label);
        }
    }

    /// <summary>
    /// Builds containers nested to a depth around an empty byte string, each dictionary keying its value by <c>k</c>,
    /// or holding two chains keyed by <c>a</c> and <c>b</c> when it is the outermost container of a twin document.
    /// </summary>
    /// <param name="shape">
    /// The containers to nest: <c>list</c>, <c>dictionary</c>, <c>alternating</c> (lists outermost), or
    /// <c>alternating dictionary</c> (dictionaries outermost).
    /// </param>
    /// <param name="depth">The number of containers each chain of the document nests.</param>
    /// <param name="twin">Whether the outermost container holds two chains of the containers inside it.</param>
    /// <param name="tokens">When the method returns, each token's type and depth as <c>Type:depth</c>, in document order.</param>
    /// <param name="openers">When the method returns, the byte offset of the first chain's opening bytes, outermost first.</param>
    /// <returns>The document's bytes.</returns>
    private static byte[] NestedDocument(string shape, int depth, bool twin, out List<string> tokens, out List<int> openers)
    {
        var document = new StringBuilder();
        tokens = [];
        openers = [];
        if (twin && depth > 1)
        {
            bool dictionary = IsDictionaryLevel(shape, 0);
            openers.Add(0);
            document.Append(dictionary ? "d1:a" : "l");
            tokens.Add(dictionary ? "StartDictionary:1" : "StartList:1");
            if (dictionary)
                tokens.Add("PropertyName:1");

            AppendChain(document, tokens, openers, shape, 1, depth);
            if (dictionary)
            {
                document.Append("1:b");
                tokens.Add("PropertyName:1");
            }

            AppendChain(document, tokens, [], shape, 1, depth);
            document.Append('e');
            tokens.Add(dictionary ? "EndDictionary:0" : "EndList:0");
        }
        else
        {
            AppendChain(document, tokens, openers, shape, 0, depth);
        }

        return Encoding.ASCII.GetBytes(document.ToString());
    }

    /// <summary>
    /// Appends the containers from one level to a depth, nested one in the next around an empty byte string, with the
    /// tokens they produce.
    /// </summary>
    /// <param name="document">The document text being built.</param>
    /// <param name="tokens">The expected tokens, each as <c>Type:depth</c>.</param>
    /// <param name="openers">The byte offsets of the containers' opening bytes.</param>
    /// <param name="shape">The containers to nest.</param>
    /// <param name="level">The level of the outermost container appended, zero for the document root.</param>
    /// <param name="depth">The depth at which the empty byte string stands.</param>
    private static void AppendChain(StringBuilder document, List<string> tokens, List<int> openers, string shape, int level, int depth)
    {
        for (int open = level; open < depth; open++)
        {
            bool dictionary = IsDictionaryLevel(shape, open);
            openers.Add(document.Length);
            document.Append(dictionary ? "d1:k" : "l");
            tokens.Add(string.Create(CultureInfo.InvariantCulture, $"{(dictionary ? "StartDictionary" : "StartList")}:{open + 1}"));
            if (dictionary)
                tokens.Add(string.Create(CultureInfo.InvariantCulture, $"PropertyName:{open + 1}"));
        }

        document.Append("0:");
        tokens.Add(string.Create(CultureInfo.InvariantCulture, $"ByteString:{depth}"));
        for (int close = depth - 1; close >= level; close--)
        {
            document.Append('e');
            tokens.Add(string.Create(CultureInfo.InvariantCulture, $"{(IsDictionaryLevel(shape, close) ? "EndDictionary" : "EndList")}:{close}"));
        }
    }

    /// <summary>
    /// Determines whether the container at a level of a nesting shape is a dictionary.
    /// </summary>
    /// <param name="shape">The containers to nest.</param>
    /// <param name="level">The container's level, zero for the outermost.</param>
    /// <returns><see langword="true" /> for a dictionary; <see langword="false" /> for a list.</returns>
    private static bool IsDictionaryLevel(string shape, int level) => shape switch
    {
        "dictionary" => true,
        "alternating" => level % 2 == 1,
        "alternating dictionary" => level % 2 == 0,
        _ => false,
    };
}
