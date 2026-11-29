// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.Compose.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Composition passes applied to a parsed document before it is returned: alias resolution, merge-key (<c>&lt;&lt;</c>)
/// expansion, and core-schema tag coercion.
/// </summary>
internal sealed partial class YamlParser
{
    /// <summary>The most entries a reused walk or anchor structure may hold and still be kept for the next parse.</summary>
    private const int ReusableComposeCapacity = 1024;

    /// <summary>The anchors the alias pass has met, by name, reused by each parse; <see langword="null" /> until a document first has an alias.</summary>
    private Dictionary<string, int>? _anchorRows;

    /// <summary>
    /// Runs the composition passes over the current row store in dependency order.
    /// </summary>
    /// <remarks>
    /// One scan of the rows first finds which passes have anything to do. A document with no alias is a plain tree:
    /// there is nothing to resolve, no cycle to find, and its expansion is its row count, so the alias passes and the
    /// budget are skipped unless the store alone could exceed the budget. A document with no tag has nothing to coerce,
    /// and one with no merge key nothing to merge. The passes that run do so in the original order, so a document that
    /// needs them fails at the same point as before.
    /// </remarks>
    private void Compose()
    {
        bool hasAliases = false;
        bool hasTags = false;
        bool hasMergeKeys = false;
        int count = _store.RowCount;
        for (int i = 0; i < count; i++)
        {
            ref YamlReaderRow row = ref _store[i];
            if (row.Kind == YamlReaderNodeKind.Alias)
                hasAliases = true;
            else if (row.Properties != 0 && _store.TagOf(ref row) != 0)
                hasTags = true;

            if ((row.Flags & YamlReaderRowFlags.MergeKey) != 0)
                hasMergeKeys = true;
        }

        if (hasAliases)
        {
            ResolveAliases();
            DetectAliasCycles();
        }

        if (hasAliases || count > YamlLimits.AbsoluteMaxExpandedNodes)
            EnforceExpansionBudget();

        if (hasTags)
            CoerceTags();

        // Merge expansion appends alias rows, so the budget is re-checked over the post-injection store. Expansion
        // cannot introduce a cycle - aliases only ever point backward, and a merge source whose subtree contains the
        // receiving mapping is already rejected above through the merge key's own alias - so cycle detection is not
        // re-run.
        if (hasMergeKeys && ExpandMergeKeys())
            EnforceExpansionBudget();
    }

    /// <summary>
    /// Empties the structures the composition passes reuse, letting go of any that grew large.
    /// </summary>
    private void ReleaseComposeScratch()
    {
        if (_anchorRows is { } anchors)
        {
            if (anchors.Count > ReusableComposeCapacity)
                _anchorRows = null;
            else
                anchors.Clear();
        }
    }

    /// <summary>
    /// Rejects a document whose resolved alias graph would expand to more than
    /// <see cref="YamlLimits.AbsoluteMaxExpandedNodes" /> nodes when materialized into a tree.
    /// </summary>
    /// <remarks>
    /// Aliases are stored as shared references, so the parsed row graph is linear in the input size, but every consumer
    /// that walks the graph (the node DOM, the read-only document, and the serializer) expands each alias into a full
    /// copy of its target. Chained aliases amplify exponentially - the "billion laughs" attack. This pass computes the
    /// materialized node count once, memoized over the (already acyclic) graph, and rejects the document before any
    /// consumer can exhaust memory. It runs after <see cref="DetectAliasCycles" /> so the walk is guaranteed to
    /// terminate.
    /// </remarks>
    /// <exception cref="YamlFormatException">The expanded node count exceeds the permitted maximum.</exception>
    private void EnforceExpansionBudget()
    {
        int count = _store.RowCount;
        if (count == 0)
            return;

        // Memoized expanded-node count per resolved row; 0 marks "not yet computed" (a real count is always >= 1).
        // The walk is an explicit-stack post-order traversal rather than native recursion: chained aliases can make
        // the materialized tree far deeper than the parser's physical nesting clamp, so a recursive counter would
        // itself risk a StackOverflowException on a long alias chain. Each frame of the walk holds a node, the next
        // child to visit, and the count accumulated so far.
        long[] counts = ArrayPool<long>.Shared.Rent(count);
        WalkFrame[] frames = ArrayPool<WalkFrame>.Shared.Rent(16);
        try
        {
            counts.AsSpan(0, count).Clear();
            int depth = 0;

            int root = Resolve(0);
            frames[depth++] = new WalkFrame(root, _store[root].FirstChild, 1);

            while (depth > 0)
            {
                ref WalkFrame top = ref frames[depth - 1];
                int child = top.NextChild;

                if (child < 0)
                {
                    // Every child of the current node has been counted: finalize and fold into the parent's total.
                    long total = top.Accumulated;
                    counts[top.Node] = total;
                    depth--;

                    if (depth > 0)
                        frames[depth - 1].Accumulated = CheckedAdd(frames[depth - 1].Accumulated, total);

                    continue;
                }

                // Advance the current node to its next sibling before descending into (or folding) this child.
                top.NextChild = _store[child].NextSibling;

                int resolvedChild = Resolve(child);
                if (counts[resolvedChild] != 0)
                {
                    // A shared target already measured: add its cached expansion without re-walking it.
                    top.Accumulated = CheckedAdd(top.Accumulated, counts[resolvedChild]);
                }
                else
                {
                    if (depth == frames.Length)
                        frames = GrowFrames(frames);

                    frames[depth++] = new WalkFrame(resolvedChild, _store[resolvedChild].FirstChild, 1);
                }
            }
        }
        finally
        {
            ArrayPool<long>.Shared.Return(counts);
            ArrayPool<WalkFrame>.Shared.Return(frames);
        }
    }

