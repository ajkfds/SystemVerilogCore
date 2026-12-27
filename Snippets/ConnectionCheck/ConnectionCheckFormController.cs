using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Ui;

namespace SystemVerilogCore.Snippets.ConnectionCheck
{
    /// <summary>
    /// The Connection Check result as a <see cref="UiForm"/>: one row per driver,
    /// then one per receiver.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Same framework as auto-connect.</b> The rows, the keyboard model, the
    /// selection and the wire shape all come from
    /// <see cref="UiSelectionView"/> - exactly the form auto-connect builds. What
    /// differs is the <b>meaning</b> of a row: an auto-connect row is a port to
    /// decide (accept / reject), while a Connection Check row is a place in the
    /// design to jump to. That difference is expressed with the two hooks the view
    /// already offers, so there is no second interaction model:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item><see cref="UiSelectionView.RenderRow"/> prints "kind + where" instead
    /// of <c>.port(value) → candidate</c>;</item>
    /// <item><see cref="UiSelectionView.Activate"/> turns a click / Enter into
    /// host operations (select the RTL Hierarchy node, select the access in the
    /// editor).</item>
    /// </list>
    ///
    /// <para>
    /// <b>Two host operations per row.</b> The user asked for both halves: the
    /// row must select the node in the RTL Hierarchy <b>and</b> select the drive /
    /// receive site in the editor. The server decides both (the instance path and
    /// the position come from the parse tree); the host only performs them, which
    /// is the same split every other server-described form uses.
    /// </para>
    /// </remarks>
    public sealed class ConnectionCheckFormController : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = UiSelectionView.RootNodeId;

        private readonly ConnectionCheckModel _model;
        private readonly UiSelectionView _view;

        /// <summary>
        /// Builds the form for the signal at <paramref name="index"/>.
        /// </summary>
        /// <param name="parsedDocument">The file's parse result.</param>
        /// <param name="index">Document offset of the caret.</param>
        /// <param name="uriOfFile">
        /// Maps a source file to the URI the host uses for it. Null means the
        /// file's own id, which is the URI in the LSP host.
        /// </param>
        public ConnectionCheckFormController(
            Verilog.ParsedDocument parsedDocument,
            int index,
            Func<IVerilogSourceFile, string>? uriOfFile = null)
            : this(ConnectionCheckBuilder.Build(parsedDocument, index, uriOfFile))
        {
        }

        /// <summary>Builds the form from an already computed trace.</summary>
        public ConnectionCheckFormController(ConnectionCheckModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _view = new UiSelectionView(new UiSelectionModel(ConnectionCheckForm.BuildRows(_model)))
            {
                Title = ConnectionCheckForm.BuildTitle(_model),
                Subtitle = ConnectionCheckForm.BuildSubtitle(_model),
                EmptyMessage = model.Message ?? "nothing drives or reads this signal",
                RenderRow = (row, _) => ConnectionCheckForm.RenderRow(_model, row),
                // A navigation list: activating a row performs the row's host
                // operations, and the form draws no accept / reject / apply.
                Activate = (index, _) => ConnectionCheckForm.Activate(_model, index),
            };
        }

        /// <summary>The trace behind the form.</summary>
        public ConnectionCheckModel Model => _model;

        /// <summary>The traced signal, or empty when the caret was not on one.</summary>
        public string SignalName => _model.SignalName;

        /// <summary>Why the form is empty, or null when it has rows.</summary>
        public string? Message => _model.Message;

        /// <summary>Number of rows (drivers first, then receivers).</summary>
        public int RowCount => _view.RowCount;

        /// <summary>The row the keyboard is on.</summary>
        public int SelectedIndex => _view.SelectedIndex;

        /// <summary>The form being shown.</summary>
        public UiSelectionView View => _view;

        /// <summary>
        /// The endpoint behind a row key, for tests and for the host's
        /// diagnostics. Null for an unknown key.
        /// </summary>
        public ConnectionCheckEndpoint? GetEndpoint(string key) => ConnectionCheckForm.FindEndpoint(_model, key);

        // ------------------------------------------------------------------
        // IUiController
        // ------------------------------------------------------------------

        /// <inheritdoc/>
        public UiNode Build() => _view.Build();

