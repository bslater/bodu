// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumNameTable{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

#if BENCODE || TOML
using System.Buffers.Binary;
#endif
using System.Diagnostics.CodeAnalysis;
#if BENCODE || TOML
using System.Numerics;
#endif
using System.Reflection;
using System.Runtime.CompilerServices;
#if BENCODE || TOML
using System.Text;
#endif
using Bodu.Text.Serialization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Maps the members of an enumeration to and from the names a by-name enumeration converter reads and writes, as
/// System.Text.Json's <c>JsonStringEnumConverter</c> maps them.
/// </summary>
/// <typeparam name="T">The enumeration type.</typeparam>
/// <remarks>
/// <para>
/// Each member has a wire name: the name its <see cref="StringEnumMemberNameAttribute" /> configures, or else the name
/// the naming policy makes of its CLR name, or else its CLR name. A wire name binds only as written, in its own case. A
/// member without the attribute also binds by its CLR name, in any case, while a member the attribute renames binds by
/// its configured name alone.
/// </para>
/// <para>
/// Text that is not a whole wire name is read as a comma-separated list of names, each trimmed of white space, whose
/// members' values are combined, so a combination of flags binds with its names in any order. A trailing comma is
/// tolerated, but an empty name anywhere else is not, and the list holds names only: an integer binds, where the
/// converter allows integer values, only as the whole text.
/// </para>
/// <para>
/// On write a member is written by its wire name. Any other value is formatted as <see cref="Enum.ToString()" />
/// formats it, and when that is the comma-separated list of member names of a combination of defined flags, each CLR
/// name is replaced by its member's wire name, so the flags are written in the order the runtime lists them.
/// </para>
/// </remarks>
internal sealed class EnumNameTable<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>
    where T : struct, Enum
{
    /// <summary>The separator between the names of a combination of flags, as the runtime writes it.</summary>
    private const string FlagSeparator = ", ";

    /// <summary>Maps each wire name to its member's value, matched in its own case.</summary>
    private readonly Dictionary<string, T> _wireNameToValue = new(StringComparer.Ordinal);

    /// <summary>Maps the CLR name of each member without a configured name to its value, matched in any case.</summary>
    private readonly Dictionary<string, T> _clrNameToValue = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Maps each value to the wire name it is written as; the first member wins when several share a value.</summary>
    private readonly Dictionary<T, string> _valueToWireName = new();

    /// <summary>Maps each member's CLR name to its wire name, to rename the flags the runtime lists by CLR name.</summary>
    private readonly Dictionary<string, string> _clrNameToWireName = new(StringComparer.Ordinal);

#if BENCODE || TOML
    /// <summary>The UTF-8 encoding of each wire name matched on its bytes, grouped by hash bucket as <see cref="_utf8BucketStarts" /> delimits the buckets.</summary>
    private readonly byte[][] _utf8WireNames;

    /// <summary>The value of the member each entry of <see cref="_utf8WireNames" /> names, at the same index.</summary>
    private readonly T[] _utf8WireNameValues;

    /// <summary>The index in <see cref="_utf8WireNames" /> of the first name of each hash bucket, followed by the end of the last bucket.</summary>
    private readonly int[] _utf8BucketStarts;

    /// <summary>The mask that selects a hash bucket, one less than the number of buckets, which is a power of two.</summary>
    private readonly int _utf8BucketMask;
#endif

#if BENCODE
    /// <summary>Maps each value with a wire name to that name's UTF-8 encoding, as the writer encodes a string, unpaired surrogates replaced with U+FFFD.</summary>
    private readonly Dictionary<T, byte[]> _valueToUtf8WireName = new();
#elif TOML
    /// <summary>Maps each value with a wire name that holds no unpaired surrogate to that name and the basic string the writer encodes it to.</summary>
    private readonly Dictionary<T, (string Name, byte[] Encoded)> _valueToEncodedWireName = new();
#endif

    /// <summary>
    /// Initializes a new instance of the <see cref="EnumNameTable{T}" /> class.
    /// </summary>
    /// <param name="namingPolicy">
    /// The naming policy applied to member names, or <see langword="null" /> to use member names unchanged.
    /// </param>
    /// <remarks>
    /// The maps are built once, by reflecting over the public, static fields of <typeparamref name="T" />, resolving
    /// each member's wire name from its <see cref="StringEnumMemberNameAttribute" />, then the naming policy, and
    /// finally the CLR field name.
    /// </remarks>
    public EnumNameTable(NamingPolicy? namingPolicy)
    {
        foreach (FieldInfo field in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            string? configuredName = field.GetCustomAttribute<StringEnumMemberNameAttribute>()?.Name;
            string wireName = configuredName ?? namingPolicy?.ConvertName(field.Name) ?? field.Name;
            var value = (T)field.GetValue(null)!;

            _wireNameToValue[wireName] = value;
            _valueToWireName.TryAdd(value, wireName);
            _clrNameToWireName[field.Name] = wireName;
            if (configuredName is null)
                _clrNameToValue.TryAdd(field.Name, value);
        }

#if BENCODE || TOML
        // Built from the finished map, so that a wire name two members share names the member the map holds for it.
        BuildUtf8WireNames(_wireNameToValue, out _utf8WireNames, out _utf8WireNameValues, out _utf8BucketStarts);
        _utf8BucketMask = _utf8BucketStarts.Length - 2;
#endif

#if BENCODE
        foreach (KeyValuePair<T, string> entry in _valueToWireName)
            _valueToUtf8WireName.Add(entry.Key, Encoding.UTF8.GetBytes(entry.Value));
#elif TOML
        foreach (KeyValuePair<T, string> entry in _valueToWireName)
        {
            if (Writer.TomlTextEncoder.EncodeString(entry.Value) is { } encoded)
                _valueToEncodedWireName.Add(entry.Key, (entry.Value, encoded));
        }
#endif
    }

    /// <summary>
    /// Attempts to read text as a wire name, or as a comma-separated list of names whose members' values combine.
    /// </summary>
    /// <param name="text">The text to read.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the member the text names or the combination of the members
    /// its list names; otherwise, the default value.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="text" /> is a wire name, or a list each of whose names is a wire
    /// name or the CLR name of a member without a configured name; otherwise, <see langword="false" />.
    /// </returns>
    public bool TryParse(string text, out T value)
    {
        if (_wireNameToValue.TryGetValue(text, out value))
            return true;

        ulong bits = 0;
        var named = false;
        ReadOnlySpan<char> rest = text;
        while (true)
        {
            int separator = rest.IndexOf(',');
            ReadOnlySpan<char> name = (separator < 0 ? rest : rest[..separator]).Trim();
            if (name.IsEmpty)
            {
                // Only the name after a trailing comma may be empty, as JsonStringEnumConverter allows.
                if (separator >= 0 || !named)
                {
                    value = default;
                    return false;
                }

                break;
            }

            string key = name.Length == text.Length ? text : name.ToString();
            if (!_wireNameToValue.TryGetValue(key, out T member) && !_clrNameToValue.TryGetValue(key, out member))
            {
                value = default;
                return false;
            }

            bits |= ToBits(member);
            named = true;
            if (separator < 0)
                break;

            rest = rest[(separator + 1)..];
        }

        value = FromBits(bits);
        return true;
    }

#if BENCODE || TOML
    /// <summary>
    /// Attempts to read the UTF-8 encoding of text as a whole wire name, in that name's own case, without decoding it.
    /// </summary>
    /// <param name="utf8Text">The UTF-8 bytes of the text to read.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the member the text names; otherwise, the default value.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="utf8Text" /> is the UTF-8 encoding of a wire name; otherwise,
    /// <see langword="false" />, when the decoded text may still be read by <see cref="TryParse(string, out T)" />.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A match returns the member that <see cref="TryParse(string, out T)" /> returns for the text the bytes decode to,
    /// since it looks a whole wire name up before anything else, in that name's own case. Every other reading, a CLR
    /// name in another case, a list of names or an integer, is left to the decoded text.
    /// </para>
    /// <para>
    /// The bytes match only the UTF-8 encoding of a wire name, which is valid UTF-8, so bytes that are not valid UTF-8
    /// never match, whatever they decode to. A wire name that holds a lone surrogate is not matched here at all: it
    /// encodes to bytes that decode to other text, which the lookup of the decoded text would not find.
    /// </para>
    /// </remarks>
    public bool TryParseWireName(ReadOnlySpan<byte> utf8Text, out T value)
    {
        int bucket = Bucket(utf8Text, _utf8BucketMask);
        for (int i = _utf8BucketStarts[bucket]; i < _utf8BucketStarts[bucket + 1]; i++)
        {
            if (utf8Text.SequenceEqual(_utf8WireNames[i]))
            {
                value = _utf8WireNameValues[i];
                return true;
            }
        }

        value = default;
        return false;
    }
#endif

    /// <summary>
    /// Attempts to format a value by the wire names of the member it is, or of the flags it combines.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="text">
    /// When this method returns <see langword="true" />, the value's wire name or the comma-separated wire names of its
    /// flags; otherwise, the value's decimal text, as the runtime formats it.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is a member or a combination of defined flags; otherwise,
    /// <see langword="false" />.
    /// </returns>
    public bool TryFormat(T value, out string text)
    {
        if (_valueToWireName.TryGetValue(value, out string? name))
        {
            text = name;
            return true;
        }

        // The runtime formats a value that is neither a member nor a combination of defined flags as its decimal text,
        // and a combination of flags as its members' CLR names.
        text = value.ToString();
        if (EnumIntegerConversion.ContainsIntegerText(text))
            return false;

        string[] names = text.Split(FlagSeparator);
        for (var i = 0; i < names.Length; i++)
            names[i] = _clrNameToWireName[names[i]];

        text = string.Join(FlagSeparator, names);
        return true;
    }

#if BENCODE
    /// <summary>
    /// Attempts to get the UTF-8 encoding of the wire name a member is written by.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="utf8WireName">
    /// When this method returns <see langword="true" />, the UTF-8 encoding of the wire name
    /// <see cref="TryFormat(T, out string)" /> gives the value, encoded as the writer encodes a string, with U+FFFD in
    /// place of an unpaired surrogate; otherwise, <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is a member; otherwise, <see langword="false" />, when
    /// <see cref="TryFormat(T, out string)" /> formats it as a combination of flags or its decimal text.
    /// </returns>
    /// <remarks>
    /// The encodings are made once, so a member is written without encoding its name again.
    /// </remarks>
    public bool TryGetUtf8WireName(T value, [NotNullWhen(true)] out byte[]? utf8WireName) =>
        _valueToUtf8WireName.TryGetValue(value, out utf8WireName);
#elif TOML
    /// <summary>
    /// Attempts to get the wire name a member is written by, with the basic string the writer encodes it to.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="wireName">
    /// When this method returns <see langword="true" />, the wire name <see cref="TryFormat(T, out string)" /> gives
    /// the value; otherwise, <see langword="null" />.
    /// </param>
    /// <param name="encoded">
    /// When this method returns <see langword="true" />, the bytes the writer writes for <paramref name="wireName" />,
    /// quotes included; otherwise, <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is a member whose wire name holds no unpaired surrogate;
    /// otherwise, <see langword="false" />, when <see cref="TryFormat(T, out string)" /> formats it as a combination of
    /// flags or its decimal text, or gives a name the writer rejects.
    /// </returns>
    /// <remarks>
    /// The encodings are made once, so a member is written without checking or encoding its name again.
    /// </remarks>
    public bool TryGetEncodedWireName(T value, [NotNullWhen(true)] out string? wireName, [NotNullWhen(true)] out byte[]? encoded)
    {
        if (_valueToEncodedWireName.TryGetValue(value, out (string Name, byte[] Encoded) entry))
        {
            wireName = entry.Name;
            encoded = entry.Encoded;
            return true;
        }

        wireName = null;
        encoded = null;
        return false;
    }
#endif

#if BENCODE || TOML
    /// <summary>
    /// Builds the hash table of the UTF-8 wire names that <see cref="TryParseWireName(ReadOnlySpan{byte}, out T)" />
    /// matches.
    /// </summary>
    /// <param name="wireNameToValue">The finished map of each wire name to its member's value.</param>
    /// <param name="names">When this method returns, the UTF-8 wire names, grouped by bucket.</param>
    /// <param name="values">When this method returns, the value each name in <paramref name="names" /> maps to.</param>
    /// <param name="bucketStarts">
    /// When this method returns, the index of the first name of each bucket, followed by the end of the last bucket.
    /// </param>
    /// <remarks>
    /// A wire name enters the table only when its UTF-8 encoding decodes back to it, which excludes a name holding a
    /// lone surrogate. Distinct names that survive the round trip have distinct encodings, so no two entries share
    /// their bytes. The table has a power of two buckets, at least one and at least as many as names.
    /// </remarks>
    private static void BuildUtf8WireNames(Dictionary<string, T> wireNameToValue, out byte[][] names, out T[] values, out int[] bucketStarts)
    {
        List<KeyValuePair<byte[], T>> entries = new(wireNameToValue.Count);
        foreach (KeyValuePair<string, T> entry in wireNameToValue)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(entry.Key);
            if (string.Equals(Encoding.UTF8.GetString(utf8), entry.Key, StringComparison.Ordinal))
                entries.Add(new KeyValuePair<byte[], T>(utf8, entry.Value));
        }

        int bucketCount = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(entries.Count, 1));
        int mask = bucketCount - 1;
        bucketStarts = new int[bucketCount + 1];
        foreach (KeyValuePair<byte[], T> entry in entries)
            bucketStarts[Bucket(entry.Key, mask) + 1]++;

        for (int i = 1; i <= bucketCount; i++)
            bucketStarts[i] += bucketStarts[i - 1];

        names = new byte[entries.Count][];
        values = new T[entries.Count];
        int[] next = bucketStarts[..bucketCount];
        foreach (KeyValuePair<byte[], T> entry in entries)
        {
            int slot = next[Bucket(entry.Key, mask)]++;
            names[slot] = entry.Key;
            values[slot] = entry.Value;
        }
    }

    /// <summary>
    /// Returns the hash bucket of UTF-8 text, from its length and its first and last four bytes.
    /// </summary>
    /// <param name="utf8Text">The UTF-8 text.</param>
    /// <param name="mask">The mask that selects a bucket, one less than the power of two buckets.</param>
    /// <returns>The bucket, from zero to <paramref name="mask" />.</returns>
    /// <remarks>
    /// The names of one enumeration nearly always differ in their length or in their first or last four bytes, so the
    /// hash reads no more than those, whatever the text's length; names that share a bucket are told apart by
    /// comparison. Text shorter than four bytes is hashed whole.
    /// </remarks>
    private static int Bucket(ReadOnlySpan<byte> utf8Text, int mask)
    {
        ulong key;
        if (utf8Text.Length >= sizeof(uint))
        {
            key = ((ulong)BinaryPrimitives.ReadUInt32LittleEndian(utf8Text) << 32)
                | BinaryPrimitives.ReadUInt32LittleEndian(utf8Text[^sizeof(uint)..]);
        }
        else
        {
            key = 0;
            foreach (byte b in utf8Text)
                key = (key << 8) | b;
        }

        // A multiplication by the 64-bit golden ratio spreads every bit of the key into the high half of the product,
        // whose low bits pick the bucket.
        return (int)(((key ^ (uint)utf8Text.Length) * 0x9E3779B97F4A7C15UL) >> 32) & mask;
    }
