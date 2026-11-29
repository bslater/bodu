// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IsoCurrencyCodesTests.GetName.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Financial.Currencies;

namespace Bodu.Financial.Serialization.Json;

public partial class IsoCurrencyCodesTests
{
    /// <summary>
    /// Verifies that every <see cref="CurrencyCode" /> member, and a value that is not one, is named as
    /// <see cref="Enum.ToString()" /> names it.
    /// </summary>
    [TestMethod]
    public void GetName_WhenCodeIsAnyValue_ShouldMatchToString()
    {
        foreach (CurrencyCode code in Enum.GetValues<CurrencyCode>().Append((CurrencyCode)1234).Append((CurrencyCode)(-1)))
            Assert.AreEqual(code.ToString(), IsoCurrencyCodes.GetName(code));
    }

    /// <summary>
    /// Verifies that <see cref="CurrencyCode.None" /> is written as the empty string and every other value as its name.
    /// </summary>
    [TestMethod]
    public void GetIsoCodeOrEmpty_WhenCodeIsNoneOrAMember_ShouldMatchTheWrittenCode()
    {
        Assert.AreEqual(string.Empty, IsoCurrencyCodes.GetIsoCodeOrEmpty(CurrencyCode.None));
        Assert.AreEqual("USD", IsoCurrencyCodes.GetIsoCodeOrEmpty(CurrencyCode.USD));
        Assert.AreEqual("1234", IsoCurrencyCodes.GetIsoCodeOrEmpty((CurrencyCode)1234));
    }
}
