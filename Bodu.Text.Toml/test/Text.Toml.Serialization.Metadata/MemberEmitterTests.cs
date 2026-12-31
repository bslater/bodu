// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberEmitterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;
using Bodu.Text.Serialization;
using Bodu.Text.Toml.Serialization.Converters;

namespace Bodu.Text.Toml.Serialization.Metadata;

/// <summary>
/// Verifies the shared <see cref="MemberEmitter" /> that makes the delegates the serializers get and set members and
/// construct instances with, as Bodu.Text.Toml compiles it.
/// </summary>
/// <remarks>
/// Every delegate can be made in two ways, by generating a method and, where the runtime cannot, through reflection, so
/// each test runs over both and expects the same results and the same exceptions.
/// </remarks>
[TestClass]
public partial class MemberEmitterTests
{
    /// <summary>The way that generates a method.</summary>
    private const string Emitted = "emitted";

    /// <summary>The way that uses reflection.</summary>
    private const string Reflected = "reflected";

    /// <summary>The options whose metadata the tests use, so that a member keeps the same slot throughout.</summary>
    private static readonly TomlSerializerOptions s_options = new() { IncludeFields = true };

    /// <summary>
    /// Makes the getter of a member of <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">The type that has the member.</typeparam>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="way">The way the getter is made.</param>
    /// <param name="name">The member's name.</param>
    /// <returns>The getter.</returns>
    private static Func<object, TValue> Getter<T, TValue>(string way, string name) =>
        way == Emitted
            ? MemberEmitter.EmitGetter<TValue>(MemberOf<T>(name))
            : MemberEmitter.ReflectGetter<TValue>(MemberOf<T>(name));

    /// <summary>
    /// Makes the setter of a member of <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">The type that has the member.</typeparam>
    /// <typeparam name="TValue">The member type.</typeparam>
    /// <param name="way">The way the setter is made.</param>
    /// <param name="name">The member's name.</param>
    /// <returns>The setter.</returns>
    private static Action<object, TValue> Setter<T, TValue>(string way, string name) =>
        way == Emitted
            ? MemberEmitter.EmitSetter<TValue>(MemberOf<T>(name))
            : MemberEmitter.ReflectSetter<TValue>(MemberOf<T>(name));

    /// <summary>
    /// Makes the construction of <typeparamref name="T" /> without arguments.
    /// </summary>
    /// <typeparam name="T">The type constructed.</typeparam>
    /// <param name="way">The way the construction is made.</param>
    /// <returns>The construction.</returns>
    private static Func<MemberBuffer, object> Factory<T>(string way)
    {
        ConstructorInfo? constructor = typeof(T).GetConstructor(Type.EmptyTypes);
        return way == Emitted
            ? MemberEmitter.EmitFactory(typeof(T), constructor)
            : MemberEmitter.ReflectFactory(typeof(T), constructor);
    }

    /// <summary>
    /// Makes the construction of <typeparamref name="T" /> through its only constructor, each of whose parameters is
    /// bound to the member of the same name, if there is one.
    /// </summary>
    /// <typeparam name="T">The type constructed.</typeparam>
    /// <param name="way">The way the construction is made.</param>
    /// <param name="defaults">The default of each parameter.</param>
    /// <returns>The construction.</returns>
    private static Func<MemberBuffer, object> Factory<T>(string way, params object?[] defaults)
    {
        ConstructorInfo constructor = typeof(T).GetConstructors().Single();
        PropertyMetadata?[] members = [.. constructor.GetParameters().Select(static parameter => FindMetadata<T>(parameter.Name!))];
        return way == Emitted
            ? MemberEmitter.EmitFactory(constructor, members, defaults)
            : MemberEmitter.ReflectFactory(constructor, members, defaults);
    }