    /// <summary>
    /// Moves a walk's frames to a rented buffer twice the size and returns the outgrown one to the pool.
    /// </summary>
    /// <param name="frames">The full frame buffer.</param>
    /// <returns>The larger frame buffer.</returns>
    private static WalkFrame[] GrowFrames(WalkFrame[] frames)
    {
        WalkFrame[] larger = ArrayPool<WalkFrame>.Shared.Rent(frames.Length * 2);
        frames.CopyTo(larger, 0);
        ArrayPool<WalkFrame>.Shared.Return(frames);
        return larger;
    }

    /// <summary>
    /// Adds two expanded-node counts, throwing once the sum exceeds the permitted maximum.
    /// </summary>
    /// <param name="current">The running total.</param>
    /// <param name="addition">The count to add.</param>
    /// <returns>The new running total.</returns>
    /// <exception cref="YamlFormatException">
    /// The total exceeds <see cref="YamlLimits.AbsoluteMaxExpandedNodes" />.
    /// </exception>
    private static long CheckedAdd(long current, long addition)
    {
        long total = current + addition;
        if (total > YamlLimits.AbsoluteMaxExpandedNodes)
        {
            throw new YamlFormatException(string.Format(
                CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlAliasExpansionTooLarge, YamlLimits.AbsoluteMaxExpandedNodes));
        }

        return total;
    }

    /// <summary>
    /// Walks the resolved node graph and rejects any alias cycle, which the tree profile cannot represent and which
    /// would otherwise cause unbounded recursion during traversal or binding.
    /// </summary>
    /// <exception cref="YamlFormatException">An alias forms a cycle; the error is reported at that alias.</exception>
    private void DetectAliasCycles()
    {
        int count = _store.RowCount;
        if (count == 0)
            return;

        AliasVisitState[] state = ArrayPool<AliasVisitState>.Shared.Rent(count);
        try
        {
            state.AsSpan(0, count).Clear();
            VisitForCycles(state);
        }
        finally
        {
            ArrayPool<AliasVisitState>.Shared.Return(state);
        }
    }

