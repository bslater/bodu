// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts an enumeration to and from a YAML scalar, honoring a naming policy and any per-member
/// <see cref="StringEnumMemberNameAttribute" />: names are matched as System.Text.Json's <c>JsonStringEnumConverter</c>
/// matches them, integer scalars map through the enumeration's underlying value, and writing emits the member's name
/// or, for the default enum handling, the numeric value per <see cref="YamlSerializerOptions.WriteEnumsAsStrings" />. A
/// null scalar reads as the type default.
/// </summary>
/// <typeparam name="T">The enumeration type.</typeparam>
/// <remarks>
/// <para>
/// Names are mapped through <see cref="EnumNameTable{T}" />. On write a member is emitted as its wire name, and a
/// combination of defined flags as the comma-separated wire names of its flags, in the order the runtime lists them;
/// any other value, an undefined value or a flags value with an undefined bit, is emitted as its decimal text. With
/// <see cref="YamlSerializerOptions.WriteEnumsAsStrings" /> off, the default enum handling writes the underlying value
/// instead, through <see cref="EnumIntegerConversion.WriteInteger{T}(ref Utf8YamlWriter, T)" />, which writes a value
/// of an enumeration based on <see cref="ulong" /> above <see cref="long.MaxValue" /> as its plain invariant text, as a
/// <see cref="ulong" /> member is written. A converter that <see cref="YamlStringEnumConverter" /> or
/// <see cref="YamlStringEnumConverter{TEnum}" /> produces sets <see cref="_alwaysWriteNames" /> and writes names
/// whatever the option says, as System.Text.Json's <c>JsonStringEnumConverter</c> does.
/// </para>
/// <para>
/// On read a scalar, as <see cref="ScalarCoercion.ReaderScalarText(ref Utf8YamlReader)" /> gives its text, binds when
/// it is a wire name, in that name's own case, or a comma-separated list of names, in any order, each of which is a
/// wire name or the CLR name, in any case, of a member that <see cref="StringEnumMemberNameAttribute" /> does not
/// rename. An integer scalar maps through the underlying value, by way of
/// <see cref="EnumIntegerConversion.ReadInteger{T}(ref Utf8YamlReader)" />, so one outside the range of the
/// enumeration's underlying type throws <see cref="YamlSerializationException" /> rather than being narrowed into that
/// type, and a scalar whose whole text is an integer, such as a quoted <c>"2"</c>, binds as the value it holds. An
/// integer inside a list never binds, and a float scalar, even an integral one such as <c>2.0</c>, never binds, as
/// <c>JsonStringEnumConverter</c> never binds a number that is not an integer.
/// </para>
/// <para>
/// When <see cref="_allowIntegerValues" /> is <see langword="false" /> an integer scalar is rejected rather than mapped
/// through the underlying value, with a message that integer values are not allowed, whether or not the integer is the
/// value of a defined member, and so is any other scalar that is not a name and holds an integer in any of its
/// comma-separated parts, as <see cref="EnumIntegerConversion.ContainsIntegerText(ReadOnlySpan{char})" /> determines: a
/// quoted <c>"2"</c>, <c>!!str 2</c>, a plain integer beyond the 64-bit range, which YAML resolves as a string, or a
/// list such as <c>Read, 2</c>, as System.Text.Json's <c>JsonStringEnumConverter</c> rejects a numeric string from .NET
/// 9. A wire name that is an integer's text, given through <see cref="StringEnumMemberNameAttribute" />, still binds
/// its member. Nor is a value written by name as its decimal text, which the converter would then reject on read: a
/// value that is neither a member nor a combination of defined flags throws <see cref="YamlSerializationException" />
/// on write, as <c>JsonStringEnumConverter</c> refuses to write it when integers are not allowed.
/// </para>
/// <para>
/// The keys of a dictionary keyed by <typeparamref name="T" /> are read and written by the same names and the same rule
/// for integer values, through <see cref="IEnumKeyConverter{T}" />, as System.Text.Json's enum converter reads and
/// writes property names: a key is always written by name, whatever
/// <see cref="YamlSerializerOptions.WriteEnumsAsStrings" /> says, and a key whose value has no name is written as its
/// decimal text whatever the rule for integer values says.
/// </para>
/// </remarks>
internal sealed class EnumConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>
    : YamlConverter<T>, IEnumKeyConverter<T>
    where T : struct, Enum
{
    /// <summary>The largest member value, as its bits, for which members are looked up by value in <see cref="_memberScalarsByValue" />.</summary>
    private const ulong MaxMemberValueIndexed = 63;

    /// <summary>The longest wire name, in UTF-8 bytes, that <see cref="_utf8WireNames" /> holds.</summary>
    private const int MaxUtf8WireNameLength = 64;

    /// <summary>The naming policy applied to member names, or <see langword="null" /> to use member names unchanged.</summary>
    private readonly NamingPolicy? _namingPolicy;

    /// <summary>Whether integer values are allowed: read from an integer scalar or a scalar whose text is one, and written as the decimal text of a value with no name.</summary>
    private readonly bool _allowIntegerValues;

    /// <summary>Whether a value is written by name whatever <see cref="YamlSerializerOptions.WriteEnumsAsStrings" /> says, as the string enum converters write it.</summary>
    private readonly bool _alwaysWriteNames;

    /// <summary>The members' wire names, and the CLR names that also bind, in both directions.</summary>
    private readonly EnumNameTable<T> _names;

    /// <summary>Reads and writes the keys of a dictionary keyed by <typeparamref name="T" />.</summary>
    private readonly EnumKeyConverter<T> _keys;

    /// <summary>The scalar each member is written as by name, its wire name formatted once as <see cref="Utf8YamlWriter.WriteString(string)" /> formats it, with the scalar's UTF-8 bytes; a member whose wire name holds an unpaired surrogate has none, and is written through <see cref="Utf8YamlWriter.WriteString(string)" />, which rejects it.</summary>
    private readonly Dictionary<T, YamlEncodedKey> _memberScalars = [];

    /// <summary>The scalars of <see cref="_memberScalars" /> at the index of each member's value, when no member's value exceeds <see cref="MaxMemberValueIndexed" />; otherwise <see langword="null" />, and the scalars are looked up in the dictionary.</summary>
    private readonly YamlEncodedKey?[]? _memberScalarsByValue;

    /// <summary>The UTF-8 bytes of the members' wire names, of at most <see cref="MaxUtf8WireNameLength" /> bytes, that decode back to the name, in order of length.</summary>
    private readonly byte[][] _utf8WireNames;

    /// <summary>The value each wire name of <see cref="_utf8WireNames" /> binds, at the same index.</summary>
    private readonly T[] _utf8WireNameValues;

    /// <summary>The index in <see cref="_utf8WireNames" /> of the first name of each length in bytes, with one more entry that ends the last length.</summary>
    private readonly int[] _utf8WireNameStarts;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnumConverter{T}" /> class that applies no naming policy, accepts
    /// integer scalars on read, and writes names or integers as
    /// <see cref="YamlSerializerOptions.WriteEnumsAsStrings" /> says, as the default enum handling does.
    /// </summary>
    public EnumConverter()
        : this(namingPolicy: null, allowIntegerValues: true, alwaysWriteNames: false)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EnumConverter{T}" /> class.
    /// </summary>
    /// <param name="namingPolicy">
    /// The naming policy applied to member names, or <see langword="null" /> to use member names unchanged.
    /// </param>
    /// <param name="allowIntegerValues">
    /// Whether integer values are allowed: read from an integer scalar or a scalar whose text is one, and written as
    /// the decimal text of a value that is neither a member nor a combination of flags.
    /// </param>
    /// <param name="alwaysWriteNames">
    /// Whether values are written by name whatever <see cref="YamlSerializerOptions.WriteEnumsAsStrings" /> says, as
    /// the converters the string enum converter factories produce write them; <see langword="false" /> for the default
    /// enum handling, which writes integers when that option is off.
    /// </param>
    /// <remarks>
    /// The name maps are built once at construction by reflecting over the public, static fields of
    /// <typeparamref name="T" />, resolving each member's wire name from its
    /// <see cref="StringEnumMemberNameAttribute" />, then the naming policy, and finally the CLR field name.
    /// </remarks>
    public EnumConverter(NamingPolicy? namingPolicy, bool allowIntegerValues, bool alwaysWriteNames)
    {
        _namingPolicy = namingPolicy;
        _allowIntegerValues = allowIntegerValues;
        _alwaysWriteNames = alwaysWriteNames;
        _names = new EnumNameTable<T>(namingPolicy);
        _keys = new EnumKeyConverter<T>(_names, allowIntegerValues);

        var wireNames = new List<KeyValuePair<byte[], T>>();
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (T member in Enum.GetValues<T>())
        {
            if (!_names.TryFormat(member, out string name))
                continue;

            if (YamlEncodedKey.TryCreate(name) is { } scalar)
                _memberScalars[member] = scalar;

            // A wire name binds the value the name table holds for it, which a later member sharing the name decides.
            byte[] utf8 = Encoding.UTF8.GetBytes(name);
            if (named.Add(name)
                && utf8.Length <= MaxUtf8WireNameLength
                && string.Equals(Encoding.UTF8.GetString(utf8), name, StringComparison.Ordinal)
                && _names.TryParse(name, out T bound))
            {
                wireNames.Add(new KeyValuePair<byte[], T>(utf8, bound));
            }
        }

        _memberScalarsByValue = IndexScalarsByValue(_memberScalars);
        IndexWireNames(wireNames, out _utf8WireNames, out _utf8WireNameValues, out _utf8WireNameStarts);
    }

    /// <inheritdoc />
    public override T Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
    {
        if (reader.TokenType == YamlTokenType.Null)
            return default;

        if (reader.TokenType == YamlTokenType.Integer)
        {
            if (_allowIntegerValues)
                return EnumIntegerConversion.ReadInteger<T>(ref reader);

            throw IntegerNotAllowed(reader.GetInt64().ToString(CultureInfo.InvariantCulture));
        }

        if (reader.TokenType == YamlTokenType.Float)
        {
            throw new YamlSerializationException(string.Format(
                CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_EnumFloatNotAllowed, typeof(T)));
        }

        // A string whose UTF-8 bytes are a wire name's decodes to that name, which binds as the name table binds the text,
        // so it is bound without being decoded.
        if (reader.TryGetStringUtf8(out ReadOnlySpan<byte> utf8) && TryReadWireName(utf8, out T member))
            return member;

        string text = ScalarCoercion.ReaderScalarText(ref reader);
        if (_names.TryParse(text, out T named))
            return named;

        if (EnumIntegerConversion.IsIntegerText(text) && _allowIntegerValues)
        {
            return Enum.TryParse(text, out T parsed)
                ? parsed
                : throw ValueNotFound(text);
        }

        if (!_allowIntegerValues && EnumIntegerConversion.ContainsIntegerText(text))
            throw IntegerNotAllowed(text);

        throw ValueNotFound(text);
    }

    /// <inheritdoc />
    public override void Write(Utf8YamlWriter writer, T value, YamlSerializerOptions options)
    {
        if (!_alwaysWriteNames && !options.WriteEnumsAsStrings)
        {
            EnumIntegerConversion.WriteInteger(ref writer, value);
            return;
        }

        // A member is written as the scalar its wire name was formatted as once, which is the scalar WriteString would
        // format the name as, from that scalar's UTF-8 bytes.
        if (TryGetMemberScalar(value, out YamlEncodedKey? scalar))
        {
            writer.WriteFormattedString(scalar.Utf8, scalar.Scalar.Length);
            return;
        }

        // A value that is neither a member nor a combination of defined flags has only its decimal text, which this
        // converter would reject on read when it does not allow integer values.
        if (!_names.TryFormat(value, out string text) && !_allowIntegerValues)
        {
            throw new YamlSerializationException(string.Format(
                CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_EnumValueNotWritable, text, typeof(T)));
        }

        writer.WriteString(text);
    }

    /// <summary>
    /// Arranges the members' scalars by value, when every member's value is small enough to index an array.
    /// </summary>
    /// <param name="scalars">The scalar of each member that has one.</param>
    /// <returns>
    /// The scalars at the index of their members' values, <see langword="null" /> where a value has none; or
    /// <see langword="null" /> when a member's value exceeds <see cref="MaxMemberValueIndexed" />.
    /// </returns>
    private static YamlEncodedKey?[]? IndexScalarsByValue(Dictionary<T, YamlEncodedKey> scalars)
    {
        ulong largest = 0;
        foreach (T member in Enum.GetValues<T>())
        {
            ulong bits = ToBits(member);
            if (bits > MaxMemberValueIndexed)
                return null;

            largest = Math.Max(largest, bits);
        }

        var byValue = new YamlEncodedKey?[largest + 1];
        foreach (KeyValuePair<T, YamlEncodedKey> entry in scalars)
            byValue[ToBits(entry.Key)] = entry.Value;

        return byValue;
    }

    /// <summary>
    /// Arranges the wire names' UTF-8 bytes in order of length, with the index of the first name of each length.
    /// </summary>
    /// <param name="wireNames">The UTF-8 bytes of each wire name, with the value it binds.</param>
    /// <param name="names">When this method returns, the names in order of length.</param>
    /// <param name="values">When this method returns, the value each name binds, at the name's index.</param>
    /// <param name="starts">
    /// When this method returns, the index of the first name of each length, with one more entry that ends the last.
    /// </param>
    private static void IndexWireNames(List<KeyValuePair<byte[], T>> wireNames, out byte[][] names, out T[] values, out int[] starts)
    {
        wireNames.Sort(static (left, right) => left.Key.Length.CompareTo(right.Key.Length));
        int longest = wireNames.Count == 0 ? -1 : wireNames[^1].Key.Length;
        names = new byte[wireNames.Count][];
        values = new T[wireNames.Count];
        starts = new int[longest + 2];
        for (int i = 0; i < wireNames.Count; i++)
        {
            names[i] = wireNames[i].Key;
            values[i] = wireNames[i].Value;
            starts[wireNames[i].Key.Length + 1] = i + 1;
        }

        // A length no name has starts where the shorter names end.
        for (int length = 1; length < starts.Length; length++)
            starts[length] = Math.Max(starts[length], starts[length - 1]);
    }

    /// <summary>
    /// Gets the value of <typeparamref name="T" /> as the bits of its underlying type, widened without sign extension.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value's bits.</returns>
    private static ulong ToBits(T value) => Unsafe.SizeOf<T>() switch
    {
        1 => Unsafe.As<T, byte>(ref value),
        2 => Unsafe.As<T, ushort>(ref value),
        4 => Unsafe.As<T, uint>(ref value),
        _ => Unsafe.As<T, ulong>(ref value),
    };

    /// <summary>
    /// Gets the scalar a member is written as by name.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="scalar">
    /// When this method returns <see langword="true" />, the scalar the member's wire name was formatted as.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> is a member with a scalar; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// When the scalars are indexed by value, a value past the index is no member, since every member's value is within
    /// it.
    /// </remarks>
    private bool TryGetMemberScalar(T value, [NotNullWhen(true)] out YamlEncodedKey? scalar)
    {
        if (_memberScalarsByValue is not { } byValue)
            return _memberScalars.TryGetValue(value, out scalar);

        ulong bits = ToBits(value);
        scalar = bits < (ulong)byValue.Length ? byValue[bits] : null;
        return scalar is not null;
    }

    /// <summary>
    /// Attempts to bind a string scalar's UTF-8 bytes as a wire name, without decoding them.
    /// </summary>
    /// <param name="utf8">The scalar's UTF-8 bytes.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value the wire name binds.</param>
    /// <returns>
    /// <see langword="true" /> when the bytes are those of a wire name in <see cref="_utf8WireNames" />; otherwise
    /// <see langword="false" />, when the text is bound as it always was.
    /// </returns>
    private bool TryReadWireName(ReadOnlySpan<byte> utf8, out T value)
    {
        int[] starts = _utf8WireNameStarts;
        if ((uint)utf8.Length < (uint)(starts.Length - 1))
        {
            for (int i = starts[utf8.Length]; i < starts[utf8.Length + 1]; i++)
            {
                if (utf8.SequenceEqual(_utf8WireNames[i]))
                {
                    value = _utf8WireNameValues[i];
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Creates the exception reporting that a scalar is, or holds, an integer, which this converter does not allow.
    /// </summary>
    /// <param name="text">The scalar's text: the integer's invariant text, or the text that holds an integer.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// An integer scalar and a scalar whose text holds an integer report the same message, since both are rejected
    /// because integer values are not allowed, whether or not the integer is the value of a defined member.
    /// </remarks>
    private static YamlSerializationException IntegerNotAllowed(string text) =>
        new(string.Format(
            CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_EnumIntegerNotAllowed, text, typeof(T)));

    /// <summary>
    /// Creates the exception reporting that a scalar's text is neither a name, a list of names, nor an integer this
    /// converter reads.
    /// </summary>
    /// <param name="text">The scalar's text.</param>
    /// <returns>The exception to throw.</returns>
    private static YamlSerializationException ValueNotFound(string text) =>
        new(string.Format(
            CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_EnumValueNotFound, text, typeof(T)));

    /// <inheritdoc />
    bool IEnumKeyConverter<T>.TryReadKey(string text, out T value) =>
        _keys.TryReadKey(text, out value);

    /// <inheritdoc />
    string IEnumKeyConverter<T>.WriteKey(T value) =>
        _keys.WriteKey(value);

    /// <inheritdoc />
    internal override bool WritesScalar => true;
}
