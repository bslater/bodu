// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.MemberBinding.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Serialization;
using Bodu.Text.Yaml.Serialization.Converters;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies how <see cref="YamlSerializer" /> binds the members it reads for an object: every member is read in
/// document order before any is assigned, members are assigned in declaration order after the constructor and the
/// deserializing callback, and the buffers the members are held in between are reused safely across calls, nested and
/// recursive reads, failed reads and threads, on either side of the sizes beyond which they are not kept; and an object
/// goes on reading from wherever a member's converter leaves the reader.
/// </summary>
public partial class YamlSerializerTests
{
    /// <summary>The emitted types of integer fields, by member count.</summary>
    private static readonly ConcurrentDictionary<int, Type> s_wideTypes = new();

    /// <summary>The order in which the binding models' constructors, setters and callbacks ran on this thread.</summary>
    [ThreadStatic]
    private static List<string>? s_bindingLog;

    /// <summary>
    /// Gets the order in which the binding models' constructors, setters and callbacks ran on this thread.
    /// </summary>
    /// <value>The log.</value>
    private static List<string> BindingLog => s_bindingLog ??= [];

    /// <summary>
    /// Verifies that members whose keys arrive in another order than they are declared in are assigned in declaration
    /// order, once every member has been read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenKeysArriveOutOfDeclarationOrder_ShouldAssignMembersInDeclarationOrder()
    {
        BindingLog.Clear();

        DeclarationOrderModel model = YamlSerializer.Deserialize<DeclarationOrderModel>("Mid: 2\nAlpha: a\nZeta: 3\n")!;

        CollectionAssert.AreEqual(new[] { "ctor", "deserializing", "Zeta=3", "Alpha=a", "Mid=2", "deserialized" }, BindingLog);
        Assert.AreEqual("a", model.Alpha);
        Assert.AreEqual(2L, model.Mid);
        Assert.AreEqual(3, model.Zeta);
    }

