// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessor{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Bodu.Text.Serialization;

/// <summary>
/// Reads and writes the value of one scalar member of type <typeparamref name="T" /> through typed delegates and the
/// type's <see cref="FlatScalarCodec{T}" />.
/// </summary>
/// <typeparam name="T">The member's declared type.</typeparam>
internal sealed class FlatMemberAccessor<T> : FlatMemberAccessor
{
    /// <summary>The getter, or <see langword="null" /> for a member that is not publicly readable.</summary>
    private readonly Func<object, T>? _getter;

    /// <summary>The setter, or <see langword="null" /> for a member that is not publicly writable.</summary>
    private readonly Action<object, T>? _setter;

    /// <summary>The codec of <typeparamref name="T" />.</summary>
    private readonly FlatScalarCodec<T> _codec;

    /// <summary>Whether the delegates call a property's accessors, user code whose exceptions reflection wraps.</summary>
    private readonly bool _wrapsExceptions;

    /// <summary>Whether <typeparamref name="T" /> is a value type other than a <see cref="Nullable{T}" />, whose default <see cref="IgnoreCondition.WhenWritingDefault" /> leaves out.</summary>
    private readonly bool _isNonNullableValueType;

    /// <summary>
    /// Initializes a new instance of the <see cref="FlatMemberAccessor{T}" /> class for a scalar member.
    /// </summary>
    /// <param name="member">The property or field, of type <typeparamref name="T" />.</param>
    /// <param name="kind">The scalar kind of <typeparamref name="T" />.</param>
    /// <param name="canRead">Whether the member is publicly readable, and so gets a getter.</param>
    /// <param name="canWrite">Whether the member is publicly writable, and so gets a setter.</param>
    [RequiresDynamicCode("A typed accessor is made of dynamic methods and generic types made at run time.")]
    [RequiresUnreferencedCode("A typed accessor calls a member's accessors, which trimming cannot statically determine.")]
    public FlatMemberAccessor(MemberInfo member, FlatScalarKind kind, bool canRead, bool canWrite)
    {
        _codec = FlatScalarCodecs.Get<T>(kind);
        _wrapsExceptions = member is PropertyInfo;
        _isNonNullableValueType = typeof(T).IsValueType && Nullable.GetUnderlyingType(typeof(T)) is null;
        _getter = canRead ? (Func<object, T>)EmitGetter(member, typeof(T), typeof(Func<object, T>)) : null;
        _setter = canWrite ? (Action<object, T>)EmitSetter(member, typeof(T), typeof(Action<object, T>)) : null;
    }

    /// <inheritdoc />
    internal override FlatFormatResult Format(object owner, IgnoreCondition condition, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text)
    {
        T value = GetValue(owner);
        if (IsSkipped(value, condition))
        {
            bytesWritten = 0;
            text = null;
            return FlatFormatResult.Skipped;
        }

        return _codec.Format(value, policy, utf8, out bytesWritten, out text);
    }

    /// <inheritdoc />
    internal override bool TrySetUtf8(object owner, ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy)
    {
        if (!_codec.TryParseUtf8(utf8, policy, out T value))
            return false;

        SetValue(owner, value);
        return true;
    }

    /// <inheritdoc />
    internal override bool TrySetChars(object owner, ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy)
    {
        if (!_codec.TryParse(text, policy, out T value))
            return false;

        SetValue(owner, value);
        return true;
    }

    /// <inheritdoc />
    internal override bool TrySetString(object owner, string text, InvariantScalarCodec.Policy policy)
    {
        if (!_codec.TryParse(text, policy, out T value))
            return false;

        SetValue(owner, value);
        return true;
    }

    /// <summary>
    /// Determines whether an ignore condition leaves a value out, as <see cref="FlatBinding.ShouldSkipOnWrite" />
    /// decides for the boxed value.
    /// </summary>
    /// <param name="value">The member's value.</param>
    /// <param name="condition">The member's ignore condition, or the options' default.</param>
    /// <returns><see langword="true" /> when the value is left out.</returns>
    private bool IsSkipped(T value, IgnoreCondition condition) =>
        condition switch
        {
            IgnoreCondition.Always => true,
            IgnoreCondition.WhenWritingNull => _codec.IsNull(value),
            IgnoreCondition.WhenWritingDefault => _codec.IsNull(value) || (_isNonNullableValueType && _codec.IsDefault(value)),
            _ => false,
        };

    /// <summary>
    /// Gets the member's value, wrapping an exception the member's getter throws as reflection wraps it.
    /// </summary>
    /// <param name="owner">The instance that holds the member.</param>
    /// <returns>The value.</returns>
    /// <exception cref="TargetInvocationException">Thrown when the member's getter throws.</exception>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Reflection wraps every exception a property's getter throws, and the typed getter wraps it in the same way.")]
    private T GetValue(object owner)
    {
        if (!_wrapsExceptions)
            return _getter!(owner);

        try
        {
            return _getter!(owner);
        }
        catch (Exception exception)
        {
            throw new TargetInvocationException(exception);
        }
    }

    /// <summary>
    /// Sets the member's value, wrapping an exception the member's setter throws as reflection wraps it.
    /// </summary>
    /// <param name="owner">The instance that holds the member.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="TargetInvocationException">Thrown when the member's setter throws.</exception>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Reflection wraps every exception a property's setter throws, and the typed setter wraps it in the same way.")]
    private void SetValue(object owner, T value)
    {
        if (!_wrapsExceptions)
        {
            _setter!(owner, value);
            return;
        }

        try
        {
            _setter!(owner, value);
        }
        catch (Exception exception)
        {
            throw new TargetInvocationException(exception);
        }
    }
}
