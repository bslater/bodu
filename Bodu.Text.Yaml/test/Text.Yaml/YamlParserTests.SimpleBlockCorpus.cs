// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.SimpleBlockCorpus.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Yaml;

/// <summary>
/// Holds the reading of documents in the simple block form to the general parse over corpora: documents generated in,
/// near and outside the form, soups of lines near it, and the yaml-test-suite's inputs.
/// </summary>
public partial class YamlParserTests
{
    /// <summary>
    /// Verifies that every generated document the one-pass reading reads, under every option set, is read into the
    /// rows of the general parse, and that the generator reaches the form often enough for the comparison to mean
    /// something.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseSimpleBlockDocument_WhenGeneratedDocumentsAreRead_ShouldReadTheRowsOfTheGeneralParse()
    {
        int read = 0;
        const int Documents = 4000;
        for (int seed = 0; seed < Documents; seed++)
        {
            string document = SimpleBlockDocumentGenerator.Document(new Random(seed));
            read += AssertReadsAsGeneralParseUnderEveryOption(document, string.Create(CultureInfo.InvariantCulture, $"seed {seed}:\n{document}"));
        }

        Console.WriteLine($"{read} of {Documents * CrossCheckOptions.Length} readings were in one pass.");
        Assert.IsTrue(read > Documents, $"Only {read} readings were in one pass.");
    }

    /// <summary>
    /// Verifies that every generated document that holds no carriage return, once each of its line feeds, or every
    /// other one, follows a carriage return, is read into the rows of the general parse under every option set, and in
    /// one pass under every option set that reads the document with line feeds alone in one pass.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseSimpleBlockDocument_WhenGeneratedDocumentsEndTheirLinesInCarriageReturns_ShouldReadTheRowsOfTheGeneralParse()
    {
        int read = 0;
        int readWithLineFeeds = 0;
        const int Documents = 2000;
        for (int seed = 0; seed < Documents; seed++)
        {
            string document = SimpleBlockDocumentGenerator.Document(new Random(seed));
            if (document.Contains('\r', StringComparison.Ordinal))
                continue;

            for (int every = 1; every <= 2; every++)
            {
                string crlf = SimpleBlockDocumentGenerator.WithCarriageReturns(document, every);
                for (int i = 0; i < CrossCheckOptions.Length; i++)
                {
                    string label = string.Create(CultureInfo.InvariantCulture, $"seed {seed}, every {every} [options {i}]:\n{document}");
                    bool lineFeeds = AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(document), CrossCheckOptions[i], label);
                    bool carriageReturns = AssertReadsAsGeneralParse(Encoding.UTF8.GetBytes(crlf), CrossCheckOptions[i], label);
                    Assert.IsTrue(carriageReturns || !lineFeeds, $"{label}: declined once its lines end in carriage returns.");
                    read += carriageReturns ? 1 : 0;
                    readWithLineFeeds += lineFeeds ? 1 : 0;
                }
            }
        }

        Console.WriteLine($"{read} readings with carriage returns were in one pass, {readWithLineFeeds} with line feeds alone.");
        Assert.IsTrue(read > Documents, $"Only {read} readings were in one pass.");
    }

    /// <summary>
    /// Verifies that every soup of lines near the simple block form that the one-pass reading reads, under every option
    /// set, is read into the rows of the general parse.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseSimpleBlockDocument_WhenLineSoupsAreRead_ShouldReadTheRowsOfTheGeneralParse()
    {
        int read = 0;
        const int Soups = 30000;
        for (int seed = 0; seed < Soups; seed++)
        {
            string document = SimpleBlockDocumentGenerator.Soup(new Random(seed));
            read += AssertReadsAsGeneralParseUnderEveryOption(document, string.Create(CultureInfo.InvariantCulture, $"soup {seed}:\n{document}"));
        }

        Console.WriteLine($"{read} of {Soups * CrossCheckOptions.Length} readings were in one pass.");
        Assert.IsTrue(read > Soups / 10, $"Only {read} readings were in one pass.");
    }

    /// <summary>
    /// Verifies that every input of the yaml-test-suite that the one-pass reading reads, under every option set, is
    /// read into the rows of the general parse.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseSimpleBlockDocument_WhenTheConformanceSuiteIsRead_ShouldReadTheRowsOfTheGeneralParse()
    {
        if (!YamlTestCorpusReader.IsAvailable)
            Assert.Inconclusive("The yaml-test-suite submodule is not initialized.");

        int read = 0;
        int inputs = 0;
        foreach (string path in Directory.EnumerateFiles(YamlTestCorpusReader.CorpusRoot, "in.yaml", SearchOption.AllDirectories))
        {
            inputs++;
            read += AssertReadsAsGeneralParseUnderEveryOption(File.ReadAllBytes(path), path);
        }

        Console.WriteLine($"{read} of {inputs * CrossCheckOptions.Length} readings were in one pass.");
        Assert.IsTrue(read > 0, "No input of the suite was read in one pass.");
    }
}
