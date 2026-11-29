// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;

namespace Bodu.Text.Yaml.Writer;

/// <summary>
/// Provides a forward-only writer that emits a YAML document in block style to a UTF-8 buffer, in the manner of
/// <see cref="System.Text.Json.Utf8JsonWriter" />.
/// </summary>
/// <remarks>
/// <para>
/// The writer emits block mappings and sequences with configurable indentation, choosing the most compact safe scalar
/// presentation for each value (plain when unambiguous, otherwise double-quoted). A string is written plain only when
/// neither a YAML 1.2 nor a YAML 1.1 reader would read it as another value: a number, a boolean, null, a YAML 1.1
/// sexagesimal number such as <c>1:30</c>, or the merge key <c>&lt;&lt;</c>. Empty mappings and sequences are emitted
/// in the flow forms <c>{}</c> and <c>[]</c> so they round-trip as empty collections rather than null. A mapping key is
/// written as an implicit key (<c>key: value</c>) unless its written form is longer than the 1024 characters an
/// implicit key may hold, in which case it is written as an explicit key (<c>? key</c>), with the value indicator on
/// the next line.
/// </para>
/// <para>
/// The writer is a <see langword="ref struct" /> and cannot be boxed, stored on the heap, or captured by a lambda. Its
/// mutable state lives behind a single shared reference, so passing the writer by value hands the callee the same
/// in-progress document rather than an independent copy.
/// </para>
/// </remarks>
public ref struct Utf8YamlWriter
{
    /// <summary>The most characters a 64-bit integer formats to: a sign and nineteen digits.</summary>
    private const int MaxInt64Length = 20;

    /// <summary>The characters reserved for a double's round-trip form, with room for an appended <c>.0</c>.</summary>
    private const int MaxDoubleLength = 64;

    /// <summary>The buffer to which UTF-8 YAML is written.</summary>
    private readonly IBufferWriter<byte> _output;

    /// <summary>The number of spaces emitted per level of block indentation.</summary>
    private readonly int _indentSize;

    /// <summary>The maximum container nesting depth permitted.</summary>
    private readonly int _maxDepth;

    /// <summary>The line-break sequence written at the end of each line.</summary>
    private readonly string _newLine;

    /// <summary>The mutable writer state, held behind a single reference so by-value copies of this <see langword="ref" /> <see langword="struct" /> observe and advance the same document.</summary>
    private readonly State _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlWriter" /> struct.
    /// </summary>
    /// <param name="output">The buffer to which UTF-8 YAML is written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output" /> is <see langword="null" />.</exception>
    public Utf8YamlWriter(IBufferWriter<byte> output)
        : this(output, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8YamlWriter" /> struct with options.
    /// </summary>
    /// <param name="output">The buffer to which UTF-8 YAML is written.</param>
    /// <param name="options">The writer options.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">The options specify an unsupported newline string.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options specify an out-of-range indentation width.</exception>
    public Utf8YamlWriter(IBufferWriter<byte> output, YamlWriterOptions options)
    {
        Bodu.ThrowHelper.ThrowIfNull(output);
        options.Validate();
        _output = output;
        _indentSize = options.EffectiveIndentSize;
        _maxDepth = options.EffectiveMaxDepth;
        _newLine = options.EffectiveNewLine;
        _state = new State();
    }

    /// <summary>
    /// Gets the number of currently open containers, which the serializer consults before opening another.
    /// </summary>
    /// <value>The open container depth; zero at the document root.</value>
    internal readonly int CurrentDepth => _state.Depth;

    /// <summary>
    /// Gets the serializer write state attached to this writer, or <see langword="null" /> outside a serializer write.
    /// </summary>
    /// <value>The attached write state, or <see langword="null" />.</value>
    internal readonly YamlWriteStack? WriteStack => _state.WriteStack;

    /// <summary>
    /// Attaches the serializer's write state so converters can record an over-deep graph or a reference cycle
    /// cooperatively instead of throwing from deep in the recursion.
    /// </summary>
    /// <param name="state">The write state to attach.</param>
    internal readonly void AttachWriteStack(YamlWriteStack state) =>
        _state.WriteStack = state;

    /// <summary>
    /// Begins a block mapping at the current value position.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, the current container is a mapping with no pending key, or the
    /// container would be nested deeper than the maximum depth.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The container would be nested deeper than the maximum depth while the writer is driven by
    /// <see cref="YamlSerializer" />, which reports the failure with the path to the value.
    /// </exception>
    public void WriteStartMapping() => OpenContainer(isMapping: true);

    /// <summary>
    /// Ends the current block mapping.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// There is no open container, the innermost open container is a sequence, or a key is awaiting its value.
    /// </exception>
    public void WriteEndMapping() => CloseContainer(isMapping: true);

    /// <summary>
    /// Begins a block sequence at the current value position.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, the current container is a mapping with no pending key, or the
    /// container would be nested deeper than the maximum depth.
    /// </exception>
    /// <exception cref="YamlSerializationException">
    /// The container would be nested deeper than the maximum depth while the writer is driven by
    /// <see cref="YamlSerializer" />, which reports the failure with the path to the value.
    /// </exception>
    public void WriteStartSequence() => OpenContainer(isMapping: false);

    /// <summary>
    /// Ends the current block sequence.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// There is no open container, or the innermost open container is a mapping.
    /// </exception>
    public void WriteEndSequence() => CloseContainer(isMapping: false);

    /// <summary>
    /// Writes a mapping key. The next write supplies its value.
    /// </summary>
    /// <param name="name">The key text.</param>
    /// <remarks>
    /// A key whose written form, quotes included, is longer than the 1024 characters an implicit key may hold is
    /// written as an explicit key (<c>? key</c>), with the value indicator on the next line, so that the document stays
    /// readable.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="name" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="name" /> contains an unpaired surrogate.</exception>
    /// <exception cref="InvalidOperationException">
    /// The current container is not a mapping, or a key is already pending.
    /// </exception>
    public void WritePropertyName(string name)
    {
        Bodu.ThrowHelper.ThrowIfNull(name);
        if (_state.Depth == 0 || !_state.Stack[_state.Depth - 1].IsMapping)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNameOutsideMapping);

        ref Frame frame = ref _state.Stack[_state.Depth - 1];
        if (frame.PendingKey is not null)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNamePending);

        frame.PendingKey = FormatScalar(name);
    }

    /// <summary>
    /// Writes a string scalar value.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteString(string value)
    {
        Bodu.ThrowHelper.ThrowIfNull(value);
        EmitScalar(FormatScalar(value));
    }

    /// <summary>
    /// Writes an integer scalar value.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteInteger(long value)
    {
        // The digits are formatted on the stack rather than into a string per value.
        Span<char> text = stackalloc char[MaxInt64Length];
        _ = value.TryFormat(text, out int written, default, CultureInfo.InvariantCulture);
        EmitScalar(text[..written]);
    }

    /// <summary>
    /// Writes a floating-point scalar value.
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteDouble(double value)
    {
        Span<char> buffer = stackalloc char[MaxDoubleLength];
        EmitScalar(FormatDouble(value, buffer));
    }

    /// <summary>
    /// Writes a boolean scalar value.
    /// </summary>
    /// <param name="value">The boolean value.</param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteBoolean(bool value) => EmitScalar(value ? "true" : "false");

    /// <summary>
    /// Writes a null scalar value.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    public void WriteNull() => EmitScalar("null");

    /// <summary>
    /// Opens a block container as the current value, deferring its lead until the first entry.
    /// </summary>
    /// <param name="isMapping">Whether the container is a mapping.</param>
    private void OpenContainer(bool isMapping)
    {
        Frame child;
        if (_state.Depth == 0)
        {
            if (_state.RootWritten)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterDocumentComplete);

            child = new Frame { IsMapping = isMapping, IsRoot = true, EntryIndent = 0 };
            _state.RootWritten = true;
        }
        else
        {
            if (_state.Depth >= _maxDepth)
            {
                // Under the serializer the limit is the serializer's own MaxDepth, which it reports as a binding
                // failure carrying the path to the value; a writer used directly reports a usage error.
                if (_state.WriteStack is { } stack)
                {
                    stack.SetFailure(string.Format(
                        CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlNestingTooDeep, _maxDepth));
                    stack.ThrowIfFailed();
                }

                throw new InvalidOperationException(string.Format(
                    CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, _maxDepth));
            }

            ref Frame parent = ref _state.Stack[_state.Depth - 1];
            EnsureStarted(_state.Depth - 1);
            child = new Frame
            {
                IsMapping = isMapping,
                LeadIndent = parent.EntryIndent,
                EntryIndent = parent.EntryIndent + _indentSize,
            };

            if (parent.IsMapping)
            {
                child.LeadKey = parent.PendingKey ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterValueWithoutKey);
                parent.PendingKey = null;
            }
            else
            {
                child.LeadDash = true;
            }
        }

        Push(child);
    }

    /// <summary>
    /// Closes the current container, emitting an inline empty form when no entries were written.
    /// </summary>
    /// <param name="isMapping">Whether the expected container is a mapping.</param>
    private void CloseContainer(bool isMapping)
    {
        if (_state.Depth == 0)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterNoOpenContainer);

        if (_state.Stack[_state.Depth - 1].IsMapping != isMapping)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterEndMismatch);

        if (_state.Stack[_state.Depth - 1].PendingKey is not null)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterPropertyNameWithoutValue);

        Frame frame = _state.Stack[_state.Depth - 1];
        _state.Depth--;

        if (!frame.Started)
        {
            string empty = isMapping ? "{}" : "[]";
            if (frame.IsRoot)
            {
                WriteLine(0, empty, default, default);
            }
            else if (frame.LeadKey is not null)
            {
                if (FitsImplicitKey(frame.LeadKey))
                {
                    WriteLine(frame.LeadIndent, frame.LeadKey, ": ", empty);
                }
                else
                {
                    WriteKey(frame.LeadIndent, frame.LeadKey);
                    WriteRaw(" ");
                    WriteRaw(empty);
                    WriteNewLine();
                }
            }
            else
            {
                WriteLine(frame.LeadIndent, "- ", empty, default);
            }
        }
    }

    /// <summary>
    /// Emits a scalar value at the current value position, prefixing the mapping key or sequence dash.
    /// </summary>
    /// <param name="text">The already-formatted scalar literal.</param>
    private void EmitScalar(scoped ReadOnlySpan<char> text)
    {
        if (_state.Depth == 0)
        {
            if (_state.RootWritten)
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterDocumentComplete);

            _state.RootWritten = true;
            WriteLine(0, text, default, default);
            return;
        }

        EnsureStarted(_state.Depth - 1);
        ref Frame frame = ref _state.Stack[_state.Depth - 1];
        if (frame.IsMapping)
        {
            string key = frame.PendingKey ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_WriterValueWithoutKey);
            frame.PendingKey = null;
            if (FitsImplicitKey(key))
            {
                WriteLine(frame.EntryIndent, key, ": ", text);
            }
            else
            {
                WriteKey(frame.EntryIndent, key);
                WriteRaw(" ");
                WriteRaw(text);
                WriteNewLine();
            }
        }
        else
        {
            WriteLine(frame.EntryIndent, "- ", text, default);
        }
    }

    /// <summary>
    /// Emits a container's deferred lead (<c>key:</c> or <c>-</c> on its own line) before its first entry.
    /// </summary>
    /// <param name="frameIndex">The stack index of the container.</param>
    private void EnsureStarted(int frameIndex)
    {
        ref Frame frame = ref _state.Stack[frameIndex];
        if (frame.Started)
            return;

        frame.Started = true;
        if (frame.IsRoot)
            return;

        if (frame.LeadKey is not null)
        {
            if (FitsImplicitKey(frame.LeadKey))
            {
                WriteLine(frame.LeadIndent, frame.LeadKey, ":", default);
            }
            else
            {
                WriteKey(frame.LeadIndent, frame.LeadKey);
                WriteNewLine();
            }
        }
        else if (frame.LeadDash)
        {
            WriteLine(frame.LeadIndent, "-", default, default);
        }
    }

    /// <summary>
    /// Writes a mapping key at the given indentation, followed by its value indicator: implicitly (<c>key:</c>), or,
    /// when the key is longer than an implicit key may be, explicitly (<c>? key</c>), with the indicator on the next
    /// line.
    /// </summary>
    /// <param name="indent">The indentation of the key's mapping entries.</param>
    /// <param name="key">The formatted key.</param>
    private void WriteKey(int indent, string key)
    {
        WriteIndent(indent);
        if (FitsImplicitKey(key))
        {
            WriteRaw(key);
            WriteRaw(":");
            return;
        }

        WriteRaw("? ");
        WriteRaw(key);
        WriteNewLine();
        WriteIndent(indent);
        WriteRaw(":");
    }

    /// <summary>
    /// Determines whether a formatted key holds at most the characters an implicit key may hold.
    /// </summary>
    /// <param name="key">The formatted key, quotes included.</param>
    /// <returns>
    /// <see langword="true" /> when the key has at most <see cref="YamlLimits.MaxImplicitKeyLength" /> characters;
    /// otherwise <see langword="false" />.
    /// </returns>
    private static bool FitsImplicitKey(string key)
    {
        // A character outside the Basic Multilingual Plane takes two UTF-16 code units, so a key of at most the limit
        // in code units is within it, and a longer one is counted by characters.
        if (key.Length <= YamlLimits.MaxImplicitKeyLength)
            return true;

        int characters = 0;
        foreach (char c in key)
        {
            if (!char.IsLowSurrogate(c))
                characters++;
        }

        return characters <= YamlLimits.MaxImplicitKeyLength;
    }

    /// <summary>
    /// Formats a string as a plain scalar when unambiguous, or as a double-quoted scalar otherwise.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>The scalar literal to emit.</returns>
    /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
    private static string FormatScalar(string value)
    {
        ValidateNoUnpairedSurrogates(value);
        return IsPlainSafe(value) ? value : DoubleQuote(value);
    }

    /// <summary>
    /// Attempts to format a string as the scalar <see cref="WriteString(string)" /> writes it as, so that a caller that
    /// writes the same string many times can format it once.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="scalar">
    /// When this method returns <see langword="true" />, the scalar literal: the string itself when it is safe to write
    /// plain, or its double-quoted, escaped form; otherwise, <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> holds no unpaired surrogate; otherwise,
    /// <see langword="false" />, when <see cref="WriteString(string)" /> rejects the string.
    /// </returns>
    /// <remarks>
    /// The form depends on the string alone, never on where it is written, so
    /// <see cref="WriteFormattedString(string)" /> writes the scalar exactly as <see cref="WriteString(string)" />
    /// writes the string it came from.
    /// </remarks>
    internal static bool TryFormatStringScalar(string value, [NotNullWhen(true)] out string? scalar)
    {
        if (HasUnpairedSurrogate(value))
        {
            scalar = null;
            return false;
        }

        scalar = IsPlainSafe(value) ? value : DoubleQuote(value);
        return true;
    }

    /// <summary>
    /// Writes a string scalar value already formatted by <see cref="TryFormatStringScalar(string, out string?)" />, as
    /// <see cref="WriteString(string)" /> writes the string it was formatted from.
    /// </summary>
    /// <param name="scalar">
    /// The scalar literal, as <see cref="TryFormatStringScalar(string, out string?)" /> gave it.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// The document root has already been written, or the current container is a mapping with no pending key.
    /// </exception>
    internal void WriteFormattedString(string scalar) =>
        EmitScalar(scalar);

    /// <summary>
    /// Validates that a string contains no unpaired surrogate, which could not be encoded as valid UTF-8.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <exception cref="ArgumentException"><paramref name="value" /> contains an unpaired surrogate.</exception>
    private static void ValidateNoUnpairedSurrogates(string value)
    {
        if (HasUnpairedSurrogate(value))
            throw new ArgumentException(YamlResourceStrings.Arg_Invalid_YamlUnpairedSurrogate, nameof(value));
    }

    /// <summary>
    /// Determines whether a string contains an unpaired surrogate, which could not be encoded as valid UTF-8.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> holds a high surrogate not followed by a low surrogate,
    /// or a low surrogate not preceded by a high one; otherwise, <see langword="false" />.
    /// </returns>
    private static bool HasUnpairedSurrogate(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    return true;

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a string can be emitted as a plain scalar without changing its meaning.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns><see langword="true" /> when plain emission is safe.</returns>
    private static bool IsPlainSafe(string value)
    {
        if (value.Length == 0)
            return false;

        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
            return false;

        // A scalar that is, or begins with, a document marker (the marker optionally followed by content after a
        // space) would be misread as that marker when emitted plain at the start of a line.
        if (value is "---" or "..."
            || value.StartsWith("--- ", StringComparison.Ordinal)
            || value.StartsWith("... ", StringComparison.Ordinal))
        {
            return false;
        }

        char first = value[0];
        if (first is '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#' or '&' or '*'
            or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`' or ' ')
        {
            return false;
        }

        foreach (char c in value)
        {
            // Non-printable characters (C0 controls, DEL, and C1 controls) force quoting so they can be escaped.
            if (c < 0x20 || (c >= 0x7F && c <= 0x9F))
                return false;
        }

        if (value.Contains(": ", StringComparison.Ordinal) || value.EndsWith(':') ||
            value.Contains(" #", StringComparison.Ordinal))
        {
            return false;
        }

        // Written plain, the merge key would read back as a merge rather than as the string, as a key or a value alike,
        // and a YAML 1.1 reader takes a sexagesimal form such as 1:30 for a number, though Bodu's reader does not.
        if (value == "<<" || IsSexagesimal(value))
            return false;

        // A plain scalar that would resolve to a non-string type under either specification version must be quoted to
        // preserve its string value (019 is an integer under YAML 1.2 only, yes a boolean under YAML 1.1 only); the
        // resolver check transcodes into a stack or rented buffer instead of allocating a byte array per scalar.
        int count = Encoding.UTF8.GetByteCount(value);
        byte[]? rented = count > 256 ? ArrayPool<byte>.Shared.Rent(count) : null;
        Span<byte> bytes = rented is null ? stackalloc byte[256] : rented;
        int written = Encoding.UTF8.GetBytes(value, bytes);
        bool plain = YamlScalarResolver.Resolve(bytes[..written], YamlSpecVersion.V1_1, out _) == YamlValueKind.String
            && YamlScalarResolver.Resolve(bytes[..written], YamlSpecVersion.V1_2, out _) == YamlValueKind.String;

        if (rented is not null)
            ArrayPool<byte>.Shared.Return(rented);

        return plain;
    }

    /// <summary>
    /// Determines whether a string has the form of a YAML 1.1 base-60 (sexagesimal) integer or float, such as
    /// <c>1:30</c> or <c>190:20:30.15</c>, which a YAML 1.1 reader reads as a number.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>
    /// <see langword="true" /> when the string matches <c>[-+]?[0-9][0-9_]*(:[0-5]?[0-9])+(\.[0-9_]*)?</c>; otherwise
    /// <see langword="false" />.
    /// </returns>
    private static bool IsSexagesimal(string value)
    {
        int i = 0;
        if (i < value.Length && value[i] is '+' or '-')
            i++;

        if (i >= value.Length || !char.IsAsciiDigit(value[i]))
            return false;

        while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '_'))
            i++;

        // Each base-60 group is one digit, or two whose first is at most 5.
        int groups = 0;
        while (i < value.Length && value[i] == ':')
        {
            int start = ++i;
            while (i < value.Length && i - start < 2 && char.IsAsciiDigit(value[i]))
                i++;

            if (i == start || (i - start == 2 && value[start] > '5'))
                return false;

            groups++;
        }

        if (groups == 0)
            return false;

        if (i < value.Length && value[i] == '.')
        {
            i++;
            while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '_'))
                i++;
        }

        return i == value.Length;
    }

    /// <summary>
    /// Produces a double-quoted scalar literal with the necessary escapes.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>The quoted literal.</returns>
    private static string DoubleQuote(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\r': sb.Append("\\r"); break;
                case '\0': sb.Append("\\0"); break;
                default:
                    if (c < 0x20 || (c >= 0x7F && c <= 0x9F))
                        sb.Append("\\x").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                    else
                        sb.Append(c);

                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    /// <summary>
    /// Formats a double in YAML canonical form, including the infinity and not-a-number spellings.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="buffer">
    /// The buffer that receives a finite value's digits, at least <see cref="MaxDoubleLength" /> characters long.
    /// </param>
    /// <returns>The formatted literal, in <paramref name="buffer" /> for a finite value.</returns>
    private static ReadOnlySpan<char> FormatDouble(double value, Span<char> buffer)
    {
        if (double.IsNaN(value))
            return ".nan";

        if (double.IsPositiveInfinity(value))
            return ".inf";

        if (double.IsNegativeInfinity(value))
            return "-.inf";

        // A whole-valued double formats without a decimal point ("1"), which the scalar resolver would reclassify
        // as an integer on read; append ".0" so the scalar round-trips as a float.
        _ = value.TryFormat(buffer, out int written, "R", CultureInfo.InvariantCulture);
        if (buffer[..written].IndexOfAny('.', 'e', 'E') >= 0)
            return buffer[..written];

        ".0".CopyTo(buffer[written..]);
        return buffer[..(written + 2)];
    }

    /// <summary>
    /// Writes the given number of indentation spaces.
    /// </summary>
    /// <param name="count">The number of spaces.</param>
    private void WriteIndent(int count)
    {
        if (count <= 0)
            return;

        Span<byte> span = _output.GetSpan(count);
        span[..count].Fill((byte)' ');
        _output.Advance(count);
    }

    /// <summary>
    /// Writes a whole line - the indentation, up to three pieces of text, and the line break - through a single span of
    /// the output buffer, rather than requesting and advancing a span for each piece.
    /// </summary>
    /// <param name="indent">The number of indentation spaces.</param>
    /// <param name="first">The first piece of text after the indentation.</param>
    /// <param name="second">The second piece of text, or an empty span.</param>
    /// <param name="third">The third piece of text, or an empty span.</param>
    private readonly void WriteLine(int indent, scoped ReadOnlySpan<char> first, scoped ReadOnlySpan<char> second, scoped ReadOnlySpan<char> third)
    {
        // The span is requested at the encoding's worst case for the whole line, as WriteRaw requests one per piece.
        int indentation = Math.Max(indent, 0);
        Span<byte> span = _output.GetSpan(indentation + Encoding.UTF8.GetMaxByteCount(first.Length + second.Length + third.Length + _newLine.Length));
        span[..indentation].Fill((byte)' ');
        int written = indentation;
        written += Encoding.UTF8.GetBytes(first, span[written..]);
        written += Encoding.UTF8.GetBytes(second, span[written..]);
        written += Encoding.UTF8.GetBytes(third, span[written..]);
        written += Encoding.UTF8.GetBytes(_newLine, span[written..]);
        _output.Advance(written);
    }

    /// <summary>
    /// Writes the configured line-break sequence to the output buffer.
    /// </summary>
    private readonly void WriteNewLine() => WriteRaw(_newLine);

    /// <summary>
    /// Writes text to the output buffer, encoded as UTF-8.
    /// </summary>
    /// <param name="text">The text to write.</param>
    private readonly void WriteRaw(scoped ReadOnlySpan<char> text)
    {
        // Requesting the encoding's worst case makes the transcode a single pass instead of a count pass followed by
        // an encode pass.
        Span<byte> span = _output.GetSpan(Encoding.UTF8.GetMaxByteCount(text.Length));
        int written = Encoding.UTF8.GetBytes(text, span);
        _output.Advance(written);
    }

    /// <summary>
    /// Grows the traversal stack and pushes a frame.
    /// </summary>
    /// <param name="frame">The frame to push.</param>
    private void Push(Frame frame)
    {
        if (_state.Depth == _state.Stack.Length)
            Array.Resize(ref _state.Stack, _state.Stack.Length * 2);

        _state.Stack[_state.Depth] = frame;
        _state.Depth++;
    }

    /// <summary>
    /// Holds the writer's mutable state behind a single reference, so every by-value copy of the writer shares it.
    /// </summary>
    private sealed class State
    {
        /// <summary>The container tracking stack; one frame per open mapping or sequence.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:FieldsMustBePrivate", Justification = "Member of a private state holder shared by every copy of the writer: Stack is grown in place through Array.Resize(ref ...), which requires a field, and the other members stay fields to match.")]
        public Frame[] Stack = new Frame[8];

        /// <summary>The number of frames currently on <see cref="Stack" />.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:FieldsMustBePrivate", Justification = "Member of a private state holder shared by every copy of the writer: Stack is grown in place through Array.Resize(ref ...), which requires a field, and the other members stay fields to match.")]
        public int Depth;

        /// <summary>Indicates whether the document's root value has been written.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:FieldsMustBePrivate", Justification = "Member of a private state holder shared by every copy of the writer: Stack is grown in place through Array.Resize(ref ...), which requires a field, and the other members stay fields to match.")]
        public bool RootWritten;

        /// <summary>The serializer write state attached for the duration of a serializer write, or <see langword="null" />.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:FieldsMustBePrivate", Justification = "Member of a private state holder shared by every copy of the writer: Stack is grown in place through Array.Resize(ref ...), which requires a field, and the other members stay fields to match.")]
        public YamlWriteStack? WriteStack;
    }

    /// <summary>
    /// Tracks the emission state of an open container.
    /// </summary>
    private struct Frame
    {
        /// <summary>Whether the container is a mapping.</summary>
        public bool IsMapping;

        /// <summary>Whether the container is the document root.</summary>
        public bool IsRoot;

        /// <summary>Whether the container's lead has been emitted (or it has produced any entry).</summary>
        public bool Started;

        /// <summary>The indentation at which this container's entries are written.</summary>
        public int EntryIndent;

        /// <summary>The indentation at which this container's introducing lead is written.</summary>
        public int LeadIndent;

        /// <summary>The formatted key that introduces this container when its parent is a mapping.</summary>
        public string? LeadKey;

        /// <summary>Whether this container is introduced by a sequence dash.</summary>
        public bool LeadDash;

        /// <summary>For a mapping, the formatted key awaiting its value.</summary>
        public string? PendingKey;
    }
}
