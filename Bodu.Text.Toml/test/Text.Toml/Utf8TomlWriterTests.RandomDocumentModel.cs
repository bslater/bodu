// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.RandomDocumentModel.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Chooses the operations of a random document from a model of the writer's state, mostly valid but often not, so
    /// that every check the writer makes is reached.
    /// </summary>
    /// <remarks>
    /// The model advances only through <see cref="Applied" />, which is called when an operation succeeds, so two
    /// writers that behave alike are given the same operations from the same seed.
    /// </remarks>
    private sealed class RandomDocumentModel
    {
        /// <summary>The key tables handed to tables: short, quoted and non-ASCII keys, one holding an unpaired surrogate, and one of 70 keys.</summary>
        private static readonly TomlPropertyKeys[] s_keyTables =
        [
            new(["a", "b", "c", "key", "Key"]),
            new(["with space", "q\"uote", "é", "\U0001F600", "\ud800", "dot.ted", string.Empty]),
            new(["x", "y"]),
            new([.. Enumerable.Range(0, 70).Select(i => "k" + i.ToString(CultureInfo.InvariantCulture))]),
        ];

        /// <summary>The source of randomness.</summary>
        private readonly Random _random;

        /// <summary>Whether the document favors many keys in one table, to cross the thresholds of the key checks.</summary>
        private readonly bool _wide;

        /// <summary>The open containers, innermost last: whether each is a table, whether only tables may follow in it, whether it has a pending key, how many elements or keys it holds, and its key table.</summary>
        private readonly List<(bool IsTable, bool TablesOnly, bool HasPending, int Count, TomlPropertyKeys? Keys)> _frames = [];

        /// <summary>Whether the root table has closed.</summary>
        private bool _complete;

        /// <summary>Whether the last operation opened a table, after which the next one may hand it a key table.</summary>
        private bool _justOpenedTable;

        /// <summary>
        /// Initializes a new instance of the <see cref="RandomDocumentModel" /> class.
        /// </summary>
        /// <param name="random">The source of randomness.</param>
        /// <param name="wide">Whether the document favors many keys in one table.</param>
        internal RandomDocumentModel(Random random, bool wide)
        {
            _random = random;
            _wide = wide;
        }

        /// <summary>
        /// Gets a value indicating whether the root table has closed.
        /// </summary>
        /// <value><see langword="true" /> when the document is complete; otherwise, <see langword="false" />.</value>
        internal bool IsComplete => _complete;

        /// <summary>
        /// Gets a value indicating whether the innermost container is an array declared to hold only tables.
        /// </summary>
        /// <value><see langword="true" /> when it is; otherwise, <see langword="false" />.</value>
        internal bool IsInArrayOfTables => _frames.Count > 0 && _frames[^1].TablesOnly;

        /// <summary>
        /// Chooses the next operation.
        /// </summary>
        /// <returns>The operation.</returns>
        internal RandomOperation Next()
        {
            if (_random.Next(100) == 0)
                return new RandomOperation(_random.Next(2) == 0 ? RandomOperationKind.Reset : RandomOperationKind.Flush);

            if (_justOpenedTable && _random.Next(2) == 0)
                return new RandomOperation(RandomOperationKind.UseKeys, Keys: s_keyTables[_random.Next(s_keyTables.Length)]);

            if (_frames.Count == 0)
            {
                if (!_complete && _random.Next(8) != 0)
                    return new RandomOperation(RandomOperationKind.StartTable);

                return Invalid();
            }

            (bool isTable, bool tablesOnly, bool hasPending, int count, TomlPropertyKeys? keys) = _frames[^1];
            int closing = _frames.Count > 5 ? 40 : 15;
            if (isTable)
            {
                if (!hasPending)
                {
                    int roll = _random.Next(100);
                    if (roll < (_wide ? 4 : closing))
                        return new RandomOperation(RandomOperationKind.EndTable);

                    return roll < 92 ? PropertyName(keys) : Invalid();
                }

                return _random.Next(12) == 0 ? Invalid() : Value(allowScalar: true);
            }

            if (tablesOnly && count > 0)
            {
                int roll = _random.Next(100);
                if (roll < 55)
                    return new RandomOperation(RandomOperationKind.StartTable);

                if (roll < 90)
                    return new RandomOperation(RandomOperationKind.EndArray);

                return new RandomOperation(_random.Next(2) == 0 ? RandomOperationKind.PropertyName : RandomOperationKind.EndTable, Text: "a");
            }

            int choice = _random.Next(100);
            if (choice < closing)
                return new RandomOperation(RandomOperationKind.EndArray);

            return choice < 95 ? Value(allowScalar: true) : new RandomOperation(RandomOperationKind.PropertyName, Text: "a");
        }

        /// <summary>
        /// Advances the model past an operation the writer accepted.
        /// </summary>
        /// <param name="operation">The operation.</param>
        internal void Applied(RandomOperation operation)
        {
            _justOpenedTable = false;
            switch (operation.Kind)
            {
                case RandomOperationKind.StartTable:
                    ConsumeValue();
                    _frames.Add((true, false, false, 0, null));
                    _justOpenedTable = true;
                    break;

                case RandomOperationKind.StartArray:
                case RandomOperationKind.StartArrayOfTables:
                    ConsumeValue();
                    _frames.Add((false, operation.Kind == RandomOperationKind.StartArrayOfTables, false, 0, null));
                    break;

                case RandomOperationKind.EndTable:
                case RandomOperationKind.EndArray:
                    _frames.RemoveAt(_frames.Count - 1);
                    _complete = _frames.Count == 0;
                    break;

                case RandomOperationKind.PropertyName:
                {
                    (bool isTable, bool tablesOnly, _, int count, TomlPropertyKeys? keys) = _frames[^1];
                    _frames[^1] = (isTable, tablesOnly, true, count + 1, keys);
                    break;
                }

                case RandomOperationKind.UseKeys:
                {
                    (bool isTable, bool tablesOnly, bool hasPending, int count, TomlPropertyKeys? keys) = _frames[^1];
                    _frames[^1] = (isTable, tablesOnly, hasPending, count, keys ?? operation.Keys);
                    break;
                }

                case RandomOperationKind.Reset:
                    _frames.Clear();
                    _complete = false;
                    break;

                case RandomOperationKind.Flush:
                    break;

                default:
                    ConsumeValue();
                    break;
            }
        }

        /// <summary>
        /// Records that a value was written to the innermost container: a table's pending key is consumed, and an array
        /// gains an element.
        /// </summary>
        private void ConsumeValue()
        {
            if (_frames.Count == 0)
                return;

            (bool isTable, bool tablesOnly, bool hasPending, int count, TomlPropertyKeys? keys) = _frames[^1];
            _frames[^1] = isTable ? (isTable, tablesOnly, false, count, keys) : (isTable, tablesOnly, hasPending, count + 1, keys);
        }

        /// <summary>
        /// Chooses a value: a scalar of any kind, or the start of a table or an array.
        /// </summary>
        /// <param name="allowScalar">Whether a scalar may be chosen.</param>
        /// <returns>The operation.</returns>
        private RandomOperation Value(bool allowScalar)
        {
            int roll = _random.Next(100);
            if (roll < 18 || !allowScalar)
                return new RandomOperation(RandomOperationKind.StartTable);

            if (roll < 28)
                return new RandomOperation(RandomOperationKind.StartArray);

            if (roll < 34)
                return new RandomOperation(RandomOperationKind.StartArrayOfTables);

            return Scalar();
        }

        /// <summary>
        /// Chooses a scalar of any kind, edge values among them.
        /// </summary>
        /// <returns>The operation.</returns>
        private RandomOperation Scalar()
        {
            long ticks = _random.NextInt64(DateTime.MinValue.Ticks + TimeSpan.TicksPerDay, DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay);
            switch (_random.Next(9))
            {
                case 0:
                case 1:
                    string? text = _random.Next(40) == 0
                        ? null
                        : _random.Next(2) == 0 ? RandomStrings[_random.Next(RandomStrings.Length)] : RandomText(_random, _random.Next(0, 12));
                    return new RandomOperation(RandomOperationKind.String, Text: text);

                case 2:
                    long integer = _random.Next(4) switch
                    {
                        0 => long.MinValue,
                        1 => long.MaxValue,
                        _ => _random.NextInt64(long.MinValue, long.MaxValue),
                    };
                    return new RandomOperation(RandomOperationKind.Integer, Integer: integer);

                case 3:
                    double value = _random.Next(3) == 0
                        ? new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0.0, 0.0, 1.0, 1e21 }[_random.Next(7)]
                        : BitConverter.Int64BitsToDouble(_random.NextInt64());
                    return new RandomOperation(RandomOperationKind.Float, Float: value);

                case 4:
                    return new RandomOperation(RandomOperationKind.Boolean, Integer: _random.Next(2));

                case 5:
                    return new RandomOperation(RandomOperationKind.OffsetDateTime, Integer: ticks, Offset: _random.Next(-14 * 60, (14 * 60) + 1));

                case 6:
                    return new RandomOperation(RandomOperationKind.LocalDateTime, Integer: ticks);

                case 7:
                    return new RandomOperation(RandomOperationKind.LocalDate, Integer: _random.Next(DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));

                default:
                    return new RandomOperation(RandomOperationKind.LocalTime, Integer: _random.NextInt64(TimeOnly.MaxValue.Ticks));
            }
        }

        /// <summary>
        /// Chooses a key: from the table's key table, the same text as another instance, or any other key.
        /// </summary>
        /// <param name="keys">The innermost table's key table, or <see langword="null" />.</param>
        /// <returns>The operation.</returns>
        private RandomOperation PropertyName(TomlPropertyKeys? keys)
        {
            int roll = _random.Next(100);
            string? name;
            if (keys is not null && roll < 55)
                name = keys.Names[_random.Next(keys.Names.Length)];
            else if (keys is not null && roll < 70)
                name = new string(keys.Names[_random.Next(keys.Names.Length)]);
            else if (_wide)
                name = "k" + _random.Next(0, 80).ToString(CultureInfo.InvariantCulture);
            else
                name = _random.Next(60) == 0 ? null : RandomKeys[_random.Next(RandomKeys.Length)];

            return new RandomOperation(RandomOperationKind.PropertyName, Text: name);
        }

        /// <summary>
        /// Chooses an operation that is invalid where the document stands, or is the start of a table past the root,
        /// except one that would write anything but a table into an array declared to hold only tables.
        /// </summary>
        /// <returns>The operation.</returns>
        private RandomOperation Invalid()
        {
            bool tablesOnlyArray = _frames.Count > 0 && _frames[^1] is (false, true, _, > 0, _);
            return _random.Next(7) switch
            {
                0 => new RandomOperation(RandomOperationKind.StartTable),
                1 => new RandomOperation(RandomOperationKind.EndTable),
                2 => new RandomOperation(RandomOperationKind.EndArray),
                3 => new RandomOperation(RandomOperationKind.PropertyName, Text: "a"),
                4 when !tablesOnlyArray => new RandomOperation(RandomOperationKind.StartArray),
                5 when !tablesOnlyArray => Scalar(),
                _ => new RandomOperation(RandomOperationKind.PropertyName, Text: RandomKeys[_random.Next(RandomKeys.Length)]),
            };
        }
    }
}
