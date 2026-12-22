// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Program.cs" company="Bodu Pty. Ltd.">
//     Copyright (c) Bodu Pty. Ltd.. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using BenchmarkDotNet.Running;

namespace Bodu.Text.Toml.Benchmarks;

/// <summary>
/// Entry point for the TOML library comparison.
/// </summary>
/// <remarks>
/// <c>conformance &lt;corpus&gt; [--failures]</c> runs the toml-test corpus against every library,
/// <c>features</c> asks each one the questions in <see cref="FeatureReport" />, and any other arguments go to the
/// BenchmarkDotNet switcher.
/// </remarks>
internal sealed class Program
{
    /// <summary>
    /// Runs the report or the benchmarks that the arguments select.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    private static void Main(string[] args)
    {
        if (args is ["conformance", string corpus, ..])
            ConformanceReport.Run(corpus, args.Contains("--failures"));
        else if (args is ["features"])
            FeatureReport.Run();
        else if (args is ["nested", string library, string depth])
            FeatureReport.ReadNested(library, int.Parse(depth, CultureInfo.InvariantCulture));
        else if (args is ["type", string mapper, string index])
            FeatureReport.ProbeType(mapper, int.Parse(index, CultureInfo.InvariantCulture));
        else
            BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}
