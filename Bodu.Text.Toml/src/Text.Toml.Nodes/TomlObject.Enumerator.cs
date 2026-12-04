// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObject.Enumerator.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Holds the enumerator of a <see cref="TomlObject" />'s members.
/// </summary>
public sealed partial class TomlObject
{
    /// <summary>
    /// Enumerates a table's members in insertion order, reading each value from its slot rather than looking its name
    /// up.
    /// </summary>
    /// <remarks>
    /// It behaves as an iterator over the table's property names would: it starts walking the names at the first
    /// <see cref="MoveNext" />, reads each value when it reaches it, so that a value replaced before then is seen,
    /// fails as the list of names fails once a member is added or removed or the table is cleared, and after that
    /// failure, the end, or <see cref="Dispose" /> moves no further. <see cref="Current" /> is the default before the
    /// first member and stays the last member after the end, and <see cref="Reset" /> is not supported.
    /// </remarks>
    private sealed class Enumerator
        : IEnumerator<KeyValuePair<string, TomlNode?>>
    {
        /// <summary>The state before the first <see cref="MoveNext" />.</summary>
        private const int NotStarted = 0;

        /// <summary>The state while the enumerator walks the names.</summary>
        private const int Running = 1;

        /// <summary>The state once the enumerator has reached the end, failed or been disposed.</summary>
        private const int Finished = -1;

        /// <summary>The table whose members are enumerated.</summary>
        private readonly TomlObject _owner;

        /// <summary>The enumerator of the table's names, which detects a change to the members.</summary>
        private List<string>.Enumerator _names;

        /// <summary>The position in the insertion order of the current member.</summary>
        private int _position;

        /// <summary>Whether the enumerator has not started, is running, or has finished.</summary>
        private int _state;

        /// <summary>The current member.</summary>
        private KeyValuePair<string, TomlNode?> _current;

        /// <summary>
        /// Initializes a new instance of the <see cref="Enumerator" /> class over the supplied table.
        /// </summary>
        /// <param name="owner">The table whose members are enumerated.</param>
        internal Enumerator(TomlObject owner)
        {
            _owner = owner;
        }

        /// <inheritdoc />
        public KeyValuePair<string, TomlNode?> Current =>
            _current;

        /// <inheritdoc />
        object IEnumerator.Current =>
            _current;

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">
        /// Thrown when a member has been added or removed, or the table cleared, since the enumeration started.
        /// </exception>
        public bool MoveNext()
        {
            if (_state == NotStarted)
            {
                _names = _owner._order.GetEnumerator();
                _position = -1;
                _state = Running;
            }
            else if (_state != Running)
            {
                return false;
            }

            bool moved;
            try
            {
                moved = _names.MoveNext();
            }
            catch
            {
                _state = Finished;
                throw;
            }

            if (!moved)
            {
                _state = Finished;
                return false;
            }

            _position++;
            _current = new KeyValuePair<string, TomlNode?>(_names.Current, _owner._values[_owner.SlotAt(_position)]);
            return true;
        }

        /// <inheritdoc />
        /// <exception cref="NotSupportedException">Thrown always.</exception>
        public void Reset() =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public void Dispose() =>
            _state = Finished;
    }
}
