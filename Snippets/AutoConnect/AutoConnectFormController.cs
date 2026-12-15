using System;
using System.Collections.Generic;
using SystemVerilogCore.Ui;

namespace SystemVerilogCore.Snippets.AutoConnect
{
    /// <summary>
    /// The auto-connect form: one <see cref="UiSelectionRow"/> per port of the
    /// instantiation at the caret, rendered by <see cref="UiSelectionView"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What this class is.</b> It <b>builds a <see cref="UiForm"/></b> (through
    /// <see cref="UiSelectionView"/>) from the auto-connect model. The layout, the
    /// keyboard model and the row states come from the framework; this class only
    /// says <b>which rows the tool has</b> and <b>what applying them produces</b>.
    /// </para>
    /// <para>
    /// <b>Why it no longer describes a <c>UiSelectionForm</c> and hands that to a
    /// generic controller.</b> That indirection was needed while the generic
    /// controller was the only thing that knew how to lay rows out. The view is now
    /// a <see cref="UiForm"/>, so a tool builds its form directly - the description
    /// type would be a second shape of the same thing, and every row would be
    /// written twice (once as data, once as items).
    /// </para>
    /// <para>
    /// <b>Indices.</b> The form keeps the document offset it was opened at and
    /// re-resolves the instantiation on every apply. The document can be edited
    /// while the panel is open, and an offset that no longer lands on the same
    /// instantiation must not silently rewrite a different one - the view reports
    /// that instead.
    /// </para>
    /// </remarks>
    public sealed class AutoConnectFormController : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = UiSelectionView.RootNodeId;

        private readonly Verilog.ParsedDocument _parsedDocument;
        private readonly UiSelectionView _view;

        /// <summary>
        /// Builds the form for the instantiation at <paramref name="index"/>.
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

            AutoConnectModel model = AutoConnectBuilder.Build(_parsedDocument, start);
            ModuleName = model.ModuleName;
            InstanceName = model.InstanceName;
            Message = model.Message;

            _view = new UiSelectionView(new UiSelectionModel(BuildRows(model.Ports)))
            {
                Title = (ModuleName + " " + InstanceName).Trim(),
                Subtitle = "Accept the signal for each port, then Apply.",
                EmptyMessage = Message ?? "no module instantiation at the caret",
                StaleMessage = "the instantiation is no longer at the caret; reopen the form",
                ResolveIndex = resolveIndex ?? (() => start),
                Apply = ApplySelections,
            };
        }

        /// <summary>Instantiated module name (the type).</summary>
        public string ModuleName { get; }

        /// <summary>Instance name written in the instantiation.</summary>
        public string InstanceName { get; }

        /// <summary>Why the form is empty, or null when it has rows.</summary>
        public string? Message { get; }

        /// <summary>Number of port rows (0 when the caret was not on an instantiation).</summary>
        public int RowCount => _view.RowCount;

        /// <summary>The port row the keyboard is on.</summary>
        public int SelectedIndex => _view.SelectedIndex;

        /// <summary>
        /// The connection currently chosen for a port, for tests and for the
        /// host's diagnostics. Null means "leave unconnected".
        /// </summary>
        public string? GetResult(string portName) => _view.GetResult(portName);

        /// <summary>The form being shown.</summary>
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
        public static UiState StateOf(string? currentConnection, string? result)
            => UiSelectionModel.StateOf(currentConnection, result);

        // ------------------------------------------------------------------
        // rows
        // ------------------------------------------------------------------

        /// <summary>
        /// One row per port: the port's own coloured declaration, the connection
        /// written today, and the signals that could replace it.
        /// </summary>
        /// <remarks>
        /// Shared with <see cref="AutoConnectForm.Describe"/> so a host that only
        /// wants the data and a host that shows the form cannot disagree about
        /// which rows the tool has.
        /// </remarks>
        internal static List<UiSelectionRow> BuildRows(IReadOnlyList<AutoConnectPort> ports)
        {
            List<UiSelectionRow> rows = new(ports.Count);
            foreach (AutoConnectPort port in ports)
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
            return rows;
        }

        // ------------------------------------------------------------------
        // applying
        // ------------------------------------------------------------------

        /// <summary>
        /// Rebuilds the instantiation with the chosen connections and returns the
        /// edit that replaces it.
        /// </summary>
        /// <remarks>
        /// This is the only part that is specific to auto-connect: the framework
        /// owns the interaction, and this callback owns the meaning of "apply"
        /// (update the parse tree's port connections and regenerate the statement
        /// text).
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
    /// Builds the auto-connect form as data, without wrapping it in a controller.
    /// </summary>
    /// <remarks>
    /// A host that wants to show its own dialog (rather than the server-described
    /// form) can use this; it describes exactly the rows
    /// <see cref="AutoConnectFormController"/> shows, because both go through
    /// <see cref="AutoConnectFormController.BuildRows"/>.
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

            return new UiSelectionForm
            {
                Title = (model.ModuleName + " " + model.InstanceName).Trim(),
                Subtitle = "Accept the signal for each port, then Apply.",
                EmptyMessage = model.Message ?? "no module instantiation at the caret",
                Rows = AutoConnectFormController.BuildRows(model.Ports),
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
