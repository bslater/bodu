// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IsoCurrencyCodesTests.Resolve.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Financial.Currencies;

namespace Bodu.Financial.Serialization.Json;

public partial class IsoCurrencyCodesTests
{
    /// <summary>
    /// Verifies that every text of three upper-case ASCII letters resolves to the currency
    /// <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" /> resolves it to, or to
    /// <see cref="CurrencyCode.None" /> when that method resolves none, and comes back as the same text.
    /// </summary>
    [TestMethod]
    public void Resolve_WhenTextIsAnyThreeUpperCaseLetters_ShouldMatchCurrencyInfo()
    {
        Span<char> text = stackalloc char[3];
        for (char a = 'A'; a <= 'Z'; a++)
        {
            for (char b = 'A'; b <= 'Z'; b++)
            {
                for (char c = 'A'; c <= 'Z'; c++)
                {
                    text[0] = a;
                    text[1] = b;
                    text[2] = c;
                    string expectedText = new(text);
                    CurrencyCode expected = CurrencyInfo.TryGetCurrencyCode(expectedText, out CurrencyCode resolved) ? resolved : CurrencyCode.None;

                    string actualText = IsoCurrencyCodes.Resolve(text, out CurrencyCode actual);

                    Assert.AreEqual(expected, actual, expectedText);
                    Assert.AreEqual(expectedText, actualText);
                }
            }
        }
    }

    /// <summary>
    /// Verifies that text that is not a currency's ISO code resolves to <see cref="CurrencyCode.None" />, as
    /// <see cref="CurrencyInfo.TryGetCurrencyCode(string, out CurrencyCode)" /> rejects it, and comes back unchanged.
    /// </summary>
    /// <param name="text">The text to resolve.</param>
    [TestMethod]
    [DataRow("")]
    [DataRow("usd")]
    [DataRow("Usd")]
    [DataRow("US")]
    [DataRow("USDX")]
    [DataRow(" USD")]
    [DataRow("840")]
    [DataRow("UſD")]
    [DataRow("ＵSD")]
    [DataRow("None")]
    [DataRow("USD, EUR")]
    public void Resolve_WhenTextIsNotAnIsoCode_ShouldReturnNoneAndTheText(string text)
    {
        string actualText = IsoCurrencyCodes.Resolve(text, out CurrencyCode actual);

        Assert.IsFalse(CurrencyInfo.TryGetCurrencyCode(text, out _));
        Assert.AreEqual(CurrencyCode.None, actual);
        Assert.AreEqual(text, actualText);
    }

    /// <summary>
    /// Verifies that the text of a code that names a currency is returned as one cached string, so that resolving a
    /// code does not allocate.
    /// </summary>
    [TestMethod]
    public void Resolve_WhenTextNamesACurrency_ShouldReturnTheSameStringEachTime()
    {
        string first = IsoCurrencyCodes.Resolve("USD".AsSpan(), out CurrencyCode code);
        string second = IsoCurrencyCodes.Resolve("USD".ToCharArray(), out _);

        Assert.AreEqual(CurrencyCode.USD, code);
        Assert.AreSame(first, second);
    }
}
