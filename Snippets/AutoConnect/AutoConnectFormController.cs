using System;
using System.Collections.Generic;
using SystemVerilogCore.Ui;

namespace SystemVerilogCore.Snippets.AutoConnect
{
    /// <summary>
    /// The auto-connect form, expressed as a <see cref="UiSelectionForm"/>.
    ///
    /// <para>
    /// <b>What this class is now.</b> It used to <b>be</b> the form: the whole
    /// interaction model (accept / reject / keep, the arrow keys, the selection,
    /// the state glyphs, the "accept means <c>candidates[0]</c> unless the row
    /// keeps an expression" rule) was written into it, so it was the only
    /// <see cref="IUiController"/> and every other "pick a value per row" tool
    /// would have copied it. That model is now
    /// <see cref="UiSelectionFormController"/>, and this class only <b>describes</b>
    /// the auto-connect form with it: one row per port, the signal the editor
    /// would connect, and the callback that rebuilds the instantiation.
    /// </para>
    ///
    /// <para>
    /// <b>Why the split matters.</b> The desktop editor and the VS Code webview
    /// both drive this form, and both must behave identically to the desktop
    /// <c>AutoConnectWindow</c> (Up / Down move, Left or Space accept, Right
    /// reject, Enter apply, Escape cancel). Keeping that model in one generic
    /// controller means a second form (the wrapper's C#, a future snippet) gets
    /// the same behaviour without re-deriving it - and the auto-connect form
    /// cannot drift away from the others.
    /// </para>
    ///
    /// <para>
    /// <b>Indices.</b> The form keeps the document offset it was opened at and
    /// re-resolves the instantiation on every apply. The document can be edited
    /// while the panel is open, and an offset that no longer lands on the same
    /// instantiation must not silently rewrite a different one - the controller
    /// reports that instead.
    /// </para>
    /// </summary>
    public sealed class AutoConnectFormController : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = UiSelectionFormController.RootNodeId;

        private readonly Verilog.ParsedDocument _parsedDocument;
        private readonly Func<int> _resolveIndex;
        private readonly List<AutoConnectPort> _ports = new();
        private readonly UiSelectionFormController _controller;

        /// <summary>
        /// Builds the controller for the instantiation at <paramref name="index"/>.
        /// </summary>
        /// <param name="parsedDocument">The file's parse result.</param>
        /// <param name="index">
        /// Document offset of the instantiation. Re-resolved through
        /// <paramref name="resolveIndex"/> on every event so an edit cannot make
        /// the form act on a different instantiation.
        /// </param>
        /// <param name="resolveIndex">
        /// Returns the current document offset of the same instantiation, or a
        /// negative value when it is gone. Usually the caret position, or the
        /// instantiation's own start offset.
        /// </param>
        /// <remarks>
        /// <b>No indent callback.</b> The rebuild used to take the indent from
        /// the host, which read it off the caret's line - and the caret sits on
        /// a port row, one level deeper than the statement, so every apply added
        /// a level. <see cref="AutoConnectBuilder.Apply"/> now derives it from
        /// the instantiation's own first line.
        /// </remarks>
        public AutoConnectFormController(
            Verilog.ParsedDocument parsedDocument,
            int index,
            Func<int>? resolveIndex = null)
        {
            _parsedDocument = parsedDocument ?? throw new ArgumentNullException(nameof(parsedDocument));
            int start = index;
            _resolveIndex = resolveIndex ?? (() => start);

            AutoConnectModel model = AutoConnectBuilder.Build(_parsedDocument, start);
            ModuleName = model.ModuleName;
            InstanceName = model.InstanceName;
            Message = model.Message;
            _ports.AddRange(model.Ports);

            List<UiSelectionRow> rows = new();
            foreach (AutoConnectPort port in _ports)
            {
                rows.Add(new UiSelectionRow
                {
                    Key = port.Name,
                    Label = port.Name,
                    // The parser's coloured declaration, built once in the model
                    // (it comes from Port.GetLabel(), the label the hover uses).
                    RichLabel = port.RichLabel,
                    // The connection / candidate are signal references, so they
                    // carry the colour the parser gave that signal.
                    ValueTone = port.ValueTone,
                    Direction = port.Direction,
                    Group = port.PortGroup,
                    CurrentValue = port.CurrentConnection,
                    Candidates = port.Candidates,
                    KeepsExistingValue = port.KeepsExistingConnection,
                });
            }

            _controller = new UiSelectionFormController(
                new UiSelectionForm
                {
                    Title = (ModuleName + " " + InstanceName).Trim(),
                    Subtitle = "Accept the signal for each port, then Apply.",
                    EmptyMessage = Message ?? "no module instantiation at the caret",
                    Rows = rows,
                    StaleMessage = "the instantiation is no longer at the caret; reopen the form",
                    Apply = ApplySelections,
                },
                _resolveIndex);
        }

        /// <summary>Instantiated module name (the type).</summary>
        public string ModuleName { get; }

