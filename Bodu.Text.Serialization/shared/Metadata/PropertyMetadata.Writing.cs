// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.Writing.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
using System.Reflection;
using System.Runtime.CompilerServices;
using Bodu.Text.Bencode.Writer;
#elif YAML
using Bodu.Text.Yaml.Writer;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Metadata;
#endif

// The member's key encoded once for the format's writer, and what a writer needs to know about reading the member.
internal sealed partial class PropertyMetadata
{
#if BENCODE
    /// <summary>The member's key as the writer writes it, or <see langword="null" /> until the member is first written.</summary>
    private BencodeEncodedKey? _encodedKey;

    /// <summary>
    /// Gets the member's key as the writer writes it - the wire name's length prefix and UTF-8 bytes - encoded on the
    /// member's first write and copied on every write after it.
    /// </summary>
    /// <value>The encoded key.</value>
    /// <remarks>
    /// The bytes are those the writer encodes <see cref="WireName" /> as, an unpaired surrogate included, so writing
    /// the encoded key writes exactly what writing the name would. Concurrent first writes may each encode it; every
    /// encoding is the same.
    /// </remarks>
    internal BencodeEncodedKey EncodedKey => _encodedKey ??= new BencodeEncodedKey(WireName);

    /// <summary>
    /// Gets a value indicating whether reading the member runs no code of the caller's: the member is a field, or a
    /// property whose getter the compiler generated and that no derived type can override.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when the member is read without running code of the caller's; otherwise
    /// <see langword="false" />.
    /// </value>
    /// <remarks>
    /// A compiler-generated getter of an auto-implemented property only returns its backing field. A virtual one may be
    /// overridden by the runtime type of an instance, whose override is the caller's code, so only a getter that is not
    /// virtual, or is sealed, qualifies.
    /// </remarks>
    internal bool IsReadWithoutCallerCode =>
        _field is not null
            || (_property!.GetMethod is { } getter
                && (!getter.IsVirtual || getter.IsFinal)
                && getter.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false));
#elif YAML
    /// <summary>The marker <see cref="_encodedKey" /> holds once the member's wire name was found to have no encoded form.</summary>
    private static readonly object s_noEncodedKey = new();

    /// <summary>The member's key formatted once as the writer writes it, <see cref="s_noEncodedKey" /> when the wire name has no encoded form, or <see langword="null" /> until the member is first written.</summary>
    private object? _encodedKey;

    /// <summary>
    /// Gets the member's key formatted once as the writer writes it, plain or double-quoted, with that form's UTF-8
    /// bytes, or <see langword="null" /> when the wire name holds an unpaired surrogate, which the writer rejects.
    /// </summary>
    /// <value>The encoded key, or <see langword="null" />.</value>
    /// <remarks>
    /// The form depends on the wire name alone, so writing the encoded key writes exactly what writing the name would.
    /// A member without one writes its name, and so fails as it always has. Concurrent first writes may each format it;
    /// every form is the same.
    /// </remarks>
    internal YamlEncodedKey? EncodedKey => (_encodedKey ??= (object?)YamlEncodedKey.TryCreate(WireName) ?? s_noEncodedKey) as YamlEncodedKey;
#endif
}
