using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// One row of a <see cref="UiSelectionForm"/>: a labelled value the user
    /// accepts, rejects, or leaves as written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A row is pure data on purpose. The auto-connect form describes a port
    /// (<c>.clk_i(clk)</c>), the port-connection form describes the same shape for
    /// a different tool, and a host's own form can describe anything at all - the
    /// form only needs a key, a label, the value that is written today and
    /// the values that could replace it.
    /// </para>
    /// </remarks>
    public sealed class UiSelectionRow
    {
        /// <summary>
        /// Identity of the row inside the form. It is what
        /// <see cref="UiSelectionForm.Apply"/> receives as the dictionary key, so
        /// it must be unique within one form (a port name, a field name, ...).
        /// </summary>
        public string Key { get; init; } = "";

        /// <summary>
        /// Text the row is built from: the form renders
        /// <c>.&lt;Label&gt;(&lt;value&gt;)</c>, which is what both the
        /// auto-connect window and the desktop port form show.
        /// </summary>
        public string Label { get; init; } = "";

        /// <summary>
        /// The same label with the parser's colours, or null to render
        /// <see cref="Label"/> as plain text.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The parser already knows the port is <c>input [7:0] DATA_I</c> and
        /// which part of that is a keyword / a number / a net; this carries that
        /// decision to the form instead of re-deriving it from the text. Build it
        /// with <see cref="Ui.VerilogLabelUi.ToUi"/>.
        /// </para>
        /// <para>
        /// <b>Optional on purpose.</b> A form whose rows are not parser
        /// declarations (Connection Check's destinations) has no label to
        /// colour, and a host that cannot render runs still has
        /// <see cref="Label"/> to fall back on - so this is additive, not a
        /// replacement.
        /// </para>
        /// </remarks>
        public UiNode? RichLabel { get; init; }

        /// <summary>
        /// Palette slot for the row's VALUE (<see cref="CurrentValue"/> and the
        /// candidate written after it), or null for the default foreground.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A connection is a signal reference, so the parser already resolved it
        /// to a net / register / variable - the same colour the editor paints it
        /// with. Without this the value would be the one monochrome piece left in
        /// an otherwise coloured row.
        /// </para>
        /// <para>
        /// <b>Why one tone for both.</b> The candidate is a signal of the
        /// enclosing module and the value is what the instantiation writes; both
        /// are references to a signal, so the row uses one slot rather than a
        /// parallel list of per-candidate colours that could fall out of step
        /// with <see cref="Candidates"/>.
        /// </para>
        /// </remarks>
        public SystemVerilogCore.Documents.VerilogColorType? ValueTone { get; init; }

        /// <summary>
        /// Direction / type shown in its own column (<c>input</c>,
        /// <c>output</c>, ...), or null for a form without that column.
        /// </summary>
        public string? Direction { get; init; }

        /// <summary>
        /// Group name (the editor's <c>// @group</c> annotation). The form prints
        /// a comment row whenever it changes, exactly like the desktop window.
        /// </summary>
        public string? Group { get; init; }

        /// <summary>
        /// The value written today, or null when nothing is written yet.
        /// </summary>
        public string? CurrentValue { get; init; }

        /// <summary>
        /// Values the user may pick from, best match first. The first one is what
        /// "accept" writes.
        /// </summary>
        public IReadOnlyList<string> Candidates { get; init; } = Array.Empty<string>();

        /// <summary>
        /// <c>true</c> when <see cref="CurrentValue"/> is not a plain value the
        /// candidates can reproduce (a bit select <c>AAA[2:1]</c>, a
        /// concatenation, <c>~x</c>, ...).
        /// </summary>
        /// <remarks>
        /// The candidates are whole names, so replacing such a value with
        /// <c>Candidates[0]</c> would silently drop the select. "Accept" on an
        /// untouched row therefore means "keep what is written".
        /// </remarks>
        public bool KeepsExistingValue { get; init; }
    }

    /// <summary>
    /// What applying a <see cref="UiSelectionForm"/> produced: the text that
    /// replaces a document range.
    /// </summary>
    public sealed class UiSelectionApplyResult
    {
        /// <summary>Document offset where the replacement starts.</summary>
        public int Start { get; init; }

        /// <summary>Document offset where the replacement ends (exclusive).</summary>
        public int End { get; init; }

        /// <summary>The text that replaces the range.</summary>
        public string NewText { get; init; } = "";

        /// <summary>
        /// Why the form could not be applied, when the caller can explain it.
        /// Null means "no explanation available" and the form uses its own
        /// wording.
        /// </summary>
        public string? Message { get; init; }
    }

    /// <summary>
    /// A form described as rows plus one apply callback, rendered by
    /// <see cref="UiSelectionList"/>.
    ///
    /// <para>
    /// <b>Why this is not the auto-connect form.</b> The auto-connect form used to
    /// be the only <see cref="IUiController"/> implementation, and its whole
    /// interaction model (accept / reject / keep, arrow keys, the selection) was
    /// written into it. That made the model unusable for any other snippet, so
    /// every new "let the user pick a value per row" tool would have copied it.
    /// This type is that model as data: a caller describes its rows and how to
    /// apply them, and gets the same keyboard behaviour, the same states and the
    /// same wire shape for free.
    /// </para>
    ///
    /// <para>
    /// Nothing here knows about ports, instantiations or the parser, so a host
    /// (the desktop editor, the wrapper's C#, a future snippet) can describe a
    /// form without touching the view.
    /// </para>
    /// </summary>
    public sealed class UiSelectionForm
    {
        /// <summary>Heading (the module + instance, or whatever the form is about).</summary>
        public string Title { get; init; } = "";

        /// <summary>One line of instructions under the heading.</summary>
        public string? Subtitle { get; init; }

        /// <summary>
        /// Text shown instead of the rows when there are none (why the form is
        /// empty). Null falls back to a generic sentence.
        /// </summary>
        public string? EmptyMessage { get; init; }

        /// <summary>The rows, in display order.</summary>
        public IReadOnlyList<UiSelectionRow> Rows { get; init; } = Array.Empty<UiSelectionRow>();

        /// <summary>Caption of the apply button.</summary>
        public string ApplyLabel { get; init; } = "Apply (Enter)";

        /// <summary>Caption of the cancel button.</summary>
        public string CancelLabel { get; init; } = "Cancel (Esc)";

        /// <summary>
        /// Reported when the form is applied after the document changed so much
        /// that the target is gone.
        /// </summary>
        public string StaleMessage { get; init; } = "the target is no longer at the caret; reopen the form";

        /// <summary>
        /// Builds the replacement for <paramref name="index"/> from the chosen
        /// values, or null when the text cannot be rebuilt.
        /// </summary>
        /// <remarks>
        /// <paramref name="selections"/> maps a <see cref="UiSelectionRow.Key"/> to
        /// the value to write; a key mapped to null / "" means "leave it out".
        /// </remarks>
        public Func<int, IReadOnlyDictionary<string, string?>, UiSelectionApplyResult?>? Apply { get; init; }

        /// <summary>
        /// What activating a row does (click, or Enter on a form that cannot be
        /// applied): the host operations to perform, or null when the row is not
        /// a navigation target.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is what turns the same form into a <b>list you can jump from</b>
        /// (Connection Check: one row per driver / receiver, click to go there)
        /// without a second interaction model. The auto-connect form leaves it
        /// null: its rows are decisions, not destinations.
        /// </para>
        /// <para>
        /// The callback is server-side, so <b>where</b> a row points stays in C#
        /// and the host only performs the operation - the same split as
        /// <see cref="Apply"/> and <see cref="HostAction"/>.
        /// </para>
        /// </remarks>
        public Func<int, string, IReadOnlyList<HostAction>>? Activate { get; init; }

        /// <summary>
        /// Renders a row's own text, or null for the auto-connect shape
        /// (<c>.port(value) → candidate</c>).
        /// </summary>
        /// <remarks>
        /// A port row reads as <c>.clk_i(clk)</c>, but a Connection Check row is
        /// a place in the design (<c>clk</c> assigned on some line), so the form
        /// lets the caller say what its rows look like. The layout, the keyboard
        /// model and the states stay the view's.
        /// </remarks>
        public Func<UiSelectionRow, string?, string>? RenderRow { get; init; }

        /// <summary>
        /// Renders a row's own text with the parser's colours, or null for the
        /// plain <see cref="RenderRow"/> text.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why a second hook instead of colouring <see cref="RenderRow"/>.</b>
        /// <see cref="RenderRow"/> returns one string, and a string cannot carry
        /// run boundaries: a row like <c>DRIVER assign top.u_mid mid.sv:42</c>
        /// has four different kinds of thing in it, and the editor paints each
        /// one with its own palette slot. Turning the string back into runs would
        /// mean re-tokenising text the parser already tokenised, which is exactly
        /// the second implementation this layer exists to avoid.
        /// </para>
        /// <para>
        /// <b>Optional on purpose.</b> A host that cannot render runs still has
        /// <see cref="RenderRow"/> to fall back on, so adding colour is additive.
        /// </para>
        /// </remarks>
        public Func<UiSelectionRow, UiNode?>? RichRow { get; init; }
    }
}