    /// <summary>
    /// Performs a depth-first visit of the resolved node graph, flagging a back edge to a node still on the traversal
    /// stack as a cycle.
    /// </summary>
    /// <remarks>
    /// The walk is an explicit-stack traversal for the same reason <see cref="EnforceExpansionBudget" /> uses one:
    /// chained aliases compose resolved depth far beyond the parser's physical nesting clamp, so native recursion could
    /// exhaust the call stack on a crafted document before the cycle (or its absence) is ever established.
    /// </remarks>
    /// <param name="state">The per-row visit state.</param>
    /// <exception cref="YamlFormatException">
    /// A cycle is detected; the error is reported at the alias that closes it.
    /// </exception>
    private void VisitForCycles(AliasVisitState[] state)
    {
        WalkFrame[] frames = ArrayPool<WalkFrame>.Shared.Rent(16);
        try
        {
            int depth = 0;
            int root = Resolve(0);
            state[root] = AliasVisitState.Visiting;
            frames[depth++] = new WalkFrame(root, _store[root].FirstChild, 0);

            while (depth > 0)
            {
                ref WalkFrame top = ref frames[depth - 1];
                int child = top.NextChild;

                if (child < 0)
                {
                    // Every child has been visited: the node leaves the traversal stack fully explored.
                    state[top.Node] = AliasVisitState.Visited;
                    depth--;
                    continue;
                }

                // Advance the current node to its next sibling before descending into this child.
                top.NextChild = _store[child].NextSibling;

                int resolved = Resolve(child);
                if (state[resolved] == AliasVisitState.Visiting)
                {
                    // Only an alias can lead back to a node still being visited, so the child is the alias that closes
                    // the cycle, and its row's offset is where the alias is written.
                    string anchor = _store.NameAt(_store.AnchorOf(ref _store[resolved])) ?? string.Empty;
                    throw ErrorAt(_store[child].Offset, string.Format(
                        CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlCyclicAlias, anchor));
                }

                if (state[resolved] == AliasVisitState.Visited)
                    continue;

                state[resolved] = AliasVisitState.Visiting;
                if (depth == frames.Length)
                    frames = GrowFrames(frames);

                frames[depth++] = new WalkFrame(resolved, _store[resolved].FirstChild, 0);
            }
        }
        finally
        {
            ArrayPool<WalkFrame>.Shared.Return(frames);
        }
    }

    /// <summary>
    /// Resolves each alias row to the anchor of the same name defined earlier in the document. Anchor names are unique
    /// within a document: the tree profile rejects a redefinition (where the YAML specification would rebind later
    /// aliases to the most recent definition) as the parser reads it, so that every alias has a single unambiguous
    /// target.
    /// </summary>
    /// <exception cref="YamlFormatException">An alias refers to an anchor that was never defined.</exception>
    private void ResolveAliases()
    {
        Dictionary<string, int> anchors = _anchorRows ??= new Dictionary<string, int>(StringComparer.Ordinal);
        anchors.Clear();
        int count = _store.RowCount;
        for (int i = 0; i < count; i++)
        {
            ref YamlReaderRow r = ref _store[i];

            // The parser rejects a repeated anchor name where it is written, so each name here belongs to one row.
            int anchor = _store.AnchorOf(ref r);
            if (anchor != 0)
                anchors[_store.NameAt(anchor)!] = i;

            if (r.Kind == YamlReaderNodeKind.Alias && r.AliasName != 0)
            {
                // The alias row's offset is where the alias is written, so the error points at it.
                string name = _store.NameAt(r.AliasName)!;
                if (!anchors.TryGetValue(name, out int target))
                {
                    throw ErrorAt(r.Offset, string.Format(
                        CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlUndefinedAlias, name));
                }

                r.AliasTarget = target;
            }
        }

        anchors.Clear();
    }

    /// <summary>
    /// Expands merge keys by injecting alias rows for keys contributed by the merged mappings.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when at least one alias row was injected; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A merged mapping that has a merge key of its own is expanded before it is merged, so that it contributes the
    /// keys its own merge supplies and no <c>&lt;&lt;</c> key, whether it is written before the mapping that merges it
    /// or after it, as a merge value written in place is. The walk is depth-first over an explicit stack, as the cycle
    /// detection's is, and the alias graph is acyclic by then, so each mapping is expanded once, after every mapping it
    /// merges.
    /// </remarks>
    /// <exception cref="YamlFormatException">
    /// A merge key's value is not a mapping, an alias of one, or a sequence of them, or injection would grow the row
    /// store past <see cref="YamlLimits.AbsoluteMaxExpandedNodes" />.
    /// </exception>
    private bool ExpandMergeKeys()
    {
        if (_mergeKeyBehavior != YamlMergeKeyBehavior.Expand)
            return false;

        int count = _store.RowCount;
        AliasVisitState[] state = ArrayPool<AliasVisitState>.Shared.Rent(count);
        try
        {
            state.AsSpan(0, count).Clear();
            var sources = new Dictionary<int, List<int>>();
            var pending = new Stack<int>();

            for (int i = 0; i < count; i++)
            {
                if (_store[i].Kind != YamlReaderNodeKind.Mapping || state[i] != AliasVisitState.Unvisited)
                    continue;

                pending.Push(i);
                while (pending.Count > 0)
                {
                    int mapping = pending.Peek();
                    if (state[mapping] == AliasVisitState.Unvisited)
                    {
                        // The mapping stays on the stack, below the mappings it merges, until they have been expanded.
                        state[mapping] = AliasVisitState.Visiting;
                        if (CollectMergeSources(mapping) is { } merged)
                        {
                            sources.Add(mapping, merged);
                            foreach (int source in merged)
                            {
                                if (state[source] == AliasVisitState.Unvisited)
                                    pending.Push(source);
                            }
                        }

                        continue;
                    }

                    // A mapping merged more than once can be pushed again before its first visit expands it.
                    pending.Pop();
                    if (state[mapping] == AliasVisitState.Visiting)
                    {
                        if (sources.Remove(mapping, out List<int>? merged))
                            MergeSources(mapping, merged);

                        state[mapping] = AliasVisitState.Visited;
                    }
                }
            }
        }
        finally
        {
            ArrayPool<AliasVisitState>.Shared.Return(state);
        }

        return _store.RowCount > count;
    }

