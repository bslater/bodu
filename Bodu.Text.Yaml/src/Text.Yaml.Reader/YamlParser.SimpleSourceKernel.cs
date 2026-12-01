// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleSourceKernel.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// Identifies an implementation of the prescan that decides from a document's bytes whether it may be in the simple
    /// block form. Every kind decides every source alike.
    /// </summary>
    internal enum SimpleSourceKernel
    {
        /// <summary>
        /// Classifies the bytes one at a time, through a table of every byte value.
        /// </summary>
        Scalar,

        /// <summary>
        /// Compares sixteen bytes at a time with the rejected ranges, over the portable 128-bit vector operations: the
        /// kernel the prescan runs where none of the x64 kernels can.
        /// </summary>
        Vector128,

        /// <summary>
        /// Classifies sixteen bytes at a time by two table lookups, over SSSE3's byte shuffle.
        /// </summary>
        Ssse3,

        /// <summary>
        /// Classifies thirty-two bytes at a time by two table lookups, over AVX2's byte shuffle.
        /// </summary>
        Avx2,

        /// <summary>
        /// Classifies sixty-four bytes at a time by two table lookups, over AVX-512BW's byte shuffle, where the runtime
        /// accelerates 512-bit vectors.
        /// </summary>
        Avx512,
    }
}
