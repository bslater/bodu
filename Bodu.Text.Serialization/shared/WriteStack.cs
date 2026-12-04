// ---------------------------------------------------------------------------------------------------------------
// <copyright file="WriteStack.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#if TOML
namespace Bodu.Text.Toml.Serialization;
#elif YAML
namespace Bodu.Text.Yaml.Serialization;
#endif

/// <summary>
/// Carries the serializer's traversal state across the recursive converter calls of a single write: the reference
/// instances in progress (for cycle detection), the first failure recorded while writing, and the path to the value at
/// which it was recorded.
/// </summary>
/// <remarks>
/// <para>
/// The converters report an over-deep graph or a reference cycle by recording the failure here and returning, rather
/// than throwing from deep in the recursion and rethrowing through every parent frame. The single recorded failure is
/// thrown once at the root of the write, after control has returned there, so the call stack unwinds through normal
/// returns and cannot exhaust a constrained stack while dispatching the exception.
/// </para>
/// <para>
/// Depth is intentionally <em>not</em> tracked here. The writer is the single owner of container depth; a converter
/// consults it directly before opening a container, mirroring how <c>System.Text.Json</c>'s serializer reads
/// <c>Utf8JsonWriter.CurrentDepth</c>. This avoids a second counter that could drift, and ensures pass-through
/// converters that re-dispatch without opening a container do not consume a level.
/// </para>
/// <para>
/// YAML keeps the path in an array: each container level pushes its segment, a member or container key or a sequence
/// index, before it writes the value under it, and pops the segment once the value is written, so a failure captures
/// the path from the segments in place when it is recorded. TOML builds the path only once a failure has been recorded,
/// as the write unwinds: each level whose value recorded the failure prepends its segment to the failure's path when
/// the value returns, before returning in turn, so a write that succeeds builds no path at all. Both give the same
/// path, because a level writes a value only while no failure is recorded and stops as soon as one is: the levels that
/// see a failure when their value returns are exactly the levels whose segment is in place when it is recorded.
/// </para>
/// <para>
/// The references in progress, and YAML's path, are kept in arrays that a write reuses, so writing a value allocates
/// nothing for them once they have grown to the depth of the graph. A reference is checked against the references in
/// progress by comparing it with each of the first <see cref="ReferenceScanLimit" /> in turn, which for the shallow
/// graphs most writes produce costs less than hashing it; the references beyond that depth are also kept in a set, so a
/// deep graph checks each in constant time. Either way a reference is reported as a cycle exactly when it is already in
/// progress.
/// </para>
/// <para>
/// <see cref="Rent" /> and <see cref="Return" /> reuse one instance per thread across writes, and a write that starts
/// while another on the same thread holds it, such as a converter that serializes another value, gets a new one.
/// <see cref="Return" /> clears every reference the instance holds, the references in progress, the recorded failure
/// and YAML's path, whether or not the write completed, so a reused instance neither carries state into the next write
/// nor keeps the values of the last one alive.
/// </para>
/// <para>
/// Bencode has no member paths or cycle detection to carry, so it keeps its own, smaller write stack.
/// </para>
/// </remarks>
#if TOML
internal sealed class TomlWriteStack
#elif YAML
internal sealed class YamlWriteStack
#endif
{
    /// <summary>The number of references in progress compared one by one when checking for a cycle; the references beyond them are also kept in <see cref="_deepReferences" />.</summary>
    internal const int ReferenceScanLimit = 16;

    /// <summary>The number of references in progress, and of YAML's path segments, a new instance has room for before its arrays grow.</summary>
    private const int InitialCapacity = 8;

    /// <summary>The instance kept for reuse by the writes on this thread, or <see langword="null" /> while a write holds it or none has been returned.</summary>
#if TOML
    [ThreadStatic]
    private static TomlWriteStack? s_cached;
#elif YAML
    [ThreadStatic]
    private static YamlWriteStack? s_cached;
#endif

#if YAML
    /// <summary>The path segments for every open container level, innermost last, in its first <see cref="_pathCount" /> entries. Each entry is a member or container key, or a sequence index formatted only if a failure is recorded.</summary>
    private PathSegment[] _path = new PathSegment[InitialCapacity];

    /// <summary>The number of entries of <see cref="_path" /> in use.</summary>
    private int _pathCount;
#endif

    /// <summary>The reference instances currently being written, outermost first, in the first <see cref="_referenceCount" /> entries; every other entry is <see langword="null" />.</summary>
    private object?[] _references = new object?[InitialCapacity];

    /// <summary>The number of entries of <see cref="_references" /> in use.</summary>
    private int _referenceCount;

    /// <summary>The references in progress at index <see cref="ReferenceScanLimit" /> and beyond in <see cref="_references" />, compared by reference identity; created by the first write that nests that deep.</summary>
    private HashSet<object>? _deepReferences;

    /// <summary>The first failure recorded during the write, or <see langword="null" /> while none has occurred.</summary>
    private FormatSerializationException? _failure;

    /// <summary>The emptied key sets returned by the dictionaries already written, reused by the ones written after them; created by the first dictionary written.</summary>
    private Stack<HashSet<string>>? _keySets;

    /// <summary>
    /// Gets a value indicating whether a failure has been recorded, after which converters cooperatively stop work and
    /// unwind.
    /// </summary>
    /// <value><see langword="true" /> when a failure has been recorded; otherwise <see langword="false" />.</value>
    internal bool HasFailure => _failure is not null;

    /// <summary>
    /// Takes a write stack for a write about to start, reusing the one a write on this thread returned when no other
    /// write on this thread holds it.
    /// </summary>
    /// <returns>An empty write stack, which the write hands back through <see cref="Return" />.</returns>
#if TOML
    internal static TomlWriteStack Rent()
    {
        TomlWriteStack? stack = s_cached;
        if (stack is null)
            return new TomlWriteStack();

        s_cached = null;
        return stack;
    }
#elif YAML
    internal static YamlWriteStack Rent()
    {
        YamlWriteStack? stack = s_cached;
        if (stack is null)
            return new YamlWriteStack();

        s_cached = null;
        return stack;
    }
#endif

    /// <summary>
    /// Hands back a write stack taken by <see cref="Rent" /> once its write has finished, successfully or not, clearing
    /// it so the next write on this thread can reuse it.
    /// </summary>
    /// <param name="stack">The write stack to return. It must not be used again by the write that held it.</param>
#if TOML
    internal static void Return(TomlWriteStack stack)
#elif YAML
    internal static void Return(YamlWriteStack stack)
#endif
    {
        stack.Clear();
        s_cached = stack;
    }

    /// <summary>
    /// Takes an empty ordinal key set for a dictionary about to be written, to detect two of its keys whose text is the
    /// same, reusing one an earlier dictionary of the same write returned.
    /// </summary>
    /// <returns>An empty set of strings compared ordinally.</returns>
    internal HashSet<string> RentKeySet() =>
        _keySets is not null && _keySets.TryPop(out HashSet<string>? set) ? set : new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Empties a key set taken by <see cref="RentKeySet" /> once its dictionary has been written, so a dictionary
    /// written after it reuses the set.
    /// </summary>
    /// <param name="set">The set to return.</param>
    internal void ReturnKeySet(HashSet<string> set)
    {
        set.Clear();
        (_keySets ??= new Stack<HashSet<string>>()).Push(set);
    }

#if TOML
    /// <summary>
    /// Prepends a member or container key to the path of the recorded failure, as the level that wrote the value in
    /// which the failure was recorded returns.
    /// </summary>
    /// <param name="segment">The member or container key.</param>
    /// <remarks>
    /// The levels return innermost first, so the path joins their segments from the document root down to the value at
    /// which the failure was recorded, as <see cref="FormatSerializationException.CombinePath" /> joins them.
    /// </remarks>
    internal void PrependPath(string segment)
    {
        FormatSerializationException failure = _failure!;
        failure.Path = FormatSerializationException.CombinePath(segment, failure.Path);
    }

    /// <summary>
    /// Prepends a sequence index, in its <c>[i]</c> form, to the path of the recorded failure, as the sequence whose
    /// element recorded the failure returns.
    /// </summary>
    /// <param name="index">The zero-based sequence index.</param>
    internal void PrependPath(int index) =>
        PrependPath(string.Create(CultureInfo.InvariantCulture, $"[{index}]"));
#elif YAML
    /// <summary>
    /// Pushes a path segment for a container the writer is about to descend into.
    /// </summary>
    /// <param name="segment">The member or container key.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PushPath(string segment)
    {
        int count = _pathCount;
        if (count == _path.Length)
            Array.Resize(ref _path, count * 2);

        _path[count] = new PathSegment(segment);
        _pathCount = count + 1;
    }

    /// <summary>
    /// Pushes a sequence-index path segment for a container the writer is about to descend into. The index is stored
    /// unformatted, so the success path allocates nothing; the <c>[i]</c> text is produced only when a failure captures
    /// the path.
    /// </summary>
    /// <param name="index">The zero-based sequence index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PushPath(int index)
    {
        int count = _pathCount;
        if (count == _path.Length)
            Array.Resize(ref _path, count * 2);

        _path[count] = new PathSegment(index);
        _pathCount = count + 1;
    }

    /// <summary>
    /// Pops the most recently pushed path segment after the corresponding value has been written successfully.
    /// </summary>
    /// <remarks>
    /// Every pop follows the push of the segment it removes, so the path is never empty when it is popped.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PopPath()
    {
        // A key segment holds a string the write was given, so the entry is cleared rather than left for the next
        // push to overwrite.
        int index = _pathCount - 1;
        _path[index] = default;
        _pathCount = index;
    }
#endif

    /// <summary>
    /// Records that the specified reference-typed value is being written, reporting whether it was already in progress.
    /// </summary>
    /// <param name="value">The reference being entered.</param>
    /// <returns>
    /// <see langword="true" /> when the reference was newly recorded; <see langword="false" /> when it is already being
    /// written, which indicates an object cycle.
    /// </returns>
    /// <remarks>
    /// While fewer references than <see cref="ReferenceScanLimit" /> are in progress and the array has room for one
    /// more, which is nearly always, the reference is compared with each and recorded here, in the caller; anything
    /// else takes <see cref="TryEnterReferenceSlow" />, which does the same for every depth.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryEnterReference(object value)
    {
        int count = _referenceCount;
        object?[] references = _references;
        if (count < ReferenceScanLimit && (uint)count < (uint)references.Length)
        {
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(references[i], value))
                    return false;
            }

            // The array is the stack's own array of objects, so a reference stored through its element needs no check
            // of the value's type.
            Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(references), count) = value;
            _referenceCount = count + 1;
            return true;
        }

        return TryEnterReferenceSlow(value);
    }

    /// <summary>
    /// Removes the specified reference-typed value from the references in progress once it has been fully written.
    /// </summary>
    /// <param name="value">The reference being exited.</param>
    /// <remarks>
    /// The converters exit references in the reverse of the order they entered them, so the value is the last one
    /// entered and is removed without a search. A value that is not the last one entered is found and removed wherever
    /// it is, and a value that is not in progress is ignored, as removing it from a set would ignore it.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ExitReference(object value)
    {
        int last = _referenceCount - 1;
        object?[] references = _references;
        if ((uint)last < (uint)references.Length && ReferenceEquals(references[last], value))
        {
            references[last] = null;
            if (last >= ReferenceScanLimit)
                _ = _deepReferences!.Remove(value);

            _referenceCount = last;
            return;
        }

        ExitReferenceOutOfOrder(value);
    }

    /// <summary>
    /// Records that the specified reference-typed value is being written, at any depth, reporting whether it was
    /// already in progress.
    /// </summary>
    /// <param name="value">The reference being entered.</param>
    /// <returns>
    /// <see langword="true" /> when the reference was newly recorded; <see langword="false" /> when it is already being
    /// written, which indicates an object cycle.
    /// </returns>
    private bool TryEnterReferenceSlow(object value)
    {
        int count = _referenceCount;
        object?[] references = _references;
        int scanned = Math.Min(count, ReferenceScanLimit);
        for (int i = 0; i < scanned; i++)
        {
            if (ReferenceEquals(references[i], value))
                return false;
        }

        if (count > ReferenceScanLimit && _deepReferences!.Contains(value))
            return false;

        if (count == references.Length)
        {
            Array.Resize(ref _references, count * 2);
            references = _references;
        }

        references[count] = value;
        if (count >= ReferenceScanLimit)
            _ = (_deepReferences ??= new HashSet<object>(ReferenceEqualityComparer.Instance)).Add(value);

        _referenceCount = count + 1;
        return true;
    }

