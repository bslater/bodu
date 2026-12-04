// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecsTests.Get.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatScalarCodecsTests
{
    /// <summary>
    /// Verifies that the codec of each scalar type is made once and shared by every member of the type.
    /// </summary>
    [TestMethod]
    public void Get_WhenCalledTwiceForOneType_ShouldReturnTheSameCodec()
    {
        List<string> failures = CheckEveryType(nameof(CheckSameCodec));

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that concurrent first requests for the codec of one type all receive one codec.
    /// </summary>
    [TestMethod]
    public void Get_WhenCalledConcurrently_ShouldReturnOneCodec()
    {
        var codecs = new FlatScalarCodec<SampleWide?>[16];

        Parallel.For(0, codecs.Length, i => codecs[i] = GetCodec<SampleWide?>());

        Assert.IsTrue(codecs.All(codec => ReferenceEquals(codec, codecs[0])));
    }

    /// <summary>
    /// Checks that two requests for the codec of a type return the same codec.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>A description of the failure, if the codecs differ.</returns>
    private static List<string> CheckSameCodec<T>() =>
        ReferenceEquals(GetCodec<T>(), GetCodec<T>()) ? [] : [$"{typeof(T)}: two codecs"];
}
