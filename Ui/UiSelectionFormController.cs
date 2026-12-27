using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// A <see cref="UiSelectionForm"/> rendered as an <see cref="IUiController"/>,
    /// built as a <see cref="UiForm"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What this is now.</b> It used to be the whole engine: it emitted
    /// <see cref="UiNode"/>s by hand and recovered the meaning of a click from an
    /// id string (<c>"accept:3"</c> → split on <c>':'</c> → <c>int.TryParse</c> →
    /// call a method). The layout and the keyboard model now live in
    /// <see cref="UiSelectionView"/> (which is a <see cref="UiForm"/>), and the
    /// rules - which value a row writes, what the three states mean - live in
    /// <see cref="UiSelectionModel"/>. This type only adapts a
    /// <see cref="UiSelectionForm"/> description onto them, so a tool that already
    /// describes its rows keeps working unchanged.
    /// </para>
    /// <para>
    /// <b>Why keep it at all.</b> <c>rtl/ui/open</c> hands the host an
    /// <see cref="IUiController"/>; keeping that contract is what makes this a
    /// refactor of the server rather than a change to the protocol.
    /// </para>
    /// </remarks>
    public sealed class UiSelectionFormController : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = UiForm.RootNodeId;

        private readonly UiSelectionView _view;

        /// <summary>Builds the form for <paramref name="form"/>.</summary>
        /// <param name="form">The rows and how to apply them.</param>
        /// <param name="resolveIndex">
        /// Returns the current document offset of the target, or a negative value
        /// when it is gone. Usually the caret position, or the construct's own
        /// start offset. Null keeps the offset the form was built at (which is only
        /// correct for a form that does not edit a document).
        /// </param>
        public UiSelectionFormController(UiSelectionForm form, Func<int>? resolveIndex = null)
        {
            if (form == null) throw new ArgumentNullException(nameof(form));

            _view = new UiSelectionView(new UiSelectionModel(form.Rows))
            {
                Title = form.Title,
                Subtitle = form.Subtitle,
                EmptyMessage = form.EmptyMessage,
                ApplyLabel = form.ApplyLabel,
                CancelLabel = form.CancelLabel,
                StaleMessage = form.StaleMessage,
                Apply = form.Apply,
                Activate = form.Activate,
                RenderRow = form.RenderRow,
                RichRow = form.RichRow,
                ResolveIndex = resolveIndex,
            };
        }

        /// <summary>Number of rows (0 when there is nothing to decide).</summary>
        public int RowCount => _view.RowCount;

        /// <summary>The row the keyboard is on.</summary>
        public int SelectedIndex => _view.SelectedIndex;

        /// <summary>
        /// The value currently chosen for a row, for tests and for the host's
        /// diagnostics. Null means "leave it out".
        /// </summary>
        public string? GetResult(string key) => _view.GetResult(key);

        /// <summary>The view behind the controller.</summary>
        public UiSelectionView View => _view;

        // ------------------------------------------------------------------
        // IUiController
        // ------------------------------------------------------------------

        /// <inheritdoc/>
        public UiNode Build() => _view.Build();

        /// <inheritdoc/>
        public UiActionResult Handle(UiEvent uiEvent) => _view.Handle(uiEvent);

        /// <summary>
        /// The glyph for a row state (kept on this type for the call sites and the
        /// tests that already used it; the rule itself lives in
        /// <see cref="UiSelectionModel.Glyph"/>).
        /// </summary>
        public static string StateGlyph(UiState state) => UiSelectionModel.Glyph(state);

        /// <summary>
        /// The state of a row: the decision the webview used to derive in
        /// <c>stateOf()</c>.
        /// </summary>
        public static UiState StateOf(string? currentValue, string? result)
            => UiSelectionModel.StateOf(currentValue, result);
    }
}
