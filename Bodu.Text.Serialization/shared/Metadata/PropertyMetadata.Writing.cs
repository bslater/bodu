// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PropertyMetadata.Writing.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE
using System.Reflection;
using System.Runtime.CompilerServices;
using Bodu.Text.Bencode.Writer;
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
#endif
}
