// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberEmitter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Bodu.Text.Serialization;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
using Bodu.Text.Toml.Serialization.Converters;
#elif YAML
using Bodu.Text.Yaml.Serialization.Converters;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Metadata;
#endif

/// <summary>
/// Makes the delegates that get and set a type's members, and construct its instances.
/// </summary>
/// <remarks>
/// <para>
/// Each delegate runs a method generated for its member or type. The methods are written as intermediate language
/// rather than compiled from expression trees, because the first read or write in a process pays for whatever makes
/// them, and loading the expression compiler and compiling the first tree takes longer than generating the methods of a
/// small model.
/// </para>
/// <para>
/// A generated method reaches non-public accessors (the <see cref="IncludeAttribute" /> opt-in), as reflection does,
/// and lets the exception of an accessor or a constructor through as it is. Where the runtime cannot generate code, the
/// delegates use reflection, with the same results and the same exceptions.
/// </para>
/// </remarks>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal static class MemberEmitter
{
    /// <summary>The object every generated method is bound to when it has no other, since a delegate bound to its first argument is called directly, where one that is not shuffles its arguments first.</summary>
    private static readonly object s_unbound = new();

    /// <summary>The method that tells whether a member was read.</summary>
    private static readonly MethodInfo s_isPresent = BufferMethod(nameof(MemberBuffer.IsPresent), BindingFlags.Instance);

    /// <summary>The method that gets a value held as a reference.</summary>
    private static readonly MethodInfo s_getReference = BufferMethod(nameof(MemberBuffer.GetReference), BindingFlags.Instance);

    /// <summary>The method that gets a value held as its bytes, which a construction closes over a parameter's type.</summary>
    private static readonly MethodInfo s_getRaw = BufferMethod(nameof(MemberBuffer.GetRaw), BindingFlags.Instance);

    /// <summary>The method that gets a value held as its bytes boxed, which a construction closes over the member's type to convert the value to a parameter of another type.</summary>
    private static readonly MethodInfo s_getRawBoxed = BufferMethod(nameof(MemberBuffer.GetRawBoxed), BindingFlags.Instance);

    /// <summary>The method that reads a value from a buffer's bytes, which an assignment closes over a member's type.</summary>
    private static readonly MethodInfo s_readRaw = BufferMethod(nameof(MemberBuffer.ReadRaw), BindingFlags.Static);

    /// <summary>
    /// Makes the getter of a member.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="member">The property, which has a getter, or the field.</param>
    /// <returns>A delegate that takes the instance, boxed when it is of a value type, and returns the value.</returns>
    internal static Func<object, TValue> CreateGetter<TValue>(MemberInfo member) =>
        RuntimeFeature.IsDynamicCodeSupported ? EmitGetter<TValue>(member) : ReflectGetter<TValue>(member);

    /// <summary>
    /// Makes the setter of a member.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="member">The property, which has a setter, or the field.</param>
    /// <returns>
    /// A delegate that takes the instance, boxed when it is of a value type, and the value, and assigns it, to a boxed
    /// value in place.
    /// </returns>
    internal static Action<object, TValue> CreateSetter<TValue>(MemberInfo member) =>
        RuntimeFeature.IsDynamicCodeSupported ? EmitSetter<TValue>(member) : ReflectSetter<TValue>(member);

    /// <summary>
    /// Makes the assignment of several members of an instance, each when it was read, in order.
    /// </summary>
    /// <param name="type">The type whose members are assigned.</param>
    /// <param name="members">The members, each of which can be set.</param>
    /// <returns>
    /// A delegate that takes the instance and a member buffer's generation of each member, the generation of the object
    /// being read, bytes and references, as <see cref="MemberBuffer.Assign" /> passes them, or <see langword="null" />
    /// where the runtime cannot generate code, so that the caller assigns each member in turn through its own setter.
    /// </returns>
    internal static Action<object, int[], int, byte[], object?[]>? CreateAssignment(Type type, ReadOnlySpan<PropertyMetadata> members) =>
        RuntimeFeature.IsDynamicCodeSupported ? EmitAssignment(type, members) : null;

    /// <summary>
    /// Makes the construction of an instance through a parameterless constructor, or, for a value type that has none,
    /// as its default.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="constructor">
    /// The constructor, or <see langword="null" /> for a value type that declares none.
    /// </param>
    /// <returns>A delegate that constructs an instance, and ignores the buffer.</returns>
    internal static Func<MemberBuffer, object> CreateFactory(Type type, ConstructorInfo? constructor) =>
        RuntimeFeature.IsDynamicCodeSupported ? EmitFactory(type, constructor) : ReflectFactory(type, constructor);

    /// <summary>
    /// Makes the construction of an instance through a constructor with parameters.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="members">
    /// The member bound to each parameter by position, or <see langword="null" /> for a parameter no member is bound
    /// to.
    /// </param>
    /// <param name="defaults">The default of each parameter by position.</param>
    /// <returns>A delegate that constructs an instance from the buffer holding the read members.</returns>
    /// <remarks>
    /// A parameter bound to a member takes the member's read value, and the parameter's default when the member was not
    /// read; an unbound parameter takes its default. A <see langword="null" /> argument passes the parameter type's
    /// default to a parameter of a non-nullable value type.
    /// </remarks>
    internal static Func<MemberBuffer, object> CreateFactory(ConstructorInfo constructor, PropertyMetadata?[] members, object?[] defaults) =>
        RuntimeFeature.IsDynamicCodeSupported
            ? EmitFactory(constructor, members, defaults)
            : ReflectFactory(constructor, members, defaults);

    /// <summary>
    /// Generates the getter of a member.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="member">The property, which has a getter, or the field.</param>
    /// <returns>A delegate that takes the instance, boxed when it is of a value type, and returns the value.</returns>
    internal static Func<object, TValue> EmitGetter<TValue>(MemberInfo member)
    {
        DynamicMethod method = CreateMethod("Get" + member.Name, typeof(TValue), typeof(object), typeof(object));
        ILGenerator il = method.GetILGenerator();

        il.Emit(OpCodes.Ldarg_1);
        EmitInstance(il, member.DeclaringType!);
        if (member is PropertyInfo property)
            EmitCall(il, property.GetMethod!);
        else
            il.Emit(OpCodes.Ldfld, (FieldInfo)member);

        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Func<object, TValue>>(s_unbound);
    }

    /// <summary>
    /// Generates the setter of a member.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="member">The property, which has a setter, or the field.</param>
    /// <returns>
    /// A delegate that takes the instance, boxed when it is of a value type, and the value, and assigns it, to a boxed
    /// value in place.
    /// </returns>
    internal static Action<object, TValue> EmitSetter<TValue>(MemberInfo member)
    {
        DynamicMethod method = CreateMethod("Set" + member.Name, null, typeof(object), typeof(object), typeof(TValue));
        ILGenerator il = method.GetILGenerator();

        il.Emit(OpCodes.Ldarg_1);
        EmitInstance(il, member.DeclaringType!);
        il.Emit(OpCodes.Ldarg_2);
        EmitStore(il, member);
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Action<object, TValue>>(s_unbound);
    }

    /// <summary>
    /// Generates the assignment of several members of an instance, each when it was read, in order.
    /// </summary>
    /// <param name="type">The type whose members are assigned.</param>
    /// <param name="members">The members, each of which can be set.</param>
    /// <returns>
    /// A delegate that takes the instance and a member buffer's generation of each member, the generation of the object
    /// being read, bytes and references, as <see cref="MemberBuffer.Assign" /> passes them.
    /// </returns>
    /// <remarks>
    /// The instance of a reference type is cast to the type once, which every member's declaring type is or is a base
    /// of; an instance of a value type is unboxed in place for each member, so the members are assigned on the box, as
    /// each member's own setter assigns them. A value held as its bytes is read as the member's type and assigned as it
    /// is; a value held as a reference is converted as <see cref="EmitConversion" /> describes, so that the member is
    /// given the same value, or the assignment fails with the same exception, as through its own setter.
    /// </remarks>
    internal static Action<object, int[], int, byte[], object?[]> EmitAssignment(Type type, ReadOnlySpan<PropertyMetadata> members)
    {
        DynamicMethod method = CreateMethod(
            "Assign" + type.Name, null, typeof(object), typeof(object), typeof(int[]), typeof(int), typeof(byte[]), typeof(object[]));
        ILGenerator il = method.GetILGenerator();

        LocalBuilder? instance = null;
        if (!type.IsValueType)
        {
            instance = il.DeclareLocal(type);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Castclass, type);
            il.Emit(OpCodes.Stloc, instance);
        }

        foreach (PropertyMetadata member in members)
        {
            Label next = il.DefineLabel();
            il.Emit(OpCodes.Ldarg_2);
            il.Emit(OpCodes.Ldc_I4, member.SlotIndex);
            il.Emit(OpCodes.Ldelem_I4);
            il.Emit(OpCodes.Ldarg_3);
            il.Emit(OpCodes.Bne_Un, next);

            if (instance is null)
            {
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Unbox, type);
            }
            else
            {
                il.Emit(OpCodes.Ldloc, instance);
            }

            if (member.RawLength > 0)
            {
                il.Emit(OpCodes.Ldarg_S, (byte)4);
                il.Emit(OpCodes.Ldc_I4, member.RawOffset);
                il.Emit(OpCodes.Call, s_readRaw.MakeGenericMethod(member.PropertyType));
            }
            else
            {
                il.Emit(OpCodes.Ldarg_S, (byte)5);
                il.Emit(OpCodes.Ldc_I4, member.SlotIndex);
                il.Emit(OpCodes.Ldelem_Ref);
                EmitConversion(il, member.PropertyType);
            }

            EmitStore(il, member.Member);
            il.MarkLabel(next);
        }

        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Action<object, int[], int, byte[], object?[]>>(s_unbound);
    }

    /// <summary>
    /// Generates the construction of an instance through a parameterless constructor, or, for a value type that has
    /// none, as its default.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="constructor">
    /// The constructor, or <see langword="null" /> for a value type that declares none.
    /// </param>
    /// <returns>A delegate that constructs an instance, and ignores the buffer.</returns>
    internal static Func<MemberBuffer, object> EmitFactory(Type type, ConstructorInfo? constructor)
    {
        DynamicMethod method = CreateMethod("Create" + type.Name, typeof(object), typeof(object), typeof(MemberBuffer));
        ILGenerator il = method.GetILGenerator();

        if (constructor is not null)
            il.Emit(OpCodes.Newobj, constructor);
        else
            EmitDefault(il, type);

        if (type.IsValueType)
            il.Emit(OpCodes.Box, type);

        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Func<MemberBuffer, object>>(s_unbound);
    }

    /// <summary>
    /// Generates the construction of an instance through a constructor with parameters.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="members">
    /// The member bound to each parameter by position, or <see langword="null" /> for a parameter no member is bound
    /// to.
    /// </param>
    /// <param name="defaults">The default of each parameter by position.</param>
    /// <returns>A delegate that constructs an instance from the buffer holding the read members.</returns>
    /// <remarks>
    /// A value held as its bytes is read as the member's type when that is the parameter's type, and any other value is
    /// converted as <see cref="EmitConversion" /> describes, boxed first when it is held as its bytes.
    /// </remarks>
    internal static Func<MemberBuffer, object> EmitFactory(ConstructorInfo constructor, PropertyMetadata?[] members, object?[] defaults)
    {
        Type type = constructor.DeclaringType!;
        DynamicMethod method = CreateMethod("Create" + type.Name, typeof(object), typeof(object[]), typeof(MemberBuffer));
        ILGenerator il = method.GetILGenerator();

        ParameterInfo[] parameters = constructor.GetParameters();
        for (int i = 0; i < parameters.Length; i++)
        {
            Type parameterType = parameters[i].ParameterType;
            Label absent = il.DefineLabel();
            Label done = il.DefineLabel();
            if (members[i] is { } member)
            {
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldc_I4, member.SlotIndex);
                il.Emit(OpCodes.Call, s_isPresent);
                il.Emit(OpCodes.Brfalse, absent);
                EmitArgument(il, member, parameterType);
                il.Emit(OpCodes.Br, done);
            }

            il.MarkLabel(absent);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, i);
            il.Emit(OpCodes.Ldelem_Ref);
            EmitConversion(il, parameterType);
            il.MarkLabel(done);
        }

        il.Emit(OpCodes.Newobj, constructor);
        if (type.IsValueType)
            il.Emit(OpCodes.Box, type);

        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Func<MemberBuffer, object>>(defaults);
    }

    /// <summary>
    /// Makes the getter of a member through reflection.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="member">The property, which has a getter, or the field.</param>
    /// <returns>A delegate that takes the instance, boxed when it is of a value type, and returns the value.</returns>
    internal static Func<object, TValue> ReflectGetter<TValue>(MemberInfo member) =>
        member is PropertyInfo property
            ? target => (TValue)property.GetValue(target, BindingFlags.DoNotWrapExceptions, binder: null, index: null, culture: null)!
            : target => (TValue)((FieldInfo)member).GetValue(target)!;

    /// <summary>
    /// Makes the setter of a member through reflection, which assigns to a boxed value in place.
    /// </summary>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="member">The property, which has a setter, or the field.</param>
    /// <returns>A delegate that takes the instance, boxed when it is of a value type, and the value.</returns>
    internal static Action<object, TValue> ReflectSetter<TValue>(MemberInfo member) =>
        member is PropertyInfo property
            ? (target, value) => property.SetValue(target, value, BindingFlags.DoNotWrapExceptions, binder: null, index: null, culture: null)
            : (target, value) => ((FieldInfo)member).SetValue(target, value);

    /// <summary>
    /// Makes the construction of an instance through a parameterless constructor, or as a value type's default, through
    /// reflection.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="constructor">
    /// The constructor, or <see langword="null" /> for a value type that declares none.
    /// </param>
    /// <returns>A delegate that constructs an instance, and ignores the buffer.</returns>
    internal static Func<MemberBuffer, object> ReflectFactory(Type type, ConstructorInfo? constructor) =>
        constructor is not null
            ? _ => constructor.Invoke(BindingFlags.DoNotWrapExceptions, binder: null, parameters: null, culture: null)
            : _ => RuntimeHelpers.GetUninitializedObject(type);

    /// <summary>
    /// Makes the construction of an instance through a constructor with parameters, through reflection.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="members">
    /// The member bound to each parameter by position, or <see langword="null" /> for a parameter no member is bound
    /// to.
    /// </param>
    /// <param name="defaults">The default of each parameter by position.</param>
    /// <returns>A delegate that constructs an instance from the buffer holding the read members.</returns>
    /// <remarks>
    /// An argument the parameter's type cannot take fails with the <see cref="InvalidCastException" /> of the
    /// conversion, as in a generated method, rather than with the <see cref="ArgumentException" /> of the invocation.
    /// </remarks>
    internal static Func<MemberBuffer, object> ReflectFactory(ConstructorInfo constructor, PropertyMetadata?[] members, object?[] defaults)
    {
        Type[] parameterTypes = Array.ConvertAll(constructor.GetParameters(), static parameter => parameter.ParameterType);
        return buffer =>
        {
            var arguments = new object?[parameterTypes.Length];
            for (int i = 0; i < arguments.Length; i++)
            {
                object? argument = members[i] is { } member && buffer.IsPresent(member.SlotIndex)
                    ? member.GetBufferedValue(buffer)
                    : defaults[i];
                if (PropertyMetadata.FindConversionFailure(argument, parameterTypes[i]) is { } failure)
                    throw failure;

                arguments[i] = argument;
            }

            return constructor.Invoke(BindingFlags.DoNotWrapExceptions, binder: null, arguments, culture: null);
        };
    }

    /// <summary>
    /// Creates an empty method that reaches non-public members.
    /// </summary>
    /// <param name="name">The method's name, which shows in a stack trace.</param>
    /// <param name="returnType">The return type, or <see langword="null" /> for none.</param>
    /// <param name="parameterTypes">
    /// The parameter types, the first of which is that of the object the delegate is bound to.
    /// </param>
    /// <returns>The method.</returns>
    private static DynamicMethod CreateMethod(string name, Type? returnType, params Type[] parameterTypes) =>
        new(name, returnType, parameterTypes, typeof(MemberEmitter).Module, skipVisibility: true);

    /// <summary>
    /// Finds a method of <see cref="MemberBuffer" />.
    /// </summary>
    /// <param name="name">The method's name.</param>
    /// <param name="kind">Whether the method is an instance method or a static one.</param>
    /// <returns>The method.</returns>
    private static MethodInfo BufferMethod(string name, BindingFlags kind) =>
        typeof(MemberBuffer).GetMethod(name, BindingFlags.NonPublic | kind)!;

    /// <summary>
    /// Emits the conversion of the instance on the stack, typed as <see cref="object" />, to what a member of it is
    /// called on: the instance itself, or the address of the boxed value.
    /// </summary>
    /// <param name="il">The generator.</param>
    /// <param name="type">The type that declares the member.</param>
    private static void EmitInstance(ILGenerator il, Type type) =>
        il.Emit(type.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, type);

    /// <summary>
    /// Emits a call of an accessor.
    /// </summary>
    /// <param name="il">The generator.</param>
    /// <param name="accessor">The accessor.</param>
    private static void EmitCall(ILGenerator il, MethodInfo accessor) =>
        il.Emit(accessor.DeclaringType!.IsValueType ? OpCodes.Call : OpCodes.Callvirt, accessor);

    /// <summary>
    /// Emits the assignment of the value on the stack to a member of the instance beneath it.
    /// </summary>
    /// <param name="il">The generator.</param>
    /// <param name="member">The property or field.</param>
    private static void EmitStore(ILGenerator il, MemberInfo member)
    {
        if (member is PropertyInfo property)
            EmitCall(il, property.SetMethod!);
        else
            il.Emit(OpCodes.Stfld, (FieldInfo)member);
    }

    /// <summary>
    /// Emits the read value of a member as the argument of a constructor parameter.
    /// </summary>
    /// <param name="il">The generator.</param>
    /// <param name="member">The member.</param>
    /// <param name="parameterType">The type of the parameter.</param>
    private static void EmitArgument(ILGenerator il, PropertyMetadata member, Type parameterType)
    {
        il.Emit(OpCodes.Ldarg_1);
        if (member.RawLength == 0)
        {
            il.Emit(OpCodes.Ldc_I4, member.SlotIndex);
            il.Emit(OpCodes.Call, s_getReference);
            EmitConversion(il, parameterType);
            return;
        }

        il.Emit(OpCodes.Ldc_I4, member.RawOffset);
        if (parameterType == member.PropertyType)
        {
            il.Emit(OpCodes.Call, s_getRaw.MakeGenericMethod(member.PropertyType));
            return;
        }

        il.Emit(OpCodes.Call, s_getRawBoxed.MakeGenericMethod(member.PropertyType));
        EmitConversion(il, parameterType);
    }

    /// <summary>
    /// Emits the conversion of the value on the stack, typed as <see cref="object" />, to a type: a
    /// <see langword="null" /> value becomes the type's default when the type is a non-nullable value type, matching
    /// the documented coercion of reflection invocation, and any other value is cast or unboxed.
    /// </summary>
    /// <param name="il">The generator.</param>
    /// <param name="type">The type to convert to.</param>
    private static void EmitConversion(ILGenerator il, Type type)
    {
        if (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null)
        {
            // Unboxing to a reference type is a cast.
            il.Emit(OpCodes.Unbox_Any, type);
            return;
        }

        Label unbox = il.DefineLabel();
        Label done = il.DefineLabel();
        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Brtrue, unbox);
        il.Emit(OpCodes.Pop);
        EmitDefault(il, type);
        il.Emit(OpCodes.Br, done);
        il.MarkLabel(unbox);
        il.Emit(OpCodes.Unbox_Any, type);
        il.MarkLabel(done);
    }

    /// <summary>
    /// Emits the default of a value type.
    /// </summary>
    /// <param name="il">The generator.</param>
    /// <param name="type">The value type.</param>
    private static void EmitDefault(ILGenerator il, Type type)
    {
        LocalBuilder local = il.DeclareLocal(type);
        il.Emit(OpCodes.Ldloca, local);
        il.Emit(OpCodes.Initobj, type);
        il.Emit(OpCodes.Ldloc, local);
    }
}
