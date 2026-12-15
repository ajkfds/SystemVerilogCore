using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// The state and the rules of a "one row per value" form: which row the
    /// keyboard is on, what will be written for each row, and what accept /
    /// reject / move mean.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this is separate from the view.</b> The auto-connect form, the
    /// port-connection form and the Connection Check list all behave the same way
    /// (Up / Down move, Left or Space accept, Right reject, Enter apply, Escape
    /// cancel) and all show the same three row states. That is a <b>rule</b>, not
    /// a rendering, so it lives here once; each form builds its own
    /// <see cref="UiForm"/> from it and the three can never drift apart.
    /// </para>
    /// <para>
    /// <b>No UI.</b> Nothing here knows about <see cref="UiNode"/>,
    /// <see cref="UiForm"/> or the wire. It is plain state, which is what makes
    /// the behaviour testable without a host and reusable by a host that draws
    /// its own dialog.
    /// </para>
    /// </remarks>
    public sealed class UiSelectionModel
    {
        private readonly List<UiSelectionRow> _rows;
        private readonly List<string?> _results;

        /// <summary>Builds the model for <paramref name="rows"/>.</summary>
        /// <remarks>
        /// Each row starts on the value that is written today (the desktop
        /// window's <c>ConnectionItem.target</c>), so an untouched row means
        /// "keep what is there".
        /// </remarks>
        public UiSelectionModel(IReadOnlyList<UiSelectionRow>? rows)
        {
            _rows = new List<UiSelectionRow>(rows ?? Array.Empty<UiSelectionRow>());
            _results = new List<string?>(_rows.Count);
            foreach (UiSelectionRow row in _rows) _results.Add(row.CurrentValue);
        }

        /// <summary>Number of rows (0 when there is nothing to decide).</summary>
        public int Count => _rows.Count;

        /// <summary>The description of one row.</summary>
        public UiSelectionRow this[int index] => _rows[index];

        /// <summary>The row the keyboard is on.</summary>
        public int SelectedIndex { get; private set; }

        /// <summary>
        /// The value that will be written for row <paramref name="index"/>, or
        /// null when the row is left out.
        /// </summary>
        public string? ResultAt(int index)
            => index >= 0 && index < _results.Count ? _results[index] : null;

        /// <summary>
        /// The value currently chosen for the row with <paramref name="key"/>, for
        /// tests and for a host's diagnostics. Null means "leave it out".
        /// </summary>
        public string? GetResult(string key)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (string.Equals(_rows[i].Key, key, StringComparison.Ordinal))
                {
                    return _results[i];
                }
            }
            return null;
        }

        /// <summary>
        /// The chosen values, keyed by <see cref="UiSelectionRow.Key"/>, ready for
        /// a form's apply callback.
        /// </summary>
        public Dictionary<string, string?> Selections()
        {
            Dictionary<string, string?> selections = new(StringComparer.Ordinal);
            for (int i = 0; i < _rows.Count; i++) selections[_rows[i].Key] = _results[i];
            return selections;
        }

        /// <summary>
        /// Moves the selection by <paramref name="delta"/> rows, clamped at both
        /// ends (the desktop window's moveUpWard / moveDownWard).
        /// </summary>
        /// <remarks>
        /// Clamped rather than wrapped: wrapping makes "hold ArrowDown to reach the
        /// last row" overshoot back to the first.
        /// </remarks>
        public void Move(int delta)
        {
            int next = SelectedIndex + delta;
            if (next >= 0 && next < _rows.Count) SelectedIndex = next;
        }

        /// <summary>Puts the selection on <paramref name="index"/> when it exists.</summary>
        public void Select(int index)
        {
            if (index >= 0 && index < _rows.Count) SelectedIndex = index;
        }

        /// <summary>
        /// Accepts row <paramref name="index"/> and advances to the next row.
        /// </summary>
        /// <remarks>
        /// "Accept" means <c>Candidates[0]</c>, except on a row that keeps an
        /// expression (a bit select, a concatenation): there the candidates are
        /// whole names, so replacing the value would silently drop the select and
        /// the row keeps what is written. A row with no candidate keeps its current
        /// state, exactly like the desktop <c>ConnectionItem.Accept()</c>.
        /// </remarks>
        public void Accept(int index)
        {
            if (index < 0 || index >= _rows.Count) return;

            UiSelectionRow row = _rows[index];
            if (row.KeepsExistingValue)
            {
                _results[index] = row.CurrentValue;
            }
            else if (row.Candidates.Count > 0)
            {
                _results[index] = row.Candidates[0];
            }

            Advance(index);
        }

        /// <summary>
        /// Rejects row <paramref name="index"/> (it is left out) and advances.
        /// </summary>
        public void Reject(int index)
        {
            if (index < 0 || index >= _rows.Count) return;

            _results[index] = null;
            Advance(index);
        }

        private void Advance(int index)
        {
            if (index == SelectedIndex && SelectedIndex < _rows.Count - 1) SelectedIndex++;
        }

        /// <summary>
        /// The glyph for a row state. Purely presentational, but kept next to the
        /// state itself so two hosts cannot disagree about it.
        /// </summary>
        public static string Glyph(UiState state) => state switch
        {
            UiState.Accepted => "\u2713",   // picked a candidate that is not written yet
            UiState.Kept => "=",            // already written, nothing to change
            UiState.Rejected => "\u2717",   // the row is left out
            UiState.Empty => "\u00b7",      // nothing written and no candidate
            _ => string.Empty,
        };

        /// <summary>
        /// The state of a row, derived from what is written and what was chosen.
        /// </summary>
        public static UiState StateOf(string? currentValue, string? result)
        {
            if (result == null) return string.IsNullOrEmpty(currentValue) ? UiState.Empty : UiState.Rejected;
            if (!string.IsNullOrEmpty(currentValue)
                && string.Equals(currentValue, result, StringComparison.Ordinal))
            {
                return UiState.Kept;
            }
            return UiState.Accepted;
        }
    }
}
