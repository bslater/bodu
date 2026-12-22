// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DocumentKind.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Names the documents the benchmarks read and write.
/// </summary>
public enum DocumentKind
{
    /// <summary>A <see cref="ServiceCatalog" /> of two services, about the size of an application's settings file.</summary>
    Small,

    /// <summary>A <see cref="ServiceCatalog" /> of one hundred services.</summary>
    Medium,

    /// <summary>A <see cref="ServiceCatalog" /> of two thousand services.</summary>
    Large,

    /// <summary>A package manager's lock file: three hundred packages with checksums and multi-line dependency arrays.</summary>
    LockFile,
}
