// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.Format.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Reflection;

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberAccessorTests
{
    /// <summary>
    /// Verifies that, for a property and a field of every scalar type, under every ignore condition and both policies,
    /// the accessor skips exactly the values <see cref="FlatBinding.ShouldSkipOnWrite" /> skips for the value reflection
    /// reads, and writes each other value as the string codec writes it.
    /// </summary>
    [TestMethod]
    public void Format_WhenValueIsAnyScalar_ShouldSkipAndWriteAsTheReflectionPathDoes()
    {
        MethodInfo check = typeof(FlatMemberAccessorTests).GetMethod(nameof(CheckFormat), BindingFlags.NonPublic | BindingFlags.Static)!;
        var failures = new List<string>();

        foreach (Type type in FlatScalarCodecsTests.ScalarTypes)
            failures.AddRange((List<string>)check.MakeGenericMethod(type).Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [], CultureInfo.InvariantCulture)!);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that the getter of a structure's property runs on the boxed structure itself, as reflection runs it, so
    /// that a getter that changes the structure changes the box.
    /// </summary>
    [TestMethod]
    public void Format_WhenOwnerIsAStructure_ShouldRunTheGetterOnTheBoxAsReflectionDoes()
    {
        PropertyInfo property = typeof(CountingStructure).GetProperty(nameof(CountingStructure.Value))!;
        FlatMemberAccessor accessor = CreateAccessor(property);
        object viaAccessor = new CountingStructure { Value = 7 };
        object viaReflection = new CountingStructure { Value = 7 };

        string? text = FormatToText(accessor, viaAccessor, IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration);
        _ = property.GetValue(viaReflection);

        Assert.AreEqual("7", text);
        Assert.AreEqual(1, ((CountingStructure)viaReflection).Reads);
        Assert.AreEqual(((CountingStructure)viaReflection).Reads, ((CountingStructure)viaAccessor).Reads);
    }

    /// <summary>
    /// Verifies that an exception a property's getter throws reaches the caller wrapped in a
    /// <see cref="TargetInvocationException" />, with the message and inner exception reflection gives it.
    /// </summary>
    [TestMethod]
    public void Format_WhenGetterThrows_ShouldThrowTargetInvocationExceptionAsReflectionDoes()
    {
        PropertyInfo property = typeof(ThrowingHolder).GetProperty(nameof(ThrowingHolder.Value))!;
        FlatMemberAccessor accessor = CreateAccessor(property);
        var holder = new ThrowingHolder();

        var expected = Assert.ThrowsExactly<TargetInvocationException>(() =>
        {
            _ = property.GetValue(holder);
        });
        var actual = Assert.ThrowsExactly<TargetInvocationException>(() =>
        {
            _ = FormatToText(accessor, holder, IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration);
        });

        Assert.AreEqual(expected.Message, actual.Message);
        Assert.IsNotNull(actual.InnerException);
        Assert.IsInstanceOfType<InvalidOperationException>(actual.InnerException);
        Assert.AreEqual(expected.InnerException!.Message, actual.InnerException.Message);
    }

    /// <summary>
    /// Checks, for a property and a field of a scalar type, that the accessor skips and writes each value under every
    /// condition and policy as the reflection path does.
    /// </summary>
    /// <typeparam name="T">The scalar type.</typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckFormat<T>()
    {
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        MemberInfo[] members = [typeof(Holder<T>).GetProperty(nameof(Holder<T>.Value))!, typeof(Holder<T>).GetField(nameof(Holder<T>.Field))!];
        var failures = new List<string>();

        foreach (MemberInfo member in members)
        {
            FlatMemberAccessor accessor = CreateAccessor(member);
            foreach (object? boxed in FlatScalarCodecsTests.CreateValues(typeof(T), 10))
            {
                var holder = new Holder<T> { Value = (T)boxed!, Field = (T)boxed! };
                object? reflected = member is PropertyInfo property ? property.GetValue(holder) : ((FieldInfo)member).GetValue(holder);
                foreach (IgnoreCondition condition in Enum.GetValues<IgnoreCondition>())
                {
                    foreach (InvariantScalarCodec.Policy policy in s_policies)
                    {
                        string? expected = FlatBinding.ShouldSkipOnWrite(reflected, typeof(T), condition, IgnoreCondition.Never)
                            ? null
                            : InvariantScalarCodec.Format(reflected, kind, policy);
                        string? actual = FormatToText(accessor, holder, condition, policy);
                        if (!string.Equals(expected, actual, StringComparison.Ordinal))
                            failures.Add($"{typeof(T)} {member.MemberType} {condition} {policy} {boxed}: the accessor gives {actual ?? "(skipped)"}, reflection {expected ?? "(skipped)"}");
                    }
                }
            }
        }

        return failures;
    }
}
