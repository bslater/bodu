// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FirstUseMeter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime;
using System.Runtime.Loader;

namespace Bodu.Test.Performance;

/// <summary>
/// Counts the methods the runtime compiles the first time an operation runs, which is most of what the first use of a
/// library costs a process.
/// </summary>
/// <remarks>
/// <para>
/// An operation runs for the first time only once, and a test process has often used the library already. The operation
/// therefore runs from a second copy of its assembly and of every assembly beside it that it uses, loaded into a
/// context of their own, for which the runtime compiles every method again. The framework's own assemblies are shared
/// with the rest of the process.
/// </para>
/// <para>
/// A count does not depend on how fast or how busy the machine is, as a time does, so a test can hold it to a limit
/// close to what was measured.
/// </para>
/// </remarks>
public static class FirstUseMeter
{
    /// <summary>
    /// Counts the methods compiled on the calling thread when an operation runs for the first time.
    /// </summary>
    /// <param name="operation">
    /// The operation, a static method that takes everything it needs from its own class, since nothing of the running
    /// test is visible to the copy that runs.
    /// </param>
    /// <returns>The number of methods compiled, the operation's own included.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="operation" /> is not a static method.</exception>
    /// <remarks>
    /// <para>
    /// The operation runs once in the test's own copy beforehand, so that the methods the framework compiles for the
    /// operation, and shares between the copies, are left out whether or not another test needed them earlier.
    /// </para>
    /// <para>
    /// The copies stay loaded until the process ends. The runtime compiles the methods of a context that can be
    /// unloaded with optimizations from the start, so it would inline, and not count, many that it compiles one by one
    /// in a program.
    /// </para>
    /// </remarks>
    public static int CountCompiledMethods(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (!operation.Method.IsStatic) throw new ArgumentException("The operation is not a static method.", nameof(operation));

        operation();

        Assembly copy = LoadCopies(new AssemblyLoadContext(nameof(FirstUseMeter)), operation.Method.Module.Assembly);
        Action first = ((MethodInfo)copy.ManifestModule.ResolveMethod(operation.Method.MetadataToken)!).CreateDelegate<Action>();

        long before = JitInfo.GetCompiledMethodCount(currentThread: true);
        first();
        return (int)(JitInfo.GetCompiledMethodCount(currentThread: true) - before);
    }

    /// <summary>
    /// Loads a copy of an assembly, and of each assembly it uses from the same folder, into a context.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The copy of the assembly.</returns>
    /// <remarks>
    /// The runtime looks for a referenced assembly among those its context has loaded before it looks elsewhere, so the
    /// copies refer to each other.
    /// </remarks>
    private static Assembly LoadCopies(AssemblyLoadContext context, Assembly assembly)
    {
        string folder = Path.GetDirectoryName(assembly.Location)!;
        Assembly copy = context.LoadFromAssemblyPath(assembly.Location);
        var waiting = new Queue<Assembly>([copy]);
        var loaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { copy.GetName().Name! };
        while (waiting.TryDequeue(out Assembly? current))
        {
            foreach (AssemblyName reference in current.GetReferencedAssemblies())
            {
                string path = Path.Combine(folder, reference.Name + ".dll");
                if (loaded.Add(reference.Name!) && File.Exists(path))
                    waiting.Enqueue(context.LoadFromAssemblyPath(path));
            }
        }

        return copy;
    }
}
