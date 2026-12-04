// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Serialization;

/// <summary>
/// Reads and writes the value of one scalar member through delegates typed as the member's type, converting it with the
/// member's <see cref="FlatScalarCodec{T}" />, so that no value is boxed and no scalar passes through a string it does
/// not need.
/// </summary>
/// <remarks>
/// <para>
/// The delegates are dynamic methods that call the member's accessor or load and store its field directly, on the
/// instance itself or, for a structure, on the boxed copy in place, as
/// <see cref="PropertyInfo.SetValue(object, object)" /> does. An exception the member's own accessor throws is wrapped
/// in a <see cref="TargetInvocationException" />, as reflection wraps it, so a failing accessor fails as it did before.
/// </para>
/// <para>
/// An accessor is immutable, so one instance serves every call and thread. A member has none where the runtime cannot
/// generate code, or the accessor cannot be made for it, and is then read and written through reflection, boxed.
/// </para>
/// </remarks>
internal abstract class FlatMemberAccessor
{
    /// <summary>The length of the UTF-8 buffer a caller passes to <see cref="Format" />, which holds the text of every number, date, time and identifier the codecs write as UTF-8.</summary>
    internal const int Utf8BufferLength = 64;

    /// <summary>The message describing why making an accessor requires dynamic code.</summary>
    private const string RequiresDynamicCodeMessage = "A typed accessor is a generic type and dynamic methods made at run time.";

    /// <summary>The message describing why making an accessor requires unreferenced code.</summary>
    private const string RequiresUnreferencedCodeMessage = "A typed accessor calls a member's accessors, which trimming cannot statically determine.";

    /// <summary>The accessor made for each member, or none, by the reflected member, whatever the options that described it, so that each member's code is generated once; an entry goes when its member does.</summary>
    private static readonly ConditionalWeakTable<MemberInfo, StrongBox<FlatMemberAccessor?>> s_accessors = new();

    /// <summary>
    /// Gets a member's value and writes its text, unless the ignore condition leaves the value out.
    /// </summary>
    /// <param name="owner">The instance that holds the member.</param>
    /// <param name="condition">The member's ignore condition, or the options' default when the member has none.</param>
    /// <param name="policy">The formatting policy to apply.</param>
    /// <param name="utf8">
    /// The buffer that receives UTF-8 text, at least <see cref="Utf8BufferLength" /> bytes long.
    /// </param>
    /// <param name="bytesWritten">
    /// When this method returns <see cref="FlatFormatResult.Utf8" />, the number of bytes written to
    /// <paramref name="utf8" />; otherwise zero.
    /// </param>
    /// <param name="text">
    /// When this method returns <see cref="FlatFormatResult.String" />, the text; otherwise <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see cref="FlatFormatResult.Skipped" /> when the condition leaves the value out, as
    /// <see cref="FlatBinding.ShouldSkipOnWrite" /> decides; otherwise where the text is.
    /// </returns>
    /// <exception cref="TargetInvocationException">Thrown when the member's getter throws.</exception>
    internal abstract FlatFormatResult Format(object owner, IgnoreCondition condition, InvariantScalarCodec.Policy policy, Span<byte> utf8, out int bytesWritten, out string? text);

    /// <summary>
    /// Attempts to read a member's value from UTF-8 text and set it.
    /// </summary>
    /// <param name="owner">The instance that holds the member.</param>
    /// <param name="utf8">The UTF-8 text.</param>
    /// <param name="policy">The parsing policy to apply.</param>
    /// <returns>
    /// <see langword="true" /> when the value was read and set; <see langword="false" /> when the codec declined the
    /// text, and nothing was set.
    /// </returns>
    /// <exception cref="TargetInvocationException">Thrown when the member's setter throws.</exception>
    internal abstract bool TrySetUtf8(object owner, ReadOnlySpan<byte> utf8, InvariantScalarCodec.Policy policy);

    /// <summary>
    /// Attempts to read a member's value from text and set it.
    /// </summary>
    /// <param name="owner">The instance that holds the member.</param>
    /// <param name="text">The text.</param>
    /// <param name="policy">The parsing policy to apply.</param>
    /// <returns>
    /// <see langword="true" /> when the value was read and set; <see langword="false" /> when the codec declined the
    /// text, and nothing was set.
    /// </returns>
    /// <exception cref="TargetInvocationException">Thrown when the member's setter throws.</exception>
    internal abstract bool TrySetChars(object owner, ReadOnlySpan<char> text, InvariantScalarCodec.Policy policy);

    /// <summary>
    /// Attempts to read a member's value from a string and set it, keeping the string itself for a string member.
    /// </summary>
    /// <param name="owner">The instance that holds the member.</param>
    /// <param name="text">The text.</param>
    /// <param name="policy">The parsing policy to apply.</param>
    /// <returns>
    /// <see langword="true" /> when the value was read and set; <see langword="false" /> when the codec declined the
    /// text, and nothing was set.
    /// </returns>
    /// <exception cref="TargetInvocationException">Thrown when the member's setter throws.</exception>
    internal abstract bool TrySetString(object owner, string text, InvariantScalarCodec.Policy policy);