#endif

    /// <summary>
    /// Returns the bits of an enumeration value, zero-extended to 64 bits, so that the values of several members
    /// combine.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value's underlying bits.</returns>
    private static ulong ToBits(T value) => Unsafe.SizeOf<T>() switch
    {
        1 => Unsafe.As<T, byte>(ref value),
        2 => Unsafe.As<T, ushort>(ref value),
        4 => Unsafe.As<T, uint>(ref value),
        _ => Unsafe.As<T, ulong>(ref value),
    };

    /// <summary>
    /// Returns the enumeration value whose underlying bits are the low bits of a combination built by
    /// <see cref="ToBits(T)" />.
    /// </summary>
    /// <param name="bits">The combined bits.</param>
    /// <returns>The value with those bits.</returns>
    private static T FromBits(ulong bits)
    {
        switch (Unsafe.SizeOf<T>())
        {
            case 1:
                var bits8 = (byte)bits;
                return Unsafe.As<byte, T>(ref bits8);

            case 2:
                var bits16 = (ushort)bits;
                return Unsafe.As<ushort, T>(ref bits16);

            case 4:
                var bits32 = (uint)bits;
                return Unsafe.As<uint, T>(ref bits32);

            default:
                return Unsafe.As<ulong, T>(ref bits);
        }
    }
}