    /// <summary>
    /// Resolves the mappings that a mapping's merge key merges, in the order they are merged.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    /// <returns>
    /// The row indices of the merged mappings, or <see langword="null" /> when the mapping has no merge key.
    /// </returns>
    /// <exception cref="YamlFormatException">
    /// The merge key's value is not a mapping, an alias of one, or a sequence of them.
    /// </exception>
    private List<int>? CollectMergeSources(int mapping)
    {
        int mergeChild = FindMergeChild(mapping, out _);
        if (mergeChild < 0)
            return null;

        // Only a mapping, or a sequence of mappings, can be merged; anything else is reported where the merge value is
        // written, or, within a sequence written in place, at the offending item.
        var sources = new List<int>();
        int value = Resolve(mergeChild);
        ref YamlReaderRow valueRow = ref _store[value];
        if (valueRow.Kind == YamlReaderNodeKind.Mapping)
        {
            sources.Add(value);
        }
        else if (valueRow.Kind == YamlReaderNodeKind.Sequence)
        {
            bool aliased = _store[mergeChild].Kind == YamlReaderNodeKind.Alias;
            int element = valueRow.FirstChild;
            while (element >= 0)
            {
                int source = Resolve(element);
                if (_store[source].Kind != YamlReaderNodeKind.Mapping)
                {
                    int at = aliased ? _store[mergeChild].Offset : _store[element].Offset;
                    throw ErrorAt(at, YamlResourceStrings.Format_Invalid_YamlMergeKeyTarget);
                }

                sources.Add(source);
                element = _store[element].NextSibling;
            }
        }
        else
        {
            throw ErrorAt(_store[mergeChild].Offset, YamlResourceStrings.Format_Invalid_YamlMergeKeyTarget);
        }

        return sources;
    }

    /// <summary>
    /// Finds the value of a mapping's merge key among its children.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    /// <param name="previous">
    /// When the method returns, the row index of the child before the merge key's value, or <c>-1</c> when it is the
    /// first child or the mapping has no merge key.
    /// </param>
    /// <returns>The row index of the merge key's value, or <c>-1</c> when the mapping has no merge key.</returns>
    private int FindMergeChild(int mapping, out int previous)
    {
        previous = -1;
        int child = _store[mapping].FirstChild;
        while (child >= 0)
        {
            if ((_store[child].Flags & YamlReaderRowFlags.MergeKey) != 0)
                return child;

            previous = child;
            child = _store[child].NextSibling;
        }

        previous = -1;
        return -1;
    }

    /// <summary>
    /// Replaces a mapping's merge key with the keys of the mappings it merges, preserving explicit-key and
    /// earlier-source precedence.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    /// <param name="sources">The merged mappings, in merge order, each with its own merge expanded.</param>
    /// <exception cref="YamlFormatException">
    /// Injection would grow the row store past <see cref="YamlLimits.AbsoluteMaxExpandedNodes" />.
    /// </exception>
    /// <remarks>
    /// The keys the mapping holds are tracked in the parse's key index, emptied for each mapping merged into, so that a
    /// key is found by the bytes of its text, which are equal exactly when the keys are.
    /// </remarks>
    private void MergeSources(int mapping, List<int> sources)
    {
        int mergeChild = FindMergeChild(mapping, out int mergePrevious);
        UnlinkChild(mapping, mergeChild, mergePrevious);

        KeyIndex keys = KeyIndexFor();
        keys.Clear();
        for (int child = _store[mapping].FirstChild; child >= 0; child = _store[child].NextSibling)
        {
            if (_store[child].HasKey)
                _ = keys.TryAdd(mapping, _store[child].GetKey(), child);
        }

        foreach (int source in sources)
        {
            int pair = _store[source].FirstChild;
            while (pair >= 0)
            {
                if (_store[pair].HasKey)
                {
                    YamlText key = _store[pair].GetKey();
                    if (keys.TryAdd(mapping, key, pair))
                        AppendChild(mapping, NewMergeAlias(key, Resolve(pair)));
                }

                pair = _store[pair].NextSibling;
            }
        }

        keys.Clear();
    }