    /// <summary>
    /// Gets the typed accessor of a scalar member, making it the first time the member is met.
    /// </summary>
    /// <param name="member">The property or field.</param>
    /// <param name="memberType">The member's declared type.</param>
    /// <param name="kind">
    /// The scalar kind of <paramref name="memberType" />, which is not <see cref="FlatScalarKind.None" />.
    /// </param>
    /// <param name="canRead">Whether the member is publicly readable, and so gets a getter.</param>
    /// <param name="canWrite">Whether the member is publicly writable, and so gets a setter.</param>
    /// <returns>The accessor, or <see langword="null" /> to read and write the member through reflection.</returns>
    /// <remarks>
    /// The other arguments follow from <paramref name="member" />, so the accessor is kept by the member alone.
    /// </remarks>
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    internal static FlatMemberAccessor? GetOrCreate(MemberInfo member, Type memberType, FlatScalarKind kind, bool canRead, bool canWrite)
    {
        if (s_accessors.TryGetValue(member, out StrongBox<FlatMemberAccessor?>? existing))
            return existing.Value;

        return s_accessors.GetValue(member, _ => new StrongBox<FlatMemberAccessor?>(TryCreate(member, memberType, kind, canRead, canWrite))).Value;
    }

    /// <summary>
    /// Creates the typed accessor of a scalar member, or none where the runtime cannot generate code or the accessor
    /// cannot be made.
    /// </summary>
    /// <param name="member">The property or field.</param>
    /// <param name="memberType">The member's declared type.</param>
    /// <param name="kind">
    /// The scalar kind of <paramref name="memberType" />, which is not <see cref="FlatScalarKind.None" />.
    /// </param>
    /// <param name="canRead">Whether the member is publicly readable, and so gets a getter.</param>
    /// <param name="canWrite">Whether the member is publicly writable, and so gets a setter.</param>
    /// <returns>The accessor, or <see langword="null" /> to read and write the member through reflection.</returns>
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure to make the typed accessor leaves the member on the reflection path, which behaves exactly as before.")]
    internal static FlatMemberAccessor? TryCreate(MemberInfo member, Type memberType, FlatScalarKind kind, bool canRead, bool canWrite)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return null;

        try
        {
            Type accessorType = typeof(FlatMemberAccessor<>).MakeGenericType(memberType);
            return (FlatMemberAccessor)Activator.CreateInstance(accessorType, member, kind, canRead, canWrite)!;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Generates the getter of a member: a dynamic method that takes the boxed or referenced instance and returns the
    /// member's value as its declared type.
    /// </summary>
    /// <param name="member">The property, whose getter is public, or the field.</param>
    /// <param name="memberType">The member's declared type.</param>
    /// <param name="delegateType">
    /// The delegate type, <see cref="Func{T, TResult}" /> of <see cref="object" /> and <paramref name="memberType" />.
    /// </param>
    /// <returns>The getter.</returns>
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    protected static Delegate EmitGetter(MemberInfo member, Type memberType, Type delegateType)
    {
        Type owner = member.DeclaringType!;
        var method = new DynamicMethod("FlatGet" + member.Name, memberType, [typeof(object)], typeof(FlatMemberAccessor).Module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();

        // A structure is unboxed to the boxed copy itself, so the getter runs on it as reflection runs it.
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(owner.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, owner);
        if (member is PropertyInfo property)
            il.Emit(owner.IsValueType ? OpCodes.Call : OpCodes.Callvirt, property.GetMethod!);
        else
            il.Emit(OpCodes.Ldfld, (FieldInfo)member);

        il.Emit(OpCodes.Ret);
        return method.CreateDelegate(delegateType);
    }

    /// <summary>
    /// Generates the setter of a member: a dynamic method that takes the boxed or referenced instance and a value of
    /// the member's declared type, and assigns it, to a boxed structure in place.
    /// </summary>
    /// <param name="member">The property, whose setter is public, or the field, which is not read-only.</param>
    /// <param name="memberType">The member's declared type.</param>
    /// <param name="delegateType">
    /// The delegate type, <see cref="Action{T1, T2}" /> of <see cref="object" /> and <paramref name="memberType" />.
    /// </param>
    /// <returns>The setter.</returns>
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    protected static Delegate EmitSetter(MemberInfo member, Type memberType, Type delegateType)
    {
        Type owner = member.DeclaringType!;
        var method = new DynamicMethod("FlatSet" + member.Name, null, [typeof(object), memberType], typeof(FlatMemberAccessor).Module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(owner.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, owner);
        il.Emit(OpCodes.Ldarg_1);
        if (member is PropertyInfo property)
            il.Emit(owner.IsValueType ? OpCodes.Call : OpCodes.Callvirt, property.SetMethod!);
        else
            il.Emit(OpCodes.Stfld, (FieldInfo)member);

        il.Emit(OpCodes.Ret);
        return method.CreateDelegate(delegateType);
    }
}
