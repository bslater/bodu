// ---------------------------------------------------------------------------------------------------------------
// <copyright file="OptimizedCode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;

namespace Bodu.Test.Diagnostics;

/// <summary>
/// Determines whether an assembly was compiled with optimizations, and reports a test that holds only for optimized
/// code inconclusive when it was not.
/// </summary>
/// <remarks>
/// <para>
/// A Debug build compiles without optimizations, and its IL can defeat code generation that a Release build relies on.
/// A test that a generic member allocates nothing is the instance: an optimized build compiles
/// <c>if (value is null)</c> to a box and a branch, which the JIT removes for a value type even before it optimizes the
/// method, whereas a Debug build stores the comparison in a local first, so the value is boxed on every call.
/// </para>
/// <para>
/// Pass the assembly whose code the test measures, usually the library under test. A test run builds the library and
/// its test assembly the same way, so either answers for both.
/// </para>
/// </remarks>
public static class OptimizedCode
{
    /// <summary>
    /// Determines whether an assembly was compiled with optimizations.
    /// </summary>
    /// <param name="assembly">The assembly to inspect.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="assembly" /> carries no <see cref="DebuggableAttribute" /> that
    /// disables the JIT optimizer; otherwise, <see langword="false" />.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="assembly" /> is <see langword="null" />.</exception>
    public static bool IsOptimized(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return assembly.GetCustomAttribute<DebuggableAttribute>() is not { IsJITOptimizerDisabled: true };
    }

    /// <summary>
    /// Reports the calling test inconclusive when an assembly was compiled without optimizations.
    /// </summary>
    /// <param name="assembly">The assembly whose optimized code the calling test depends on.</param>
    /// <exception cref="ArgumentNullException"><paramref name="assembly" /> is <see langword="null" />.</exception>
    /// <exception cref="AssertInconclusiveException">
    /// <paramref name="assembly" /> was compiled without optimizations.
    /// </exception>
    public static void Require(Assembly assembly)
    {
        if (!IsOptimized(assembly))
        {
            Assert.Inconclusive(
                $"{assembly.GetName().Name} was compiled without optimizations, as a Debug build is, and this test holds only for the code of an optimized build.");
        }
    }
}