    /// <summary>
    /// Finds a property or field of <typeparamref name="T" />, public or not.
    /// </summary>
    /// <typeparam name="T">The type that has the member.</typeparam>
    /// <param name="name">The member's name.</param>
    /// <returns>The member.</returns>
    private static MemberInfo MemberOf<T>(string name) =>
        typeof(T).GetMember(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();

    /// <summary>
    /// Gets the metadata of <typeparamref name="T" />, fields included.
    /// </summary>
    /// <typeparam name="T">The type described.</typeparam>
    /// <returns>The metadata.</returns>
    private static TypeMetadata MetadataOf<T>() =>
        s_options.GetTypeMetadata(typeof(T));

    /// <summary>
    /// Finds the metadata of the member of <typeparamref name="T" /> of a name, ignoring case.
    /// </summary>
    /// <typeparam name="T">The type that has the member.</typeparam>
    /// <param name="name">The member's name.</param>
    /// <returns>The member's metadata, or <see langword="null" /> when the type has no such member.</returns>
    private static PropertyMetadata? FindMetadata<T>(string name)
    {
        foreach (PropertyMetadata property in MetadataOf<T>().Properties)
        {
            if (string.Equals(property.ClrName, name, StringComparison.OrdinalIgnoreCase))
                return property;
        }

        return null;
    }

    /// <summary>
    /// Lends a buffer for <typeparamref name="T" /> to a function, having recorded members as read.
    /// </summary>
    /// <typeparam name="T">The type whose members the buffer holds.</typeparam>
    /// <typeparam name="TResult">The function's result type.</typeparam>
    /// <param name="read">The name and value of each member read.</param>
    /// <param name="use">The function.</param>
    /// <returns>The function's result.</returns>
    private static TResult WithBuffer<T, TResult>((string Name, object? Value)[] read, Func<MemberBuffer, TResult> use)
    {
        MemberBuffer buffer = MemberBuffer.Rent(MetadataOf<T>());
        try
        {
            foreach ((string name, object? value) in read)
            {
                PropertyMetadata member = FindMetadata<T>(name)!;
                if (member.RawLength > 0)
                    buffer.SetRaw(member.RawOffset, (int)value!);
                else
                    buffer.SetReference(member.SlotIndex, value);

                buffer.SetPresent(member.SlotIndex);
            }

            return use(buffer);
        }
        finally
        {
            MemberBuffer.Return(buffer);
        }
    }

    /// <summary>
    /// A class with a member of each kind the delegates reach.
    /// </summary>
    private class Members
    {
        /// <summary>A field.</summary>
        public long Field;

        /// <summary>
        /// Gets or sets a value held as its bytes.
        /// </summary>
        /// <value>The value.</value>
        public int Number { get; set; }

        /// <summary>
        /// Gets or sets a value held as a reference.
        /// </summary>
        /// <value>The value.</value>
        public string? Text { get; set; }

        /// <summary>
        /// Gets a value set only when an instance is initialized.
        /// </summary>
        /// <value>The value.</value>
        public int Initialized { get; init; }

        /// <summary>
        /// Gets a value that a derived type replaces.
        /// </summary>
        /// <value>The value.</value>
        public virtual string Overridden => "base";

        /// <summary>
        /// Gets or sets a value whose accessors throw.
        /// </summary>
        /// <value>Never returned.</value>
        public int Throwing
        {
            get => throw new NotSupportedException("get");
            set => throw new NotSupportedException("set");
        }

        /// <summary>
        /// Gets the value of <see cref="Hidden" />.
        /// </summary>
        /// <value>The value.</value>
        internal string? HiddenView => Hidden;

        /// <summary>
        /// Gets or sets a value through private accessors.
        /// </summary>
        /// <value>The value.</value>
        private string? Hidden { get; set; } = "private";
    }

    /// <summary>
    /// A type that inherits the members and overrides one.
    /// </summary>
    private sealed class DerivedMembers
        : Members
    {
        /// <inheritdoc />
        public override string Overridden => "derived";
    }

    /// <summary>
    /// A value type with a property and a field, and no constructor.
    /// </summary>
    private struct ValueMembers
    {
        /// <summary>A field.</summary>
        public string? Field;

        /// <summary>
        /// Gets or sets a value held as its bytes.
        /// </summary>
        /// <value>The value.</value>
        public int Number { get; set; }
    }

    /// <summary>
    /// A value type that declares a parameterless constructor, which its default does not run.
    /// </summary>
    private readonly struct ConstructedValue
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ConstructedValue" /> struct.
        /// </summary>
        public ConstructedValue()
        {
            Number = 7;
        }

        /// <summary>
        /// Gets the value the constructor sets.
        /// </summary>
        /// <value>Seven, when the constructor ran.</value>
        public int Number { get; }
    }

    /// <summary>
    /// A type whose parameterless constructor throws.
    /// </summary>
    private sealed class ThrowingConstruction
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThrowingConstruction" /> class.
        /// </summary>
        public ThrowingConstruction() =>
            throw new NotSupportedException("construct");
    }

    /// <summary>
    /// A type constructed from its members and a parameter none of them is bound to.
    /// </summary>
    private sealed class Parameterized
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Parameterized" /> class.
        /// </summary>
        /// <param name="number">The number, held as its bytes.</param>
        /// <param name="text">The text, held as a reference.</param>
        /// <param name="widened">The value of a member of another type than the parameter's.</param>
        /// <param name="unbound">A value no member is bound to.</param>
        public Parameterized(int number, string? text, object? widened, int unbound)
        {
            if (number < 0)
                throw new NotSupportedException("negative");

            Number = number;
            Text = text;
            Widened = widened is int value ? value : -1;
            Total = number + unbound;
        }

        /// <summary>
        /// Gets the number.
        /// </summary>
        /// <value>The number.</value>
        public int Number { get; }

        /// <summary>
        /// Gets the text.
        /// </summary>
        /// <value>The text.</value>
        public string? Text { get; }

        /// <summary>
        /// Gets the value the constructor takes as an object.
        /// </summary>
        /// <value>The value, or -1 when the constructor was given none.</value>
        public int Widened { get; }

        /// <summary>
        /// Gets the sum of the number and the unbound parameter.
        /// </summary>
        /// <value>The sum.</value>
        public int Total { get; }
    }

    /// <summary>
    /// A type whose constructor takes a member's value as another value type, which it does not convert to.
    /// </summary>
    private sealed class Mismatched
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Mismatched" /> class.
        /// </summary>
        /// <param name="text">The text, as a date.</param>
        public Mismatched(DateOnly text)
        {
            Text = text.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Gets the text.
        /// </summary>
        /// <value>The text.</value>
        public string Text { get; }
    }
}