    /// <summary>
    /// Removes a child from a container's sibling chain and updates its bookkeeping.
    /// </summary>
    /// <param name="parent">The container row index.</param>
    /// <param name="child">The child row index to remove.</param>
    /// <param name="previous">The child's predecessor row index, or <c>-1</c> when it is the first child.</param>
    private void UnlinkChild(int parent, int child, int previous)
    {
        ref YamlReaderRow p = ref _store[parent];
        int next = _store[child].NextSibling;

        if (previous < 0)
            p.FirstChild = next;
        else
            _store[previous].NextSibling = next;

        if (p.LastChild == child)
            p.LastChild = previous;

        p.ChildCount--;
    }

    /// <summary>
    /// Creates a merge-injected alias row carrying a key and pointing at a merged value.
    /// </summary>
    /// <param name="key">The merged key's text.</param>
    /// <param name="target">The resolved target row index.</param>
    /// <returns>The row index of the new alias.</returns>
    /// <exception cref="YamlFormatException">
    /// The row store has already grown to <see cref="YamlLimits.AbsoluteMaxExpandedNodes" /> rows.
    /// </exception>
    private int NewMergeAlias(YamlText key, int target)
    {
        // Chained merges copy earlier mappings' injected aliases forward, so row growth can be quadratic in the
        // input; bound the store by the same ceiling the expansion budget enforces rather than letting it grow
        // unchecked before the post-merge budget pass runs.
        if (_store.RowCount >= YamlLimits.AbsoluteMaxExpandedNodes)
        {
            throw new YamlFormatException(string.Format(
                CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlAliasExpansionTooLarge, YamlLimits.AbsoluteMaxExpandedNodes));
        }

        int offset = _store[target].Offset;
        ref YamlReaderRow row = ref _store.AddRow(YamlReaderNodeKind.Alias, offset, out int index);
        row.ScalarStyle = YamlScalarStyle.Plain;
        row.AliasTarget = target;
        row.SetKey(key);
        return index;
    }