        /// <inheritdoc/>
        public UiActionResult Handle(UiEvent uiEvent) => _view.Handle(uiEvent);
    }

    /// <summary>
    /// The rows and the wording of the Connection Check form, as data.
    /// </summary>
    /// <remarks>
    /// Kept separate from the controller so a host that only wants the rows (or a
    /// test that inspects them) does not have to construct an
    /// <see cref="IUiController"/> - and so the controller and
    /// <see cref="SnippetFormBuilder"/> describe the same form.
    /// </remarks>
    public static class ConnectionCheckForm
    {
        /// <summary>
        /// Describes the form for <paramref name="model"/>: one row per driver,
        /// then one per receiver.
        /// </summary>
        public static UiSelectionForm Describe(ConnectionCheckModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));

            return new UiSelectionForm
            {
                Title = BuildTitle(model),
                Subtitle = BuildSubtitle(model),
                EmptyMessage = model.Message ?? "nothing drives or reads this signal",
                Rows = BuildRows(model),
                RenderRow = (row, _) => RenderRow(model, row),
                RichRow = row => BuildRichRow(model, row),
                Activate = (index, _) => Activate(model, index),
            };
        }

        /// <summary>The form's heading: what was traced.</summary>
        internal static string BuildTitle(ConnectionCheckModel model)
            => model.SignalName.Length == 0
                ? "Connection Check"
                : "Connection Check: " + model.SignalName;

        /// <summary>One line saying how much was found and what a row does.</summary>
        internal static string BuildSubtitle(ConnectionCheckModel model)
            => model.Drivers.Count + " driver(s), "
             + model.Receivers.Count + " receiver(s) - Enter or click to go there.";

        /// <summary>
        /// One row per endpoint. A row is a destination, not a decision: nothing
        /// is written, so there is no current value and no candidate to accept.
        /// </summary>
        internal static List<UiSelectionRow> BuildRows(ConnectionCheckModel model)
        {
            List<UiSelectionRow> rows = new(model.Drivers.Count + model.Receivers.Count);
            foreach (ConnectionCheckEndpoint endpoint in model.Drivers)
            {
                rows.Add(ToRow(endpoint, rows.Count));
            }
            foreach (ConnectionCheckEndpoint endpoint in model.Receivers)
            {
                rows.Add(ToRow(endpoint, rows.Count));
            }
            return rows;
        }

        /// <summary>
        /// The endpoint behind a row key. The key is the row index because a
        /// driver and a receiver can sit at the same position (an <c>inout</c>
        /// port), so the position itself cannot be the key.
        /// </summary>
        public static ConnectionCheckEndpoint? FindEndpoint(ConnectionCheckModel model, string key)
        {
            if (model == null) return null;
            if (!int.TryParse(key, out int index)) return null;
            if (index < 0) return null;

            if (index < model.Drivers.Count) return model.Drivers[index];
            index -= model.Drivers.Count;
            if (index < model.Receivers.Count) return model.Receivers[index];
            return null;
        }

        private static UiSelectionRow ToRow(ConnectionCheckEndpoint endpoint, int index) =>
            new()
            {
                Key = index.ToString(),
                Label = endpoint.Description,
                CurrentValue = null,
                Candidates = Array.Empty<string>(),
            };

        /// <summary>
        /// The row's text: <c>DRIVER    assign    top.u_mid.u_leaf    mid.sv:42</c>.
        ///
        /// <para>
        /// The kind and the access phrase come first, so the list reads as a trace
        /// (who drives, who reads), and the location comes last, which is what a
        /// user scans for after finding the row that matters.
        /// </para>
        /// </summary>
        internal static string RenderRow(ConnectionCheckModel model, UiSelectionRow row)
        {
            ConnectionCheckEndpoint? endpoint = FindEndpoint(model, row.Key);
            if (endpoint == null) return row.Label;

            StringBuilder sb = new();
            sb.Append(endpoint.IsDriver ? "DRIVER    " : "RECEIVER  ");
            sb.Append(endpoint.Description);

            // The instance path says WHICH instance the access belongs to; the
            // file:line says where it is written. Both are needed: several
            // instances share one source file.
            sb.Append("  ").Append(
                endpoint.InstancePath.Length > 0 ? endpoint.InstancePath : "(top level)");

            if (endpoint.FileName.Length > 0)
            {
                sb.Append("  ").Append(endpoint.FileName)
                  .Append(':').Append(endpoint.Line + 1);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The row's text with the parser's colours, or null when the row has no
        /// endpoint (the view then falls back to <see cref="RenderRow"/>).
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>The same words as <see cref="RenderRow"/>, coloured.</b> The run
        /// boundaries are decided here and nowhere else, so the plain and the
        /// coloured row cannot say different things: both are built from the same
        /// four pieces (kind, access, instance path, file:line), and only the
        /// colouring differs.
        /// </para>
        /// <para>
        /// <b>Why the tones are what they are.</b>
        /// </para>
        /// <list type="bullet">
        /// <item>the kind (<c>DRIVER</c> / <c>RECEIVER</c>) and the access phrase
        /// (<c>assign</c>) are the parser's <c>Keyword</c> slot: they are language
        /// keywords, and that is how the editor paints them;</item>
        /// <item>the instance path is an <c>Identifier</c>: it is a path of
        /// instance names;</item>
        /// <item>the file name and line are muted, because they are the form's
        /// own locating decoration and not something the parser resolved;</item>
        /// <item>the signal name takes the slot the parse actually painted at
        /// that access (<see cref="ConnectionCheckEndpoint.SignalTone"/>), so a
        /// net, a register and a parameter each keep their own colour.</item>
        /// </list>
        /// </remarks>
        internal static UiNode? BuildRichRow(ConnectionCheckModel model, UiSelectionRow row)
        {
            ConnectionCheckEndpoint? endpoint = FindEndpoint(model, row.Key);
            if (endpoint == null) return null;

            UiStack line = new() { Horizontal = true, Gap = 0 };

            line.Children.Add(Run(endpoint.IsDriver ? "DRIVER    " : "RECEIVER  ",
                Documents.VerilogColorType.Keyword));
            line.Children.Add(Run(endpoint.Description, Documents.VerilogColorType.Keyword));

            line.Children.Add(Run("  "));
            line.Children.Add(Run(
                endpoint.InstancePath.Length > 0 ? endpoint.InstancePath : "(top level)",
                Documents.VerilogColorType.Identifier));

            if (endpoint.FileName.Length > 0)
            {
                line.Children.Add(Run("  "));
                line.Children.Add(Run(
                    endpoint.FileName + ":" + (endpoint.Line + 1),
                    Documents.VerilogColorType.Comment));
            }

            // The traced signal itself, in the colour the parse gave it at this
            // access. Last, because it is what the user is following down the
            // list.
            if (endpoint.SignalName.Length > 0)
            {
                line.Children.Add(Run("  "));
                line.Children.Add(Run(endpoint.SignalName, endpoint.SignalTone));
            }

            return line;
        }

        /// <summary>
        /// One coloured run of a row. <paramref name="tone"/> null means the
        /// host's default foreground (the spacing runs).
        /// </summary>
        private static UiText Run(string text, Documents.VerilogColorType? tone = null) => new()
        {
            Text = text,
            Kind = UiTextKind.Monospace,
            // A row is one line: the runs must not wrap between each other, or
            // the coloured pieces land on different lines than the plain text.
            NoWrap = true,
            Tone = tone,
        };

        /// <summary>
        /// The host operations for a row: select the node in the RTL Hierarchy,
        /// then select the drive / receive site in the editor.
        /// </summary>
        /// <remarks>
        /// Both are needed and neither implies the other: the hierarchy node
        /// identifies <b>which instance</b> the access belongs to (several
        /// instances share one source file), and the position identifies the
        /// <b>access</b> inside it (a module can drive a signal from many places).
        /// </remarks>
        internal static IReadOnlyList<HostAction> Activate(ConnectionCheckModel model, int index)
        {
            if (index < 0) return Array.Empty<HostAction>();

            ConnectionCheckEndpoint? endpoint;
            if (index < model.Drivers.Count)
            {
                endpoint = model.Drivers[index];
            }
            else
            {
                int receiverIndex = index - model.Drivers.Count;
                if (receiverIndex >= model.Receivers.Count) return Array.Empty<HostAction>();
                endpoint = model.Receivers[receiverIndex];
            }

            List<HostAction> actions = new(2);

            // 1. Select the RTL Hierarchy node the access belongs to. The pair
            //    (base file, instance path) is the tree's own addressing scheme,
            //    so the host resolves it against the tree it already holds.
            actions.Add(new HostAction
            {
                Kind = "selectHierarchyNode",
                Uri = endpoint.BaseUri ?? endpoint.Uri,
                InstancePathSegments = new List<string>(endpoint.InstancePathSegments),
            });

            // 2. Select the access itself (the drive / receive site).
            //
            // `Length` makes the host SELECT the identifier, not just put a caret
            // in front of it: a row names one access, and a line can hold several
            // identifiers (`assign net = other;`), so a bare position leaves the
            // user unable to see which one was meant.
            actions.Add(new HostAction
            {
                Kind = "reveal",
                Uri = endpoint.Uri,
                Line = endpoint.Line,
                Character = endpoint.Character,
                Length = endpoint.Length,
            });

            return actions;
        }
    }
}
