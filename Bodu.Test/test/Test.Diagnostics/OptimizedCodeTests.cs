// ---------------------------------------------------------------------------------------------------------------
// <copyright file="OptimizedCodeTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;

namespace Bodu.Test.Diagnostics;

/// <summary>
/// Verifies <see cref="OptimizedCode" />: that it tells an assembly compiled with optimizations from one compiled
/// without them, and reports a test inconclusive only for the latter.
/// </summary>
[TestClass]
public sealed class OptimizedCodeTests
{
    /// <summary>
    /// Verifies that the runtime library, which is always compiled with optimizations, is reported as optimized.
    /// </summary>
    [TestMethod]
    public void IsOptimized_WhenAssemblyIsTheRuntimeLibrary_ShouldReturnTrue()
    {
        Assert.IsTrue(OptimizedCode.IsOptimized(typeof(object).Assembly));
    }

    /// <summary>
    /// Verifies that an assembly whose <see cref="DebuggableAttribute" /> disables the JIT optimizer, as a Debug build's
    /// does, is reported as not optimized.
    /// </summary>
    [TestMethod]
    public void IsOptimized_WhenAssemblyDisablesTheJitOptimizer_ShouldReturnFalse()
    {
        Assert.IsFalse(OptimizedCode.IsOptimized(DefineAssembly(DebuggableAttribute.DebuggingModes.DisableOptimizations)));
    }

    /// <summary>
    /// Verifies that an assembly whose <see cref="DebuggableAttribute" /> leaves the JIT optimizer enabled, as a Release
    /// build's does, is reported as optimized.
    /// </summary>
    [TestMethod]
    public void IsOptimized_WhenAssemblyLeavesTheJitOptimizerEnabled_ShouldReturnTrue()
    {
        Assert.IsTrue(OptimizedCode.IsOptimized(DefineAssembly(DebuggableAttribute.DebuggingModes.IgnoreSymbolStoreSequencePoints)));
    }

    /// <summary>
    /// Verifies that this test assembly is reported as optimized exactly when it was built in a configuration that
    /// optimizes, which a Debug build does not.
    /// </summary>
    [TestMethod]
    public void IsOptimized_WhenAssemblyIsThisTestAssembly_ShouldMatchTheBuildConfiguration()
    {
#if DEBUG
        const bool Expected = false;
#else
        const bool Expected = true;
#endif

        Assert.AreEqual(Expected, OptimizedCode.IsOptimized(typeof(OptimizedCodeTests).Assembly));
    }

    /// <summary>
    /// Verifies that a <see langword="null" /> assembly throws <see cref="ArgumentNullException" /> naming the
    /// <c>assembly</c> parameter.
    /// </summary>
    [TestMethod]
    public void IsOptimized_WhenAssemblyIsNull_ShouldThrowArgumentNullException()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = OptimizedCode.IsOptimized(null!);
        });

        Assert.AreEqual("assembly", exception.ParamName);
    }

    /// <summary>
    /// Verifies that requiring an optimized assembly returns without reporting the test inconclusive.
    /// </summary>
    [TestMethod]
    public void Require_WhenAssemblyIsOptimized_ShouldReturn()
    {
        OptimizedCode.Require(typeof(object).Assembly);
    }

    /// <summary>
    /// Verifies that requiring an assembly compiled without optimizations reports the test inconclusive, naming the
    /// assembly.
    /// </summary>
    [TestMethod]
    public void Require_WhenAssemblyIsNotOptimized_ShouldThrowAssertInconclusiveException()
    {
        Assembly assembly = DefineAssembly(DebuggableAttribute.DebuggingModes.DisableOptimizations);

        var exception = Assert.ThrowsExactly<AssertInconclusiveException>(() =>
        {
            OptimizedCode.Require(assembly);
        });

        Assert.Contains(assembly.GetName().Name!, exception.Message);
    }

    /// <summary>
    /// Verifies that requiring a <see langword="null" /> assembly throws <see cref="ArgumentNullException" /> naming
    /// the <c>assembly</c> parameter.
    /// </summary>
    [TestMethod]
    public void Require_WhenAssemblyIsNull_ShouldThrowArgumentNullException()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            OptimizedCode.Require(null!);
        });

        Assert.AreEqual("assembly", exception.ParamName);
    }

    /// <summary>
    /// Defines an in-memory assembly that carries a <see cref="DebuggableAttribute" /> with the given modes.
    /// </summary>
    /// <param name="modes">The debugging modes the attribute declares.</param>
    /// <returns>The assembly.</returns>
    private static Assembly DefineAssembly(DebuggableAttribute.DebuggingModes modes)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("OptimizedCodeTests." + modes.ToString().Replace(", ", "-", StringComparison.Ordinal)),
            AssemblyBuilderAccess.Run);
        assembly.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(DebuggableAttribute).GetConstructor([typeof(DebuggableAttribute.DebuggingModes)])!,
            [modes]));

        return assembly;
    }
}