        /// <summary>Instance name written in the instantiation.</summary>
        public string InstanceName { get; }

        /// <summary>Why the form is empty, or null when it has rows.</summary>
        public string? Message { get; }

        /// <summary>Number of port rows (0 when the caret was not on an instantiation).</summary>
        public int RowCount => _controller.RowCount;

        /// <summary>The port row the keyboard is on.</summary>
        public int SelectedIndex => _controller.SelectedIndex;

        /// <summary>
        /// The connection currently chosen for a port, for tests and for the
        /// host's diagnostics. Null means "leave unconnected".
        /// </summary>
        public string? GetResult(string portName) => _controller.GetResult(portName);

        // ------------------------------------------------------------------
        // IUiController
        // ------------------------------------------------------------------

        /// <inheritdoc/>
        public Ui.UiNode Build() => _controller.Build();

        /// <inheritdoc/>
        public Ui.UiActionResult Handle(Ui.UiEvent uiEvent) => _controller.Handle(uiEvent);

        /// <summary>
        /// The glyph for a row state (kept on this type for the call sites and the
        /// tests that already used it; the rule itself lives in
        /// <see cref="UiSelectionFormController"/>).
        /// </summary>
        public static string StateGlyph(UiState state) => UiSelectionFormController.StateGlyph(state);

        /// <summary>
        /// The state of a row: the decision the webview used to derive in
        /// <c>stateOf()</c>.
        /// </summary>
        public static UiState StateOf(string? currentConnection, string? result)
            => UiSelectionFormController.StateOf(currentConnection, result);

        // ------------------------------------------------------------------
        // applying
        // ------------------------------------------------------------------

        /// <summary>
        /// Rebuilds the instantiation with the chosen connections and returns the
        /// edit that replaces it.
        /// </summary>
        /// <remarks>
        /// This is the only part that is specific to auto-connect: the generic
        /// controller owns the interaction, and this callback owns the meaning of
        /// "apply" (update the parse tree's port connections and regenerate the
        /// statement text).
        /// </remarks>
        private UiSelectionApplyResult? ApplySelections(
            int index,
            IReadOnlyDictionary<string, string?> selections)
        {
            string? replacement = AutoConnectBuilder.Apply(_parsedDocument, index, selections);
            if (replacement == null) return null;

            if (!AutoConnectBuilder.TryGetInstantiationRange(_parsedDocument, index, out int start, out int end))
            {
                return null;
            }

            return new UiSelectionApplyResult { Start = start, End = end, NewText = replacement };
        }
    }

    /// <summary>
    /// Builds the auto-connect form as a <see cref="UiSelectionForm"/> without
    /// wrapping it in a controller.
    /// </summary>
    /// <remarks>
    /// A host that only wants the data (the LSP handler that answers
    /// <c>rtl/ui/open</c> builds the controller, but a host that wants to show its
    /// own dialog can use this) does not have to construct an
    /// <see cref="IUiController"/>. Keeping the description separate is also what
    /// lets the form be inspected without any state.
    /// </remarks>
    public static class AutoConnectForm
    {
        /// <summary>
        /// Describes the auto-connect form for the instantiation at
        /// <paramref name="index"/>.
        /// </summary>
        public static UiSelectionForm Describe(
            Verilog.ParsedDocument parsedDocument,
            int index)
        {
            if (parsedDocument == null) throw new ArgumentNullException(nameof(parsedDocument));

            AutoConnectModel model = AutoConnectBuilder.Build(parsedDocument, index);

            List<UiSelectionRow> rows = new();
            foreach (AutoConnectPort port in model.Ports)
            {
                rows.Add(new UiSelectionRow
                {
                    Key = port.Name,
                    Label = port.Name,
                    RichLabel = port.RichLabel,
                    // The connection / candidate are signal references, so they
                    // carry the colour the parser gave that signal.
                    ValueTone = port.ValueTone,
                    Direction = port.Direction,
                    Group = port.PortGroup,
                    CurrentValue = port.CurrentConnection,
                    Candidates = port.Candidates,
                    KeepsExistingValue = port.KeepsExistingConnection,
                });
            }

            return new UiSelectionForm
            {
                Title = (model.ModuleName + " " + model.InstanceName).Trim(),
                Subtitle = "Accept the signal for each port, then Apply.",
                EmptyMessage = model.Message ?? "no module instantiation at the caret",
                Rows = rows,
                StaleMessage = "the instantiation is no longer at the caret; reopen the form",
                Apply = (at, selections) =>
                {
                    string? replacement = AutoConnectBuilder.Apply(parsedDocument, at, selections);
                    if (replacement == null) return null;
                    if (!AutoConnectBuilder.TryGetInstantiationRange(parsedDocument, at, out int start, out int end))
                    {
                        return null;
                    }
                    return new UiSelectionApplyResult { Start = start, End = end, NewText = replacement };
                },
            };
        }
    }
}