#if TOML
    /// <summary>
    /// Records a failure. Only the first failure is retained.
    /// </summary>
    /// <param name="message">The fully formatted, culture-aware failure message.</param>
    /// <remarks>
    /// The failure has no path when it is recorded: each level that wrote a value around it prepends its segment as the
    /// write unwinds, through <see cref="PrependPath(string)" /> and <see cref="PrependPath(int)" />, so the path names
    /// the value where the failure occurred, and a failure at the document root has none.
    /// </remarks>
    internal void SetFailure(string message) =>
        _failure ??= new FormatSerializationException(message);
#elif YAML
    /// <summary>
    /// Records a failure, capturing the path to the value currently being written. Only the first failure is retained.
    /// </summary>
    /// <param name="message">The fully formatted, culture-aware failure message.</param>
    /// <remarks>
    /// The path is captured from the live segment stack at the instant of detection - the deepest point of the
    /// traversal, before any parent has unwound - so it names the value where the failure occurred.
    /// </remarks>
    internal void SetFailure(string message) =>
        _failure ??= new FormatSerializationException(message) { Path = BuildPath() };
#endif

    /// <summary>
    /// Throws the recorded failure, if any. Called once at the root of the write after control has safely returned.
    /// </summary>
    /// <exception cref="FormatSerializationException">Thrown when a failure was recorded during the write.</exception>
    internal void ThrowIfFailed()
    {
        if (_failure is { } failure)
            throw failure;
    }

    /// <summary>
    /// Removes a reference in progress that is not the last one entered, or ignores one that is not in progress.
    /// </summary>
    /// <param name="value">The reference being exited.</param>
    private void ExitReferenceOutOfOrder(object value)
    {
        int count = _referenceCount;
        int index = -1;
        for (int i = 0; i < count; i++)
        {
            if (ReferenceEquals(_references[i], value))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return;

        Array.Copy(_references, index + 1, _references, index, count - index - 1);
        _references[count - 1] = null;
        _referenceCount = count - 1;

        // The entries after the removed one each moved down a place, so the set of those past the scan limit is
        // rebuilt rather than adjusted.
        if (_deepReferences is { } deep)
        {
            deep.Clear();
            for (int i = ReferenceScanLimit; i < _referenceCount; i++)
                _ = deep.Add(_references[i]!);
        }
    }

    /// <summary>
    /// Empties the references in progress, the recorded failure and YAML's path, and drops every reference to a value
    /// of the last write, so the instance can serve the next write.
    /// </summary>
    /// <remarks>
    /// The emptied key sets are kept for the next write. A key set a dictionary took and never returned, because its
    /// write failed, is not among them, so no key of the last write stays reachable.
    /// </remarks>
    private void Clear()
    {
        // A write that completes has exited every reference, and in YAML popped every segment, so only a failed one
        // leaves entries to clear.
#if YAML
        if (_pathCount > 0)
        {
            Array.Clear(_path, 0, _pathCount);
            _pathCount = 0;
        }
#endif

        if (_referenceCount > 0)
        {
            Array.Clear(_references, 0, _referenceCount);
            _referenceCount = 0;
            _deepReferences?.Clear();
        }

        _failure = null;
    }

#if YAML
    /// <summary>
    /// Builds the dotted, index-aware path from the current segment stack using the same join rules as
    /// <see cref="FormatSerializationException.CombinePath" />.
    /// </summary>
    /// <returns>The combined path, or <see langword="null" /> when the failure occurred at the document root.</returns>
    private string? BuildPath()
    {
        if (_pathCount == 0)
            return null;

        string? path = null;
        for (int i = _pathCount - 1; i >= 0; i--)
            path = FormatSerializationException.CombinePath(_path[i].Format(), path);

        return path;
    }

    /// <summary>
    /// A single path segment: a member or container key, or a sequence index kept unformatted until a failure needs the
    /// path text.
    /// </summary>
    private readonly struct PathSegment
    {
        /// <summary>The key text, or <see langword="null" /> for an index segment.</summary>
        private readonly string? _key;

        /// <summary>The sequence index, meaningful only when <see cref="_key" /> is <see langword="null" />.</summary>
        private readonly int _index;

        /// <summary>
        /// Initializes a new instance of the <see cref="PathSegment" /> struct for a key segment.
        /// </summary>
        /// <param name="key">The member or container key.</param>
        internal PathSegment(string key)
        {
            _key = key;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="PathSegment" /> struct for a sequence-index segment.
        /// </summary>
        /// <param name="index">The zero-based sequence index.</param>
        internal PathSegment(int index)
        {
            _index = index;
        }

        /// <summary>
        /// Produces the segment's path text: the key, or the index in its <c>[i]</c> form.
        /// </summary>
        /// <returns>The segment text.</returns>
        internal string Format() =>
            _key ?? string.Create(CultureInfo.InvariantCulture, $"[{_index}]");
    }
#endif
}
