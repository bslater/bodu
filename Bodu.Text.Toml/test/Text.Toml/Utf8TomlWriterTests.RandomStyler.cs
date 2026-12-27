// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.RandomStyler.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Applies the operations of a random document with random styles: a scalar or a container through the writer member
    /// that takes one, and a member of a table as the serializer writes one that has a <see cref="TomlStyleAttribute" />.
    /// </summary>
    private sealed class RandomStyler
    {
        /// <summary>The source of randomness, apart from that of the operations.</summary>
        private readonly Random _random;

        /// <summary>The members being written that have a style, innermost last, each with the position it started at.</summary>
        private readonly List<(TomlStyleAttribute Style, Utf8TomlWriter.StylePosition Start)> _members = [];

        /// <summary>
        /// Initializes a new instance of the <see cref="RandomStyler" /> class.
        /// </summary>
        /// <param name="random">The source of randomness.</param>
        internal RandomStyler(Random random) =>
            _random = random;

        /// <summary>
        /// Applies an operation, in a random style where it can take one.
        /// </summary>
        /// <param name="writer">The writer.</param>
        /// <param name="operation">The operation.</param>
        /// <param name="inArrayOfTables">
        /// Whether the operation is in an array declared to hold only tables, whose elements the serializer never writes
        /// inline.
        /// </param>
        internal void Apply(ref Utf8TomlWriter writer, RandomOperation operation, bool inArrayOfTables)
        {
            bool styled = _random.Next(3) == 0;
            switch (operation.Kind)
            {
                case RandomOperationKind.StartTable when styled && !inArrayOfTables:
                    writer.WriteStartInlineTable();
                    break;

                case RandomOperationKind.StartArray when styled:
                    writer.WriteStartInlineArray();
                    break;

                case RandomOperationKind.String when styled:
                    writer.WriteString(operation.Text!, (TomlStringStyle)_random.Next(4));
                    break;

                case RandomOperationKind.Integer when styled:
                    writer.WriteInteger(operation.Integer, (TomlIntegerFormat)_random.Next(4));
                    break;

                default:
                    Utf8TomlWriterTests.Apply(ref writer, operation);
                    break;
            }

            switch (operation.Kind)
            {
                case RandomOperationKind.PropertyName:
                    if (styled)
                    {
                        var style = new TomlStyleAttribute
                        {
                            IntegerFormat = (TomlIntegerFormat)_random.Next(4),
                            StringStyle = (TomlStringStyle)_random.Next(4),
                            Inline = _random.Next(3) == 0,
                        };
                        _members.Add((style, writer.BeginStyle(style)));
                    }

                    break;

                case RandomOperationKind.Reset:
                    _members.Clear();
                    break;

                case RandomOperationKind.UseKeys:
                case RandomOperationKind.Flush:
                    break;

                default:
                    // The operation wrote a value, or the start or end of one, which completes a member when the table the
                    // member is in is the innermost container again.
                    if (_members.Count > 0 && _members[^1].Start.Depth == writer.Depth)
                    {
                        writer.EndStyle(_members[^1].Style, _members[^1].Start);
                        _members.RemoveAt(_members.Count - 1);
                    }

                    break;
            }
        }
    }
}
