// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.RandomOperationKind.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml;

public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Identifies the writer member a random operation calls.
    /// </summary>
    private enum RandomOperationKind
    {
        /// <summary>Writes the start of a table.</summary>
        StartTable,

        /// <summary>Writes the end of a table.</summary>
        EndTable,

        /// <summary>Writes the start of an array.</summary>
        StartArray,

        /// <summary>Writes the start of an array whose elements are all tables.</summary>
        StartArrayOfTables,

        /// <summary>Writes the end of an array.</summary>
        EndArray,

        /// <summary>Writes a property name.</summary>
        PropertyName,

        /// <summary>Hands the innermost table the keys an object converter would write to it.</summary>
        UseKeys,

        /// <summary>Writes a string.</summary>
        String,

        /// <summary>Writes an integer.</summary>
        Integer,

        /// <summary>Writes a float.</summary>
        Float,

        /// <summary>Writes a Boolean.</summary>
        Boolean,

        /// <summary>Writes an offset date-time.</summary>
        OffsetDateTime,

        /// <summary>Writes a local date-time.</summary>
        LocalDateTime,

        /// <summary>Writes a local date.</summary>
        LocalDate,

        /// <summary>Writes a local time.</summary>
        LocalTime,

        /// <summary>Resets the writer.</summary>
        Reset,

        /// <summary>Flushes the writer.</summary>
        Flush,
    }
}
