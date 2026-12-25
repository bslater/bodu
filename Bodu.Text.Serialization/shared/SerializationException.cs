// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SerializationException.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if TOML
namespace Bodu.Text.Toml;

/// <summary>
/// The exception thrown when a value cannot be bound to or from a TOML document during serialization - for example a
/// type mismatch, a missing required member, or a value TOML cannot represent.
/// </summary>
/// <remarks>
/// This exception reports a binding-level failure and is distinct from <see cref="TomlFormatException" />, which
/// reports that the source text was not well-formed TOML. When the failure can be traced to a member, the
/// <see cref="Path" /> carries the dotted path to it; when it can be traced to a position in the source, the
/// <see cref="Offset" />, <see cref="LineNumber" />, and <see cref="ColumnNumber" /> carry the position.
/// </remarks>
public sealed class TomlSerializationException
    : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TomlSerializationException" /> class.
    /// </summary>
    public TomlSerializationException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlSerializationException" /> class with the specified message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public TomlSerializationException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlSerializationException" /> class with the specified message and
    /// a reference to the inner exception that caused it.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that caused the current exception.</param>
    public TomlSerializationException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlSerializationException" /> class with the specified message and
    /// source offset.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="offset">The byte offset into the source at which the error was detected.</param>
    public TomlSerializationException(string message, int offset)
        : base(message)
    {
        Offset = offset;
    }
#elif YAML
namespace Bodu.Text.Yaml;

/// <summary>
/// The exception thrown when a value cannot be bound to or from a YAML document during serialization - for example a
/// type mismatch, a missing required member, or a value YAML cannot represent.
/// </summary>
/// <remarks>
/// This exception reports a binding-level failure and is distinct from <see cref="YamlFormatException" />, which
/// reports that the source text was not well-formed YAML. When the failure can be traced to a member, the
/// <see cref="Path" /> carries the dotted path to it; when it can be traced to a position in the source, the
/// <see cref="Offset" />, <see cref="LineNumber" />, and <see cref="ColumnNumber" /> carry the position.
/// </remarks>
public sealed class YamlSerializationException
    : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YamlSerializationException" /> class.
    /// </summary>
    public YamlSerializationException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlSerializationException" /> class with the specified message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public YamlSerializationException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlSerializationException" /> class with the specified message and
    /// a reference to the inner exception that caused it.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that caused the current exception.</param>
    public YamlSerializationException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlSerializationException" /> class with the specified message and
    /// source offset.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="offset">The byte offset into the source at which the error was detected.</param>
    public YamlSerializationException(string message, int offset)
        : base(message)
    {
        Offset = offset;
    }
#endif

    /// <summary>
    /// Gets the byte offset into the source at which the error was detected, when available.
    /// </summary>
    /// <value>The byte offset, or <see langword="null" /> when the failure has no associated position.</value>
    public int? Offset { get; internal set; }

    /// <summary>
    /// Gets the 1-based line number in the source at which the error was detected, when available.
    /// </summary>
    /// <value>The line number, or <see langword="null" /> when the failure has no associated position.</value>
    public int? LineNumber { get; internal set; }

    /// <summary>
    /// Gets the 1-based column number, in UTF-8 bytes from the start of the line, at which the error was detected, when
    /// available.
    /// </summary>
    /// <value>The column number, or <see langword="null" /> when the failure has no associated position.</value>
    public int? ColumnNumber { get; internal set; }

    /// <summary>
    /// Gets the dotted path to the member whose binding failed, for example <c>server.endpoints[0].timeout</c>, when
    /// available.
    /// </summary>
    /// <value>The member path, or <see langword="null" /> when the failure is not associated with a member.</value>
    public string? Path { get; internal set; }

    /// <summary>
    /// Prepends a path segment to an existing member path, joining a key segment with a dot and an index segment (which
    /// already begins with <c>[</c>) directly.
    /// </summary>
    /// <param name="segment">
    /// The parent segment to prepend, a member or container key, or an index of the form <c>[i]</c>.
    /// </param>
    /// <param name="childPath">The already-accumulated child path, or <see langword="null" /> when none.</param>
    /// <returns>The combined path.</returns>
    internal static string CombinePath(string segment, string? childPath)
    {
        if (string.IsNullOrEmpty(childPath))
            return segment;

        return childPath[0] == '[' ? segment + childPath : segment + "." + childPath;
    }

    /// <summary>
    /// Prepends the segment of a container to the member path as the exception passes the container.
    /// </summary>
    /// <param name="segment">The key or index, of the form <c>[i]</c>, of the value inside the container.</param>
    /// <returns>
    /// Always <see langword="false" />, so that an exception filter that calls this method handles nothing.
    /// </returns>
    /// <remarks>
    /// Each container calls this from an exception filter rather than catching the exception and throwing it again. The
    /// frames of every level stay on the stack while a rethrow is dispatched, so a failure near the depth limit would
    /// need several times the stack that reading the document does, whereas filters all run in one pass over it.
    /// </remarks>
    internal bool PrependPath(string segment)
    {
        Path = CombinePath(segment, Path);
        return false;
    }
}
