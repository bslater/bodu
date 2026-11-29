// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Reflection;

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for the shared <see cref="FlatMemberAccessor" />, the typed getter and setter of a scalar member, held to
/// the reflection calls it stands in for, compiled into the test project of each line format that compiles it.
/// </summary>
[TestClass]
public sealed partial class FlatMemberAccessorTests
{
    /// <summary>The two policies the accessors serve.</summary>
    private static readonly InvariantScalarCodec.Policy[] s_policies =
        [InvariantScalarCodec.Policy.Configuration, InvariantScalarCodec.Policy.Delimited];

    /// <summary>
    /// Creates the typed accessor of a member, readable and writable, uncached.
    /// </summary>
    /// <param name="member">The property or field.</param>
    /// <returns>The accessor.</returns>
    private static FlatMemberAccessor CreateAccessor(MemberInfo member)
    {
        Type type = member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;
        FlatMemberAccessor? accessor = FlatMemberAccessor.TryCreate(member, type, InvariantScalarCodec.Classify(type), canRead: true, canWrite: true);

        Assert.IsNotNull(accessor);
        return accessor;
    }

    /// <summary>
    /// Formats a member's value through an accessor and returns the text written, or <see langword="null" /> if the
    /// value is skipped.
    /// </summary>
    /// <param name="accessor">The accessor.</param>
    /// <param name="owner">The object that holds the member.</param>
    /// <param name="condition">The ignore condition.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>The text, or <see langword="null" /> if the value is skipped.</returns>
    private static string? FormatToText(FlatMemberAccessor accessor, object owner, IgnoreCondition condition, InvariantScalarCodec.Policy policy)
    {
        byte[] buffer = new byte[FlatMemberAccessor.Utf8BufferLength];
        return accessor.Format(owner, condition, policy, buffer, out int written, out string? text) switch
        {
            FlatFormatResult.Skipped => null,
            FlatFormatResult.Utf8 => System.Text.Encoding.UTF8.GetString(buffer, 0, written),
            _ => text,
        };
    }

    /// <summary>
    /// A class whose property and field hold a value of the type under test.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    private sealed class Holder<T>
    {
        /// <summary>The field.</summary>
        public T Field = default!;

        /// <summary>
        /// Gets or sets the property.
        /// </summary>
        public T Value { get; set; } = default!;
    }

    /// <summary>
    /// A class whose property is set only when the object is initialized.
    /// </summary>
    private sealed class InitHolder
    {
        /// <summary>
        /// Gets the property, set only by an object initializer.
        /// </summary>
        public int Value { get; init; }
    }

    /// <summary>
    /// A class whose property throws from both accessors.
    /// </summary>
    private sealed class ThrowingHolder
    {
        /// <summary>
        /// Gets or sets a value; both accessors throw.
        /// </summary>
        /// <exception cref="InvalidOperationException">Always.</exception>
        public int Value
        {
            get => throw new InvalidOperationException("The getter failed.");
            set => throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "The setter failed for {0}.", value));
        }
    }

    /// <summary>
    /// A structure whose getter counts its calls, so that a test can tell which copy of the structure it ran on.
    /// </summary>
    private struct CountingStructure
    {
        /// <summary>The value the property holds.</summary>
        private int _value;

        /// <summary>
        /// Gets the number of times the getter of <see cref="Value" /> has run on this copy.
        /// </summary>
        public int Reads { get; private set; }

        /// <summary>
        /// Gets or sets the value; the getter counts its calls.
        /// </summary>
        public int Value
        {
            get
            {
                Reads++;
                return _value;
            }

            set => _value = value;
        }

        /// <summary>
        /// Returns the value without counting a read.
        /// </summary>
        /// <returns>The value.</returns>
        public readonly int Peek() => _value;
    }
}