    /// <summary>
    /// Verifies that a member whose value cannot be converted is reported, with its path, its position and the
    /// conversion's exception, even when the setter of a member read before it would throw, since no member is assigned
    /// until every member has been read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenLaterMemberIsMalformedAndEarlierSetterThrows_ShouldReportTheMalformedMember()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<ThrowingSetterModel>("Alpha: a\nZeta: abc\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Zeta", ex.Path);
        Assert.AreEqual(2, ex.LineNumber);
        Assert.IsInstanceOfType<FormatException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a setter that throws stops the assignment, so that the members after it are not assigned, and
    /// that its exception passes through unwrapped.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSetterThrows_ShouldNotAssignTheMembersAfterIt()
    {
        BindingLog.Clear();

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = YamlSerializer.Deserialize<ThrowingMiddleModel>("Third: 3\nSecond: 2\nFirst: 1\n");
        });

        Assert.AreEqual("Second", ex.Message);
        CollectionAssert.AreEqual(new[] { "First=1" }, BindingLog);
    }

    /// <summary>
    /// Verifies that a member the next document leaves out keeps its default rather than the value an earlier call
    /// read, for a value held as its bytes and for one held as a reference.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCalledAgainWithoutAMember_ShouldNotKeepTheEarlierValue()
    {
        TwoValueModel first = YamlSerializer.Deserialize<TwoValueModel>("Text: 1\nValue: 7\nWord: x\n")!;
        TwoValueModel second = YamlSerializer.Deserialize<TwoValueModel>("Text: 2\n")!;

        Assert.AreEqual(7, first.Value);
        Assert.AreEqual("x", first.Word);
        Assert.AreEqual(2, second.Text);
        Assert.AreEqual(0, second.Value);
        Assert.IsNull(second.Word);
    }

    /// <summary>
    /// Verifies that objects nested more deeply than the levels the thread's buffers first hold are all read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectsNestDeeperThanThePoolFirstHolds_ShouldReadEveryLevel()
    {
        const int depth = 20;

        TreeModel model = YamlSerializer.Deserialize<TreeModel>(TreeDocument(depth))!;

        TreeModel? node = model;
        for (int i = 0; i < depth; i++)
        {
            Assert.IsNotNull(node);
            Assert.AreEqual(i, node.Value);
            node = node.Child;
        }

        Assert.IsNull(node);
        Assert.AreEqual(0, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that, after a member's converter has read too few or too many tokens of its value and of the members
    /// after it, the object reads on from the token the converter stopped on: it binds the members it then meets by
    /// name, and stops at the first end of a mapping or of the document it meets.
    /// </summary>
    /// <param name="tokens">The number of tokens the converter reads past the start of its mapping value.</param>
    /// <param name="expectedB">The value <c>B</c> is expected to be bound to.</param>
    /// <param name="expectedC">The value <c>C</c> is expected to be bound to.</param>
    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(2, 0, 0)]
    [DataRow(4, 0, 0)]
    [DataRow(5, 3, 4)]
    [DataRow(7, 0, 4)]
    [DataRow(9, 0, 0)]
    [DataRow(10, 0, 0)]
    [DataRow(11, 0, 0)]
    public void Deserialize_WhenMemberConverterReadsTooFewOrTooManyTokens_ShouldReadOnFromWhereItStopped(int tokens, int expectedB, int expectedC)
    {
        var options = new YamlSerializerOptions { Converters = { new TokenSkippingConverter(tokens) } };

        MisreadOuter model = YamlSerializer.Deserialize<MisreadOuter>("A:\n  x: 1\n  y: 2\nB: 3\nC: 4\n", options)!;

        Assert.IsNotNull(model.A);
        Assert.AreEqual(expectedB, model.B, "B");
        Assert.AreEqual(expectedC, model.C, "C");
    }

    /// <summary>
    /// Verifies that, after a member's converter has stopped on a property name, or inside a sequence, the object reads
    /// on from there and meets a value where it expects a property name, which it cannot read as one, throwing
    /// <see cref="InvalidOperationException" />.
    /// </summary>
    /// <param name="yaml">The document, whose member <c>A</c> the converter reads.</param>
    /// <param name="tokens">The number of tokens the converter reads past the start of its value.</param>
    [TestMethod]
    [DataRow("A:\n  x: 1\n  y: 2\nB: 3\nC: 4\n", 1)]
    [DataRow("A:\n  x: 1\n  y: 2\nB: 3\nC: 4\n", 3)]
    [DataRow("A:\n  x: 1\n  y: 2\nB: 3\nC: 4\n", 6)]
    [DataRow("A:\n  x: 1\n  y: 2\nB: 3\nC: 4\n", 8)]
    [DataRow("A: [1, 2]\nB: 3\n", 0)]
    [DataRow("A: [x, y]\nB: 3\n", 0)]
    public void Deserialize_WhenMemberConverterStopsOnANameOrInASequence_ShouldThrowInvalidOperationException(string yaml, int tokens)
    {
        var options = new YamlSerializerOptions { Converters = { new TokenSkippingConverter(tokens) } };

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = YamlSerializer.Deserialize<MisreadOuter>(yaml, options);
        });
    }

    /// <summary>
    /// Verifies that a deserialized callback that reads another object of the same type while its own object is
    /// being bound reads both objects.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenCallbackReadsTheSameType_ShouldReadBothObjects()
    {
        CallbackReaderModel model = YamlSerializer.Deserialize<CallbackReaderModel>("Depth: 2\nName: outer\n")!;

        Assert.AreEqual("outer", model.Name);
        Assert.IsNotNull(model.Copy);
        Assert.AreEqual(1, model.Copy.Depth);
        Assert.AreEqual("inner", model.Copy.Name);
        Assert.IsNotNull(model.Copy.Copy);
        Assert.AreEqual(0, model.Copy.Copy.Depth);
        Assert.IsNull(model.Copy.Copy.Copy);
    }

    /// <summary>
    /// Verifies that a setter that reads another object of the same type while its own object's members are being
    /// assigned reads both objects, and the members assigned after it.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSetterReadsTheSameType_ShouldReadBothObjects()
    {
        SetterReaderModel model = YamlSerializer.Deserialize<SetterReaderModel>("Depth: 1\nName: outer\n")!;

        Assert.AreEqual("outer", model.Name);
        Assert.IsNotNull(model.Copy);
        Assert.AreEqual("inner", model.Copy.Name);
        Assert.IsNull(model.Copy.Copy);
    }

    /// <summary>
    /// Verifies that a read that fails in a nested object gives back every buffer it was lent, with the failure's path
    /// naming the nested member, and that the next read is unaffected.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNestedReadFails_ShouldGiveBackEveryBufferAndReadTheNextDocument()
    {
        int before = MemberBuffer.RentedCount;

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<TreeModel>("Value: 1\nChild:\n  Child:\n    Value: bad\n");
        });

        Assert.AreEqual("Child.Child.Value", ex.Path);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
        TreeModel model = YamlSerializer.Deserialize<TreeModel>("Value: 1\nChild:\n  Value: 2\n")!;
        Assert.AreEqual(1, model.Value);
        Assert.IsNotNull(model.Child);
        Assert.AreEqual(2, model.Child.Value);
        Assert.IsNull(model.Child.Child);
    }

    /// <summary>
    /// Verifies that a read that fails does not keep alive a value it had read before the failure.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenReadFails_ShouldNotKeepTheValuesReadAlive()
    {
        WeakReference read = ReadTrackedThenFail();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(read.IsAlive);
    }

    /// <summary>
    /// Verifies that many threads reading at once each read their own document, each holding its buffers through
    /// setters that yield the thread to the others.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenManyThreadsReadAtOnce_ShouldReadEachDocument()
    {
        var failures = new ConcurrentQueue<string>();

        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 8 }, thread =>
        {
            for (int i = 0; i < 100; i++)
            {
                int value = (thread * 1000) + i;
                ContendedModel model = YamlSerializer.Deserialize<ContendedModel>($"First: {value}\nSecond: {value + 1}\nChild:\n  First: {value + 2}\n  Second: {value + 3}\n")!;
                if (model.First != value || model.Second != value + 1 || model.Child?.First != value + 2 || model.Child.Second != value + 3 || model.Child.Child is not null)
                    failures.Enqueue($"thread {thread} read {model.First} for {value}");
            }
        });

        Assert.IsEmpty(failures, string.Join("; ", failures.Take(5)));
    }

    /// <summary>
    /// Verifies that a type with exactly <see cref="MemberBuffer.MaxRetainedSlotCount" /> members, whose buffer is kept
    /// for reuse, has every member read, a nested object among them.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTypeHasMaxRetainedSlotCountMembers_ShouldReadEveryMember() =>
        AssertWideTypeReads(MemberBuffer.MaxRetainedSlotCount);

    /// <summary>
    /// Verifies that a type with one member more than <see cref="MemberBuffer.MaxRetainedSlotCount" />, whose buffer is
    /// created for each read, has every member read, a nested object among them.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTypeHasMoreThanMaxRetainedSlotCountMembers_ShouldReadEveryMember() =>
        AssertWideTypeReads(MemberBuffer.MaxRetainedSlotCount + 1);

    /// <summary>
    /// Verifies that a member whose value, with the member beside it, takes exactly
    /// <see cref="MemberBuffer.MaxRetainedRawLength" /> bytes is read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenMemberValuesTakeMaxRetainedRawLength_ShouldReadThem()
    {
        RawAtLimitModel model = YamlSerializer.Deserialize<RawAtLimitModel>("Value: -9\nText: 5\n", LargeValueOptions())!;

        Assert.AreEqual(-9L, model.Value.First);
        Assert.AreEqual(5, model.Text);
    }

    /// <summary>
    /// Verifies that a member whose value, with the member beside it, takes more than
    /// <see cref="MemberBuffer.MaxRetainedRawLength" /> bytes is read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenMemberValuesTakeMoreThanMaxRetainedRawLength_ShouldReadThem()
    {
        int before = MemberBuffer.RentedCount;

        RawBeyondLimitModel model = YamlSerializer.Deserialize<RawBeyondLimitModel>("Value: -9\nText: 5\n", LargeValueOptions())!;

        Assert.AreEqual(-9L, model.Value.First);
        Assert.AreEqual(5, model.Text);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that sequences with as many elements as the list the thread keeps holds, and with one more, are read in
    /// full and in order, one after the other.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSequencesReachTheKeptListsCapacity_ShouldReadEveryElement()
    {
        foreach (int count in (int[])[ElementListCache<int>.MaxRetainedCapacity, ElementListCache<int>.MaxRetainedCapacity + 1, 3])
        {
            string text = "Numbers: [" + string.Join(", ", Enumerable.Range(0, count)) + "]\n";

            ArrayModel model = YamlSerializer.Deserialize<ArrayModel>(text)!;

            Assert.HasCount(count, model.Numbers);
            for (int i = 0; i < count; i++)
                Assert.AreEqual(i, model.Numbers[i]);
        }
    }

    /// <summary>
    /// Verifies that sequences of the same element type nested within each other, which each take a list of their own,
    /// are read in full, and that a read whose sequence fails part way does not affect the next.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSequencesOfTheSameElementTypeNest_ShouldReadEveryLevel()
    {
        NodeModel model = YamlSerializer.Deserialize<NodeModel>("Name: 1\nChildren:\n  - Name: 2\n    Children:\n      - Name: 3\n  - Name: 4\n")!;

        Assert.AreEqual(1, model.Name);
        Assert.HasCount(2, model.Children);
        Assert.AreEqual(2, model.Children[0].Name);
        Assert.AreEqual(3, model.Children[0].Children.Single().Name);
        Assert.AreEqual(4, model.Children[1].Name);
        Assert.IsEmpty(model.Children[1].Children);

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<NodeModel>("Children:\n  - Name: 2\n  - Name: x\n");
        });

        Assert.AreEqual("Children[1].Name", ex.Path);
        NodeModel next = YamlSerializer.Deserialize<NodeModel>("Name: 6\nChildren:\n  - Name: 5\n")!;
        Assert.AreEqual(6, next.Name);
        Assert.AreEqual(5, next.Children.Single().Name);
    }

    /// <summary>
    /// Verifies that a member whose value does not convert to the type of the constructor parameter it is bound to is
    /// reported with the member's path and the parameter's type, and with the conversion the boxed member value fails
    /// with, naming the member value's type and then the parameter's on every framework, as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenConstructorParameterTypeDiffersFromMember_ShouldReportTheMemberAndTheParameterType()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<CtorMismatchModel>("Count: 5\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Count", ex.Path);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
        Assert.AreEqual("Unable to cast object of type 'System.Int64' to type 'System.Int32'.", ex.InnerException.Message);
    }

    /// <summary>
    /// Verifies that a member whose value does not convert to the type of its constructor parameter, in an object an
    /// array member holds, is reported with the path of the member through the array and its element.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNestedConstructorParameterTypeDiffersFromMember_ShouldReportTheMemberPath()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<CtorMismatchHolder>("Items:\n  - {}\n  - Count: 5\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Items[1].Count", ex.Path);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a constructor parameter that is the nullable form of its member's type takes the member's value,
    /// and that a member left out passes the parameter's default.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenConstructorParameterIsNullableOfMemberType_ShouldPassTheValueOrTheDefault()
    {
        CtorNullableModel present = YamlSerializer.Deserialize<CtorNullableModel>("Name: a\nCount: 5\n")!;
        CtorNullableModel absent = YamlSerializer.Deserialize<CtorNullableModel>("Name: b\n")!;

        Assert.AreEqual(5, present.Count);
        Assert.AreEqual("a", present.Name);
        Assert.AreEqual(-1, absent.Count);
        Assert.AreEqual("b", absent.Name);
    }

    /// <summary>
    /// Verifies that a converter that reads a member's type only as an object, and returns a value of another type, is
    /// reported as soon as the member is read, with the member's type, path and position, and with the conversion the
    /// value fails with as the inner exception, before any later member is read.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherType_ShouldReportTheMemberWhenItIsRead()
    {
        BindingLog.Clear();

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseModel>("Count: x\nName: 1\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Count", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
        Assert.AreEqual("Unable to cast object of type 'System.String' to type 'System.Int32'.", ex.InnerException.Message);
        CollectionAssert.AreEqual(new[] { "read:Count" }, BindingLog);
    }

    /// <summary>
    /// Verifies that the value of another type that a converter returned for a member is reported before a later
    /// member that cannot be converted, in document order.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherTypeAndALaterMemberIsMalformed_ShouldReportTheEarlierMember()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseModel>("Count: x\nOther: abc\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Count", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that a converter that reads a member's type only as an object, and returns a value of another type for
    /// a member of an object an array member holds, is reported with the path of the member through the array and its
    /// element.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNestedObjectConverterReturnsAnotherType_ShouldReportTheMemberPath()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseHolder>("Children:\n  - Count: 1\n  - Count: x\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Children[1].Count", ex.Path);
        Assert.AreEqual(3, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a value of another type that a member's converter returns is passed to the constructor parameter
    /// the member is bound to when the parameter's type takes it, although the member's own type does not.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherTypeThatTheConstructorParameterTakes_ShouldPassTheValue()
    {
        BindingLog.Clear();

        _ = YamlSerializer.Deserialize<LooseCtorModel>("Count: x\n");

        CollectionAssert.AreEqual(new[] { "read:Count", "ctor:x" }, BindingLog);
    }

    /// <summary>
    /// Verifies that a value of another type that a member's converter returns is reported as soon as the member is
    /// read when the constructor parameter the member is bound to does not take it either, with the parameter's type,
    /// the member's path and position, and with the conversion the value fails with as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherTypeThatTheConstructorParameterRejects_ShouldReportTheMemberWhenItIsRead()
    {
        BindingLog.Clear();

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseIntCtorModel>("Count: x\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Count", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
        CollectionAssert.AreEqual(new[] { "read:Count" }, BindingLog);
    }

    /// <summary>
    /// Verifies that a value of another type that a member's converter returns is ignored, as every value read for it
    /// is, when the member has no setter, is bound to no constructor parameter and is not populated.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherTypeForAMemberWithoutASetter_ShouldIgnoreTheValue()
    {
        LooseGetOnlyModel model = YamlSerializer.Deserialize<LooseGetOnlyModel>("Count: x\n")!;

        Assert.AreEqual(7, model.Count);
    }

    /// <summary>
    /// Verifies that a collection of another type that a converter returns for a populated member is added to the
    /// collection the member holds, as it always was.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherCollectionTypeForAPopulatedMember_ShouldAddItsElements()
    {
        ArrayReturningModel model = YamlSerializer.Deserialize<ArrayReturningModel>("Items:\n  - 2\n  - 3\n")!;

        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, model.Items);
    }

    /// <summary>
    /// Verifies that a value of another type that a converter returns for a populated member, which is not a collection
    /// and so cannot be added to the value the member holds, is reported as soon as the member is read, with the
    /// member's type, path and position, and with the conversion the value fails with as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherTypeForAPopulatedMember_ShouldReportTheMemberWhenItIsRead()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LoosePopulatedModel>("Count: x\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Count", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
        Assert.AreEqual("Unable to cast object of type 'System.String' to type 'System.Int32'.", ex.InnerException.Message);
    }

    /// <summary>
    /// Verifies that a collection of another type that a converter returns for a populated member, which holds no
    /// collection to add its elements to, and which the member's type does not take, is reported when it is assigned,
    /// with the member's type and path, and with the conversion the value fails with as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsAnotherCollectionTypeForAPopulatedMemberHoldingNone_ShouldReportTheMember()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<ArrayReplacingModel>("Items:\n  - 2\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Collections.Generic.List`1[System.Int32]'.", ex.Message);
        Assert.AreEqual("Items", ex.Path);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
        Assert.AreEqual("Unable to cast object of type 'System.Int32[]' to type 'System.Collections.Generic.List`1[System.Int32]'.", ex.InnerException.Message);
    }

    /// <summary>
    /// Verifies that a collection of another type that a converter returns for a populated member holding none, of an
    /// object a populated member holds, is reported when it is assigned with the path of the member through that
    /// object.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNestedObjectConverterReturnsAnotherCollectionTypeForAPopulatedMemberHoldingNone_ShouldReportTheMemberPath()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<ArrayReplacingHolder>("Inner:\n  Items:\n    - 2\n");
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Collections.Generic.List`1[System.Int32]'.", ex.Message);
        Assert.AreEqual("Inner.Items", ex.Path);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a converter that reads a sequence's element type only as an object, and returns a value of another
    /// type for an element, is reported with the element's type, path and position, and with the conversion the value
    /// fails with as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenElementConverterReturnsAnotherType_ShouldReportTheElement()
    {
        var options = new YamlSerializerOptions { Converters = { new LooseConverter() } };

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseContainersModel>("Values:\n  - 1\n  - x\n", options);
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Values[1]", ex.Path);
        Assert.AreEqual(3, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
        Assert.AreEqual("Unable to cast object of type 'System.String' to type 'System.Int32'.", ex.InnerException.Message);
    }

    /// <summary>
    /// Verifies that a converter that reads a sequence's value-type element only as an object, and returns
    /// <see langword="null" /> for an element, is reported with the element's type, path and position.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenElementConverterReturnsNull_ShouldReportTheElement()
    {
        var options = new YamlSerializerOptions { Converters = { new LooseConverter() } };

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseContainersModel>("Values:\n  - 1\n  - []\n", options);
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Values[1]", ex.Path);
        Assert.AreEqual(3, ex.LineNumber);
        Assert.IsNull(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a converter that reads a dictionary's value type only as an object, and returns a value of another
    /// type for an entry, is reported with the value's type, the entry's path and position, and with the conversion the
    /// value fails with as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenDictionaryValueConverterReturnsAnotherType_ShouldReportTheEntry()
    {
        var options = new YamlSerializerOptions { Converters = { new LooseConverter() } };

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseContainersModel>("Map:\n  a: 1\n  b: x\n", options);
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Map.b", ex.Path);
        Assert.AreEqual(3, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a converter that reads the underlying type of a nullable member only as an object, and returns a
    /// value of another type, is reported with the underlying type, the member's path and position, and with the
    /// conversion the value fails with as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenNullableUnderlyingConverterReturnsAnotherType_ShouldReportTheMember()
    {
        var options = new YamlSerializerOptions { Converters = { new LooseConverter() } };

        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<LooseContainersModel>("Maybe: x\n", options);
        });

        Assert.AreEqual("The scalar value cannot be converted to the requested type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Maybe", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<InvalidCastException>(ex.InnerException);
    }

    /// <summary>
    /// Verifies that a converter that reads a value-type member only as an object, and returns
    /// <see langword="null" />, assigns the member type's default.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenObjectConverterReturnsNull_ShouldAssignTheDefault()
    {
        LooseModel model = YamlSerializer.Deserialize<LooseModel>("Count: []\nName: 1\n")!;

        Assert.AreEqual(0, model.Count);
        Assert.AreEqual(1, model.Name);
    }

    /// <summary>
    /// Verifies that the members of a struct are assigned on the instance returned, in declaration order, between its
    /// callbacks.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTypeIsAStruct_ShouldAssignMembersOnTheInstanceInDeclarationOrder()
    {
        BindingLog.Clear();

        StructModel model = YamlSerializer.Deserialize<StructModel>("A: 1\nB: b\n");

        Assert.AreEqual(1, model.A);
        Assert.AreEqual("b", model.B);
        CollectionAssert.AreEqual(new[] { "deserializing", "B=b", "A=1", "deserialized" }, BindingLog);
    }

    /// <summary>
    /// Verifies that an integer outside the range of an <see cref="int" /> member reports the value and the type, with
    /// the member's path and position and the exception its text's conversion throws as the inner exception.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenIntegerOverflowsInt_ShouldReportTheTextConversionsOverflow()
    {
        YamlSerializationException ex = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<TwoValueModel>("Text: 2147483648\n");
        });

        Assert.AreEqual("The numeric value '2147483648' is outside the range of the target type 'System.Int32'.", ex.Message);
        Assert.AreEqual("Text", ex.Path);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.IsNotNull(ex.InnerException);
        Assert.IsInstanceOfType<OverflowException>(ex.InnerException);
        Assert.AreEqual(TextOverflowMessage(), ex.InnerException.Message);
    }

    /// <summary>
    /// Gets the type of <paramref name="memberCount" /> public fields, emitted once per count: a
    /// <see cref="TreeModel" /> field named <c>Child</c>, and integer fields named <c>M000</c> on.
    /// </summary>
    /// <param name="memberCount">The number of fields, the nested object's among them.</param>
    /// <returns>The type.</returns>
    internal static Type WideType(int memberCount) =>
        s_wideTypes.GetOrAdd(memberCount, static count =>
        {
            AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("WideTypes" + count.ToString(CultureInfo.InvariantCulture)), AssemblyBuilderAccess.Run);
            TypeBuilder type = assembly.DefineDynamicModule("WideTypes").DefineType("Wide" + count.ToString(CultureInfo.InvariantCulture), TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);
            for (int i = 0; i < count - 1; i++)
                _ = type.DefineField(FieldName(i), typeof(int), FieldAttributes.Public);

            _ = type.DefineField("Child", typeof(TreeModel), FieldAttributes.Public);
            _ = type.DefineDefaultConstructor(MethodAttributes.Public);
            return type.CreateType();
        });

    /// <summary>
    /// Gets the name of an emitted integer field.
    /// </summary>
    /// <param name="index">The field's index.</param>
    /// <returns>The name.</returns>
    private static string FieldName(int index) =>
        "M" + index.ToString("D3", CultureInfo.InvariantCulture);

    /// <summary>
    /// Builds a document of <paramref name="depth" /> nested mappings, each holding its depth as its value.
    /// </summary>
    /// <param name="depth">The number of mappings.</param>
    /// <returns>The document.</returns>
    private static string TreeDocument(int depth)
    {
        var text = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            string indent = new(' ', 2 * i);
            if (i > 0)
                text.Append(new string(' ', 2 * (i - 1))).Append("Child:\n");

            text.Append(indent).Append("Value: ").Append(i).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Asserts that a document holding every member of an emitted wide type, the nested object and each integer field
    /// set to its index, reads into the type, and that every buffer is given back.
    /// </summary>
    /// <param name="memberCount">The number of fields, the nested object's among them.</param>
    private static void AssertWideTypeReads(int memberCount)
    {
        Type type = WideType(memberCount);
        var text = new StringBuilder();
        for (int i = 0; i < memberCount - 1; i++)
            text.Append(FieldName(i)).Append(": ").Append(i).Append('\n');

        text.Append("Child:\n  Value: -1\n");
        int before = MemberBuffer.RentedCount;
        object model = YamlSerializer.Deserialize(Encoding.UTF8.GetBytes(text.ToString()), type, new YamlSerializerOptions { IncludeFields = true })!;

        for (int i = 0; i < memberCount - 1; i++)
            Assert.AreEqual(i, type.GetField(FieldName(i))!.GetValue(model), FieldName(i));

        var child = (TreeModel?)type.GetField("Child")!.GetValue(model);
        Assert.IsNotNull(child);
        Assert.AreEqual(-1, child.Value);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Gets the message of the exception that converting the text of an integer outside the range of an
    /// <see cref="int" /> throws.
    /// </summary>
    /// <returns>The message.</returns>
    private static string TextOverflowMessage()
    {
        try
        {
            _ = Convert.ChangeType("2147483648", typeof(int), CultureInfo.InvariantCulture);
        }
        catch (OverflowException overflow)
        {
            return overflow.Message;
        }

        throw new InvalidOperationException("The conversion did not overflow.");
    }

    /// <summary>
    /// Gets options that convert the large values of the raw-length models.
    /// </summary>
    /// <returns>The options.</returns>
    private static YamlSerializerOptions LargeValueOptions() =>
        new() { Converters = { new LargeValueConverter<RawAtLimit>(), new LargeValueConverter<RawBeyondLimit>() } };

    /// <summary>
    /// Reads a document whose first member, read through a converter that tracks it, is followed by a malformed member,
    /// from a method of its own, so that no local of the caller keeps the tracked value alive.
    /// </summary>
    /// <returns>A weak reference to the value read before the failure.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ReadTrackedThenFail()
    {
        var converter = new TrackingConverter();
        var options = new YamlSerializerOptions { Converters = { converter } };

        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<TrackedModel>("First: 1\nSecond: x\n", options);
        });

        Assert.IsNotNull(converter.Last);
        return converter.Last;
    }

    /// <summary>
    /// A model whose members are declared in another order than the document lists their keys.
    /// </summary>
    private sealed class DeclarationOrderModel : IOnDeserializing, IOnDeserialized
    {
        /// <summary>The value of <see cref="Zeta" />.</summary>
        private int _zeta;

        /// <summary>The value of <see cref="Alpha" />.</summary>
        private string? _alpha;

        /// <summary>The value of <see cref="Mid" />.</summary>
        private long _mid;

        /// <summary>
        /// Initializes a new instance of the <see cref="DeclarationOrderModel" /> class, logging the construction.
        /// </summary>
        public DeclarationOrderModel() => BindingLog.Add("ctor");

        /// <summary>
        /// Gets or sets the member declared first, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public int Zeta
        {
            get => _zeta;
            set
            {
                BindingLog.Add("Zeta=" + value.ToString(CultureInfo.InvariantCulture));
                _zeta = value;
            }
        }

        /// <summary>
        /// Gets or sets the member declared second, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public string? Alpha
        {
            get => _alpha;
            set
            {
                BindingLog.Add("Alpha=" + value);
                _alpha = value;
            }
        }

        /// <summary>
        /// Gets or sets the member declared third, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public long Mid
        {
            get => _mid;
            set
            {
                BindingLog.Add("Mid=" + value.ToString(CultureInfo.InvariantCulture));
                _mid = value;
            }
        }

        /// <inheritdoc />
        public void OnDeserializing() => BindingLog.Add("deserializing");

        /// <inheritdoc />
        public void OnDeserialized() => BindingLog.Add("deserialized");
    }

    /// <summary>
    /// A model whose first member's setter throws and whose second member is an integer.
    /// </summary>
    private sealed class ThrowingSetterModel
    {
        /// <summary>
        /// Gets or sets a member whose setter throws.
        /// </summary>
        /// <value>The value, which cannot be set.</value>
        public string? Alpha
        {
            get => null;
            set => throw new InvalidOperationException("Alpha");
        }

        /// <summary>
        /// Gets or sets an integer member.
        /// </summary>
        /// <value>The value.</value>
        public int Zeta { get; set; }
    }

    /// <summary>
    /// A model whose second member's setter throws.
    /// </summary>
    private sealed class ThrowingMiddleModel
    {
        /// <summary>
        /// Gets or sets the first member, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public int First
        {
            get => 0;
            set => BindingLog.Add("First=" + value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Gets or sets the second member, whose setter throws.
        /// </summary>
        /// <value>The value, which cannot be set.</value>
        public int Second
        {
            get => 0;
            set => throw new InvalidOperationException("Second");
        }

        /// <summary>
        /// Gets or sets the third member, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public int Third
        {
            get => 0;
            set => BindingLog.Add("Third=" + value.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// A model with values held as their bytes and one held as a reference.
    /// </summary>
    private sealed class TwoValueModel
    {
        /// <summary>
        /// Gets or sets an integer member.
        /// </summary>
        /// <value>The value.</value>
        public int Text { get; set; }

        /// <summary>
        /// Gets or sets another integer member.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <summary>
        /// Gets or sets a text member.
        /// </summary>
        /// <value>The value.</value>
        public string? Word { get; set; }
    }

    /// <summary>
    /// A model with an array member.
    /// </summary>
    private sealed class ArrayModel
    {
        /// <summary>
        /// Gets or sets the array.
        /// </summary>
        /// <value>The numbers.</value>
        public int[] Numbers { get; set; } = [];
    }

    /// <summary>
    /// A node of a chain of objects of one type.
    /// </summary>
    internal sealed class TreeModel
    {
        /// <summary>
        /// Gets or sets the node's value.
        /// </summary>
        /// <value>The value.</value>
        public int Value { get; set; }

        /// <summary>
        /// Gets or sets the next node, or <see langword="null" />.
        /// </summary>
        /// <value>The next node.</value>
        public TreeModel? Child { get; set; }
    }

    /// <summary>
    /// A node whose setters yield the thread, so that a read holds its buffers while the other threads run.
    /// </summary>
    private sealed class ContendedModel
    {
        /// <summary>The value of <see cref="First" />.</summary>
        private int _first;

        /// <summary>The value of <see cref="Second" />.</summary>
        private int _second;

        /// <summary>
        /// Gets or sets the node's first value, yielding the thread before it is stored.
        /// </summary>
        /// <value>The value.</value>
        public int First
        {
            get => _first;
            set
            {
                _ = Thread.Yield();
                _first = value;
            }
        }

        /// <summary>
        /// Gets or sets the node's second value, yielding the thread before it is stored.
        /// </summary>
        /// <value>The value.</value>
        public int Second
        {
            get => _second;
            set
            {
                _ = Thread.Yield();
                _second = value;
            }
        }

        /// <summary>
        /// Gets or sets the next node, or <see langword="null" />.
        /// </summary>
        /// <value>The next node.</value>
        public ContendedModel? Child { get; set; }
    }

    /// <summary>
    /// A node of a tree whose children are an array of nodes.
    /// </summary>
    private sealed class NodeModel
    {
        /// <summary>
        /// Gets or sets the node's name.
        /// </summary>
        /// <value>The name.</value>
        public int Name { get; set; }

        /// <summary>
        /// Gets or sets the node's children.
        /// </summary>
        /// <value>The children.</value>
        public NodeModel[] Children { get; set; } = [];
    }

    /// <summary>
    /// A model whose deserialized callback reads a copy of itself with a smaller depth, until the depth is zero.
    /// </summary>
    private sealed class CallbackReaderModel : IOnDeserialized
    {
        /// <summary>
        /// Gets or sets the number of copies still to read.
        /// </summary>
        /// <value>The depth.</value>
        public int Depth { get; set; }

        /// <summary>
        /// Gets or sets the model's name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets the copy the callback read, or <see langword="null" />.
        /// </summary>
        /// <value>The copy.</value>
        [Bodu.Text.Serialization.Ignore]
        public CallbackReaderModel? Copy { get; private set; }

        /// <inheritdoc />
        public void OnDeserialized()
        {
            if (Depth > 0)
                Copy = YamlSerializer.Deserialize<CallbackReaderModel>($"Depth: {Depth - 1}\nName: inner\n");
        }
    }

    /// <summary>
    /// A model whose depth setter reads a copy of the model while the members are assigned.
    /// </summary>
    private sealed class SetterReaderModel
    {
        /// <summary>The value of <see cref="Depth" />.</summary>
        private int _depth;

        /// <summary>
        /// Gets or sets the number of copies to read, reading one when it is set above zero.
        /// </summary>
        /// <value>The depth.</value>
        public int Depth
        {
            get => _depth;
            set
            {
                _depth = value;
                if (value > 0)
                    Copy = YamlSerializer.Deserialize<SetterReaderModel>($"Depth: {value - 1}\nName: inner\n");
            }
        }

        /// <summary>
        /// Gets or sets the model's name, assigned after the depth.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets the copy the setter read, or <see langword="null" />.
        /// </summary>
        /// <value>The copy.</value>
        [Bodu.Text.Serialization.Ignore]
        public SetterReaderModel? Copy { get; private set; }
    }

    /// <summary>
    /// A model of a tracked value followed by an integer.
    /// </summary>
    private sealed class TrackedModel
    {
        /// <summary>
        /// Gets or sets the tracked value.
        /// </summary>
        /// <value>The value.</value>
        public Tracked? First { get; set; }

        /// <summary>
        /// Gets or sets an integer member.
        /// </summary>
        /// <value>The value.</value>
        public int Second { get; set; }
    }

    /// <summary>
    /// A value whose life the tracking converter follows.
    /// </summary>
    private sealed class Tracked
    {
        /// <summary>
        /// Gets or sets the integer read for it.
        /// </summary>
        /// <value>The integer.</value>
        public long Value { get; set; }
    }

    /// <summary>
    /// Reads a <see cref="Tracked" /> from an integer and keeps a weak reference to the last one read.
    /// </summary>
    private sealed class TrackingConverter : YamlConverter<Tracked>
    {
        /// <summary>
        /// Gets a weak reference to the last value read, or <see langword="null" />.
        /// </summary>
        /// <value>The weak reference.</value>
        public WeakReference? Last { get; private set; }

        /// <inheritdoc />
        public override Tracked Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
        {
            var value = new Tracked { Value = reader.GetInt64() };
            Last = new WeakReference(value);
            return value;
        }

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, Tracked value, YamlSerializerOptions options) =>
            writer.WriteInteger(value.Value);
    }

    /// <summary>
    /// A model bound through a constructor whose parameter is an <see cref="int" /> while its member is a
    /// <see cref="long" />.
    /// </summary>
    private sealed class CtorMismatchModel
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CtorMismatchModel" /> class.
        /// </summary>
        /// <param name="count">The count, bound to <see cref="Count" />.</param>
        public CtorMismatchModel(int count = 4) => Count = count;

        /// <summary>
        /// Gets the count.
        /// </summary>
        /// <value>The count.</value>
        public long Count { get; }
    }

    /// <summary>
    /// A model bound through a constructor whose parameter is a nullable <see cref="int" /> while its member is an
    /// <see cref="int" />.
    /// </summary>
    private sealed class CtorNullableModel
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CtorNullableModel" /> class.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="count">The count, or <see langword="null" />.</param>
        public CtorNullableModel(string name, int? count = null)
        {
            Name = name;
            Count = count ?? -1;
        }

        /// <summary>
        /// Gets the name.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; }

        /// <summary>
        /// Gets the count, or <c>-1</c> when none was passed.
        /// </summary>
        /// <value>The count.</value>
        public int Count { get; }
    }

    /// <summary>
    /// A model whose integer members are read through a converter of objects.
    /// </summary>
    private sealed class LooseModel
    {
        /// <summary>
        /// Gets or sets a member read through the loose converter.
        /// </summary>
        /// <value>The value.</value>
        [Converter(typeof(LooseConverter))]
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets another member read through the loose converter.
        /// </summary>
        /// <value>The value.</value>
        [Converter(typeof(LooseConverter))]
        public int Name { get; set; }

        /// <summary>
        /// Gets or sets an integer member read through its own converter.
        /// </summary>
        /// <value>The value.</value>
        public int Other { get; set; }
    }

    /// <summary>
    /// Reads an integer member as an object: an integer as an <see cref="int" />, a string as its text, and any other
    /// value as <see langword="null" />, logging each member read.
    /// </summary>
    private sealed class LooseConverter : YamlConverter<object>
    {
        /// <inheritdoc />
        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert == typeof(int) || typeToConvert == typeof(object);

        /// <inheritdoc />
        public override object Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
        {
            BindingLog.Add(BindingLog.Count == 0 ? "read:Count" : "read:Name");
            if (reader.TokenType == YamlTokenType.Integer)
                return (int)reader.GetInt64();

            if (reader.TokenType == YamlTokenType.String)
                return reader.GetString();

            reader.Skip();
            return null!;
        }

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, object value, YamlSerializerOptions options) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A model holding objects bound through a constructor whose parameter is of another type than its member.
    /// </summary>
    private sealed class CtorMismatchHolder
    {
        /// <summary>
        /// Gets or sets the objects.
        /// </summary>
        /// <value>The objects.</value>
        public CtorMismatchModel[] Items { get; set; } = [];
    }

    /// <summary>
    /// A model holding objects whose integer members are read through a converter of objects.
    /// </summary>
    private sealed class LooseHolder
    {
        /// <summary>
        /// Gets or sets the objects.
        /// </summary>
        /// <value>The objects.</value>
        public LooseModel[] Children { get; set; } = [];
    }

    /// <summary>
    /// A model bound through a constructor whose parameter takes any object, while its member, read through a
    /// converter of objects, is an <see cref="int" />.
    /// </summary>
    private sealed class LooseCtorModel
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="LooseCtorModel" /> class, logging the argument passed.
        /// </summary>
        /// <param name="count">The value read for <see cref="Count" />.</param>
        public LooseCtorModel(object? count) => BindingLog.Add("ctor:" + count);

        /// <summary>
        /// Gets the count, which the constructor does not set.
        /// </summary>
        /// <value>Zero.</value>
        [Converter(typeof(LooseConverter))]
        public int Count { get; }
    }

    /// <summary>
    /// A model bound through a constructor whose parameter is an <see cref="int" />, as its member, read through a
    /// converter of objects, is.
    /// </summary>
    private sealed class LooseIntCtorModel
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="LooseIntCtorModel" /> class, logging the argument passed.
        /// </summary>
        /// <param name="count">The value read for <see cref="Count" />.</param>
        public LooseIntCtorModel(int count)
        {
            BindingLog.Add("ctor:" + count.ToString(CultureInfo.InvariantCulture));
            Count = count;
        }

        /// <summary>
        /// Gets the count.
        /// </summary>
        /// <value>The value passed to the constructor.</value>
        [Converter(typeof(LooseConverter))]
        public int Count { get; }
    }

    /// <summary>
    /// A model whose member, read through a converter of objects, has no setter and is bound to no constructor
    /// parameter.
    /// </summary>
    private sealed class LooseGetOnlyModel
    {
        /// <summary>
        /// Gets the count.
        /// </summary>
        /// <value>Seven, which no value read replaces.</value>
        [Converter(typeof(LooseConverter))]
        public int Count { get; } = 7;
    }

    /// <summary>
    /// A model whose integer member, read through a converter of objects, is populated rather than replaced.
    /// </summary>
    private sealed class LoosePopulatedModel
    {
        /// <summary>
        /// Gets or sets the count.
        /// </summary>
        /// <value>The count.</value>
        [ObjectCreationHandling(ObjectCreationHandling.Populate)]
        [Converter(typeof(LooseConverter))]
        public int Count { get; set; }
    }

    /// <summary>
    /// A model whose list member, read through a converter that returns an array, is populated rather than replaced.
    /// </summary>
    private sealed class ArrayReturningModel
    {
        /// <summary>
        /// Gets the items, seeded with a single element and populated with the read items.
        /// </summary>
        /// <value>The items.</value>
        [ObjectCreationHandling(ObjectCreationHandling.Populate)]
        [Converter(typeof(ArrayReturningConverter))]
        public List<int> Items { get; } = [1];
    }

    /// <summary>
    /// A model whose list member, read through a converter that returns an array, is populated rather than replaced,
    /// and holds no list to add the array's elements to.
    /// </summary>
    private sealed class ArrayReplacingModel
    {
        /// <summary>
        /// Gets or sets the items, which hold no list until one is assigned.
        /// </summary>
        /// <value>The items, or <see langword="null" />.</value>
        [ObjectCreationHandling(ObjectCreationHandling.Populate)]
        [Converter(typeof(ArrayReturningConverter))]
        public List<int>? Items { get; set; }
    }

    /// <summary>
    /// A model whose member, populated rather than replaced, holds an object whose list member is read through a
    /// converter that returns an array.
    /// </summary>
    private sealed class ArrayReplacingHolder
    {
        /// <summary>
        /// Gets the object, which is populated with the members read for it.
        /// </summary>
        /// <value>The object.</value>
        [ObjectCreationHandling(ObjectCreationHandling.Populate)]
        public ArrayReplacingModel Inner { get; } = new();
    }

    /// <summary>
    /// Reads a list of integers as an object, returning the integers as an array.
    /// </summary>
    private sealed class ArrayReturningConverter : YamlConverter<object>
    {
        /// <inheritdoc />
        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert == typeof(List<int>);

        /// <inheritdoc />
        public override object Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
        {
            var items = new List<int>();
            while (reader.Read() && reader.TokenType != YamlTokenType.EndSequence)
                items.Add((int)reader.GetInt64());

            return items.ToArray();
        }

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, object value, YamlSerializerOptions options) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A model of an integer list, an integer dictionary and a nullable integer, whose integers a test reads through a
    /// converter of objects it registers.
    /// </summary>
    private sealed class LooseContainersModel
    {
        /// <summary>
        /// Gets or sets the list.
        /// </summary>
        /// <value>The list.</value>
        public List<int> Values { get; set; } = [];

        /// <summary>
        /// Gets or sets the dictionary.
        /// </summary>
        /// <value>The dictionary.</value>
        public Dictionary<string, int> Map { get; set; } = [];

        /// <summary>
        /// Gets or sets the nullable integer.
        /// </summary>
        /// <value>The nullable integer.</value>
        public int? Maybe { get; set; }
    }

    /// <summary>
    /// A struct whose members log their assignment, declared in another order than the document lists them.
    /// </summary>
    private struct StructModel : IOnDeserializing, IOnDeserialized
    {
        /// <summary>The value of <see cref="B" />.</summary>
        private string? _b;

        /// <summary>The value of <see cref="A" />.</summary>
        private int _a;

        /// <summary>
        /// Gets or sets the member declared first, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public string? B
        {
            readonly get => _b;
            set
            {
                BindingLog.Add("B=" + value);
                _b = value;
            }
        }

        /// <summary>
        /// Gets or sets the member declared second, logging the assignment.
        /// </summary>
        /// <value>The value.</value>
        public int A
        {
            readonly get => _a;
            set
            {
                BindingLog.Add("A=" + value.ToString(CultureInfo.InvariantCulture));
                _a = value;
            }
        }

        /// <inheritdoc />
        public readonly void OnDeserializing() => BindingLog.Add("deserializing");

        /// <inheritdoc />
        public readonly void OnDeserialized() => BindingLog.Add("deserialized");
    }

    /// <summary>
    /// A type with a member whose value, with the integer member beside it, takes exactly the largest number of bytes
    /// a buffer kept for reuse holds.
    /// </summary>
    internal sealed class RawAtLimitModel
    {
        /// <summary>
        /// Gets or sets an integer member.
        /// </summary>
        /// <value>The value.</value>
        public int Text { get; set; }

        /// <summary>
        /// Gets or sets the large value.
        /// </summary>
        /// <value>The value.</value>
        public RawAtLimit Value { get; set; }
    }

    /// <summary>
    /// A type with a member whose value, with the integer member beside it, takes more bytes than a buffer kept for
    /// reuse holds.
    /// </summary>
    internal sealed class RawBeyondLimitModel
    {
        /// <summary>
        /// Gets or sets an integer member.
        /// </summary>
        /// <value>The value.</value>
        public int Text { get; set; }

        /// <summary>
        /// Gets or sets the large value.
        /// </summary>
        /// <value>The value.</value>
        public RawBeyondLimit Value { get; set; }
    }

    /// <summary>
    /// A value with no references that, with the eight bytes the integer member beside it takes, makes exactly
    /// <see cref="MemberBuffer.MaxRetainedRawLength" /> bytes.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Size = MemberBuffer.MaxRetainedRawLength - 8)]
    internal struct RawAtLimit : ILargeValue
    {
        /// <inheritdoc />
        public long First { get; set; }
    }

    /// <summary>
    /// A value with no references that, with the eight bytes the integer member beside it takes, makes eight bytes
    /// more than <see cref="MemberBuffer.MaxRetainedRawLength" />.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Size = MemberBuffer.MaxRetainedRawLength)]
    internal struct RawBeyondLimit : ILargeValue
    {
        /// <inheritdoc />
        public long First { get; set; }
    }

    /// <summary>
    /// A large value whose first eight bytes hold an integer.
    /// </summary>
    internal interface ILargeValue
    {
        /// <summary>
        /// Gets or sets the integer in the value's first eight bytes.
        /// </summary>
        /// <value>The integer.</value>
        long First { get; set; }
    }

    /// <summary>
    /// Reads and writes a large value as the integer in its first eight bytes, as a converter of the value's own type,
    /// so that a buffer holds the value as its bytes.
    /// </summary>
    /// <typeparam name="T">The large value type.</typeparam>
    internal sealed class LargeValueConverter<T> : YamlConverter<T>
        where T : struct, ILargeValue
    {
        /// <inheritdoc />
        public override T Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options) =>
            new() { First = reader.GetInt64() };

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, T value, YamlSerializerOptions options) =>
            writer.WriteInteger(value.First);
    }

    /// <summary>
    /// A model whose first member a converter reads too few or too many tokens of.
    /// </summary>
    private sealed class MisreadOuter
    {
        /// <summary>
        /// Gets or sets the member the converter reads.
        /// </summary>
        /// <value>The value the converter returns.</value>
        public MisreadInner? A { get; set; }

        /// <summary>
        /// Gets or sets the second member.
        /// </summary>
        /// <value>The integer bound to it, if any.</value>
        public int B { get; set; }

        /// <summary>
        /// Gets or sets the third member.
        /// </summary>
        /// <value>The integer bound to it, if any.</value>
        public int C { get; set; }
    }

    /// <summary>
    /// The value <see cref="TokenSkippingConverter" /> returns.
    /// </summary>
    private sealed class MisreadInner
    {
    }

    /// <summary>
    /// Reads a given number of tokens past the start of a value, whatever they are, and returns a new
    /// <see cref="MisreadInner" />.
    /// </summary>
    private sealed class TokenSkippingConverter
        : YamlConverter<MisreadInner>
    {
        /// <summary>The number of tokens to read.</summary>
        private readonly int _tokens;

        /// <summary>
        /// Initializes a new instance of the <see cref="TokenSkippingConverter" /> class.
        /// </summary>
        /// <param name="tokens">The number of tokens to read.</param>
        public TokenSkippingConverter(int tokens) =>
            _tokens = tokens;

        /// <inheritdoc />
        public override MisreadInner Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
        {
            for (int i = 0; i < _tokens; i++)
                _ = reader.Read();

            return new MisreadInner();
        }

        /// <inheritdoc />
        public override void Write(Utf8YamlWriter writer, MisreadInner value, YamlSerializerOptions options) =>
            writer.WriteNull();
    }
}