    /// <summary>
    /// Applies core-schema tag coercion to tagged scalar rows.
    /// </summary>
    /// <remarks>
    /// Handles the verbatim and shorthand spellings of the <c>str</c>, <c>null</c>, <c>bool</c>, <c>int</c>, and
    /// <c>float</c> core tags. The <c>str</c> tag, like the non-specific tag <c>!</c>, makes the scalar a string that
    /// keeps its text as written; the <c>null</c> tag makes it null; and the others reinterpret the text as written,
    /// not its implicitly resolved value, under the requested type.
    /// </remarks>
    private void CoerceTags()
    {
        int count = _store.RowCount;
        for (int i = 0; i < count; i++)
        {
            ref YamlReaderRow r = ref _store[i];

            // An alias carries no tag of its own; it names the node it refers to.
            int tagName = r.Kind == YamlReaderNodeKind.Alias ? 0 : _store.TagOf(ref r);
            if (tagName == 0)
                continue;

            string expanded = DecodeTagEscapes(ExpandTagHandle(_store.NameAt(tagName)!), r.Offset);
            string? tag = NormalizeCoreTag(expanded);

            if (tag is null)
            {
                // The non-specific tag '!' forces a non-plain (string) resolution on a scalar and is a no-op on a
                // collection. Any other unrecognized tag is outside the JSON-compatible profile.
                if (expanded == "!")
                {
                    if (r.Kind == YamlReaderNodeKind.Scalar)
                        SetString(ref r);

                    continue;
                }

                throw ErrorAt(r.Offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);
            }

            if (r.Kind != YamlReaderNodeKind.Scalar)
            {
                // A collection accepts only its matching core collection tag.
                bool matches = (tag == "map" && r.Kind == YamlReaderNodeKind.Mapping)
                    || (tag == "seq" && r.Kind == YamlReaderNodeKind.Sequence);
                if (!matches)
                    throw ErrorAt(r.Offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);

                continue;
            }

            // A collection tag applied to a scalar is invalid.
            if (tag is "map" or "seq")
                throw ErrorAt(r.Offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);

            YamlText text = ScalarText(ref r);
            switch (tag)
            {
                case "str":
                    SetString(ref r);
                    break;

                case "null":
                    r.ValueKind = YamlValueKind.Null;
                    r.ScalarBits = 0;
                    break;

                case "bool":
                    if (ResolveTagged(text) is (YamlValueKind.Boolean, var boolBits))
                    {
                        r.ValueKind = YamlValueKind.Boolean;
                        r.ScalarBits = boolBits;
                    }
                    else
                    {
                        throw ErrorAt(r.Offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);
                    }

                    break;

                case "int":
                    if (ResolveTagged(text) is (YamlValueKind.Integer, var intBits))
                    {
                        r.ValueKind = YamlValueKind.Integer;
                        r.ScalarBits = intBits;
                    }
                    else
                    {
                        throw ErrorAt(r.Offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);
                    }

                    break;

                case "float":
                    (YamlValueKind Kind, long Bits) = ResolveTagged(text);
                    if (Kind == YamlValueKind.Float)
                    {
                        r.ValueKind = YamlValueKind.Float;
                        r.ScalarBits = Bits;
                    }
                    else if (Kind == YamlValueKind.Integer)
                    {
                        // An integral literal under an explicit !!float tag widens to a floating-point value.
                        r.ValueKind = YamlValueKind.Float;
                        r.ScalarBits = BitConverter.DoubleToInt64Bits(Bits);
                    }
                    else
                    {
                        throw ErrorAt(r.Offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Resolves the scalar text of an explicitly tagged scalar under the active schema, so that tagged content is
    /// validated consistently with implicit typing (for example <c>!!int 0x2A</c> and <c>!!float .inf</c>).
    /// </summary>
    /// <param name="text">The scalar's text as written, after quoting and escapes are processed.</param>
    /// <returns>The resolved value kind and its packed payload.</returns>
    private (YamlValueKind Kind, long Bits) ResolveTagged(YamlText text)
    {
        YamlValueKind kind = YamlScalarResolver.Resolve(_store.GetSpan(text), _version, out long bits);
        return (kind, bits);
    }

    /// <summary>
    /// Reinterprets a scalar row as a string scalar whose text is its text as written.
    /// </summary>
    /// <param name="r">The row to modify.</param>
    private static void SetString(ref YamlReaderRow r)
    {
        if (r.ValueKind == YamlValueKind.String)
            return;

        r.SetText(new YamlText(r.Offset, r.SourceLength, decoded: false));
    }

    /// <summary>
    /// Reads the text of a scalar row as written, for tag reinterpretation and for naming a mapping key.
    /// </summary>
    /// <param name="r">The scalar row.</param>
    /// <returns>
    /// The text of a string scalar, the source text of a plain scalar that resolved to another value, or empty text for
    /// an empty node.
    /// </returns>
    private static YamlText ScalarText(ref YamlReaderRow r) =>
        r.ValueKind == YamlValueKind.String ? r.GetText() : new YamlText(r.Offset, r.SourceLength, decoded: false);

    /// <summary>
    /// Decodes the <c>%</c>-escaped characters of a tag, each a <c>%</c> and two hexadecimal digits, as UTF-8.
    /// </summary>
    /// <param name="tag">The tag, with its handle expanded.</param>
    /// <param name="offset">The byte offset of the tagged node, for error reporting.</param>
    /// <returns>The tag with its escapes decoded, or the tag itself when it holds none.</returns>
    /// <exception cref="YamlFormatException">
    /// A <c>%</c> is not followed by two hexadecimal digits, or the escaped bytes are not UTF-8.
    /// </exception>
    private string DecodeTagEscapes(string tag, int offset)
    {
        if (!tag.Contains('%', StringComparison.Ordinal))
            return tag;

        var bytes = new List<byte>(tag.Length);
        int run = 0;
        for (int i = 0; i < tag.Length; i++)
        {
            if (tag[i] != '%')
                continue;

            if (i + 2 >= tag.Length
                || !byte.TryParse(tag.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte value))
            {
                throw ErrorAt(offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);
            }

            bytes.AddRange(Encoding.UTF8.GetBytes(tag, run, i - run));
            bytes.Add(value);
            i += 2;
            run = i + 1;
        }

        bytes.AddRange(Encoding.UTF8.GetBytes(tag, run, tag.Length - run));

        try
        {
            return new UTF8Encoding(false, true).GetString(CollectionsMarshal.AsSpan(bytes));
        }
        catch (DecoderFallbackException)
        {
            throw ErrorAt(offset, YamlResourceStrings.Format_Invalid_YamlInvalidTag);
        }
    }

    /// <summary>
    /// Expands a tag's handle to its full prefix using the active <c>%TAG</c> directive table, resolving secondary (<c>!!</c>)
    /// and named (<c>!name!</c>) handles. Verbatim and already-resolved tags pass through unchanged.
    /// </summary>
    /// <param name="tag">The captured tag text.</param>
    /// <returns>The tag with its handle expanded, when applicable.</returns>
    private string ExpandTagHandle(string tag)
    {
        if (tag.Length == 0 || tag[0] != '!' || tag.StartsWith("!<", StringComparison.Ordinal))
            return tag;

        if (tag.StartsWith("!!", StringComparison.Ordinal))
            return ResolveHandlePrefix("!!", "tag:yaml.org,2002:") + tag[2..];

        int secondBang = tag.IndexOf('!', 1);
        if (secondBang > 0)
        {
            string handle = tag[..(secondBang + 1)];
            if (_tagHandles is not null && _tagHandles.TryGetValue(handle, out string? prefix))
                return prefix + tag[(secondBang + 1)..];

            return tag;
        }

        if (_tagHandles is not null && _tagHandles.TryGetValue("!", out string? primaryPrefix))
            return primaryPrefix + tag[1..];

        return tag;
    }

    /// <summary>
    /// Resolves a handle to its prefix from the active <c>%TAG</c> table, falling back to a default prefix.
    /// </summary>
    /// <param name="handle">The handle to resolve.</param>
    /// <param name="fallback">The default prefix when the handle is not redefined.</param>
    /// <returns>The resolved prefix.</returns>
    private string ResolveHandlePrefix(string handle, string fallback) =>
        _tagHandles is not null && _tagHandles.TryGetValue(handle, out string? prefix) ? prefix : fallback;

    /// <summary>
    /// Normalizes a tag to its core-schema short name when it is a recognized core tag.
    /// </summary>
    /// <param name="tag">The captured tag text.</param>
    /// <returns>The core short name (for example <c>int</c>), or <see langword="null" /> when not a core tag.</returns>
    private static string? NormalizeCoreTag(string tag)
    {
        string? name = tag switch
        {
            "!!str" or "tag:yaml.org,2002:str" or "!<tag:yaml.org,2002:str>" => "str",
            "!!null" or "tag:yaml.org,2002:null" or "!<tag:yaml.org,2002:null>" => "null",
            "!!bool" or "tag:yaml.org,2002:bool" or "!<tag:yaml.org,2002:bool>" => "bool",
            "!!int" or "tag:yaml.org,2002:int" or "!<tag:yaml.org,2002:int>" => "int",
            "!!float" or "tag:yaml.org,2002:float" or "!<tag:yaml.org,2002:float>" => "float",
            "!!map" or "tag:yaml.org,2002:map" or "!<tag:yaml.org,2002:map>" => "map",
            "!!seq" or "tag:yaml.org,2002:seq" or "!<tag:yaml.org,2002:seq>" => "seq",
            _ => null,
        };

        return name;
    }

    /// <summary>
    /// Resolves an alias row to its target, or returns the index unchanged for non-alias rows.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The resolved row index.</returns>
    private int Resolve(int index)
    {
        ref YamlReaderRow r = ref _store[index];
        return r.Kind == YamlReaderNodeKind.Alias && r.AliasTarget >= 0 ? r.AliasTarget : index;
    }

    /// <summary>
    /// Tracks a node's state during a depth-first walk: the cycle detection, and the merge expansion, which expands
    /// each merged mapping before the mappings that merge it.
    /// </summary>
    private enum AliasVisitState : byte
    {
        /// <summary>
        /// The node has not yet been visited.
        /// </summary>
        Unvisited = 0,

        /// <summary>
        /// The node is currently on the traversal stack.
        /// </summary>
        Visiting = 1,

        /// <summary>
        /// The node and its descendants have been fully visited.
        /// </summary>
        Visited = 2,
    }
}
