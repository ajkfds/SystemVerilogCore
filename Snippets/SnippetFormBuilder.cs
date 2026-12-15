using System;
using System.Collections.Generic;
using SystemVerilogCore.Ui;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;

namespace SystemVerilogCore.Snippets
{
    /// <summary>
    /// Describes the "one row per value, accept / reject, then apply" form for
    /// snippets <b>other than</b> auto-connect.
    ///
    /// <para>
    /// <b>Why this exists.</b> Auto-connect was the only tool with a per-row
    /// form, and its interaction model lived inside
    /// <see cref="AutoConnect.AutoConnectFormController"/>, so a second tool that
    /// wanted the same behaviour had two bad options: copy the model, or force
    /// its data into the auto-connect shape. The model is now
    /// <see cref="UiSelectionFormController"/> and a form is described by a
    /// <see cref="UiSelectionForm"/>, so a snippet only has to say <b>what its
    /// rows are</b> and <b>what applying them produces</b>.
    /// </para>
    ///
    /// <para>
    /// <b>What is shared, what is not.</b> The controller owns the keyboard,
    /// the states and the "accept means <c>candidates[0]</c> unless the row keeps
    /// an expression" rule. This builder owns only the meaning: which ports the
    /// instantiation has, which signals could be connected, and how the rewritten
    /// statement is produced. Both hosts (the desktop editor and the LSP host)
    /// therefore show the same rows from one implementation.
    /// </para>
    /// </summary>
    public static class SnippetFormBuilder
    {
        /// <summary>
        /// The snippet kinds that have a row form. Kept next to the builder so the
        /// LSP layer and the tool menu cannot offer a kind that has none.
        /// </summary>
        public static class FormKind
        {
            /// <summary>One row per port of the instantiation at the caret.</summary>
            public const string PortConnections = SnippetProvider.SnippetName.PortConnectionCreate;

            /// <summary>
            /// One row per driver / receiver of the signal at the caret, across
            /// the hierarchy (a list to jump from, not an edit).
            /// </summary>
            public const string ConnectionCheck = SnippetProvider.SnippetName.ConnectionCheck;
        }

        /// <summary>
        /// True when <paramref name="snippetName"/> has a row form.
        /// </summary>
        public static bool HasForm(string snippetName)
            => string.Equals(snippetName, FormKind.PortConnections, StringComparison.Ordinal)
            || string.Equals(snippetName, FormKind.ConnectionCheck, StringComparison.Ordinal);

        /// <summary>
        /// Describes the form for <paramref name="snippetName"/>, or null when the
        /// snippet has none.
        /// </summary>
        /// <param name="parsedDocument">The file's parse result.</param>
        /// <param name="index">Document offset of the instantiation.</param>
        /// <param name="snippetName">One of <see cref="FormKind"/>.</param>
        /// <param name="resolveIndex">
        /// Returns the current offset of the instantiation, or a negative value
        /// when it is gone. Null keeps <paramref name="index"/>.
        /// </param>
        public static UiSelectionForm? Describe(
            ParsedDocument parsedDocument,
            int index,
            string snippetName,
            Func<int>? resolveIndex = null)
        {
            if (parsedDocument?.Root == null) return null;

            switch (snippetName)
            {
                case FormKind.PortConnections:
                    return DescribePortConnections(parsedDocument, index);
                case FormKind.ConnectionCheck:
                    // The trace is computed once, here: every row already carries
                    // where it points, so applying / activating never has to look
                    // anything up again.
                    return ConnectionCheck.ConnectionCheckForm.Describe(
                        ConnectionCheck.ConnectionCheckBuilder.Build(parsedDocument, index));
                default:
                    return null;
            }
        }

        /// <summary>
        /// The "Fill Port Connections" form: one row per port, the connection
        /// written today, and the signals the enclosing module offers.
        /// </summary>
        /// <remarks>
        /// Applying rewrites the instantiation with the chosen connections
        /// <b>and</b> declares the derived signals, which is what distinguishes
        /// this tool from auto-connect (auto-connect only connects signals that
        /// already exist). Both go through
        /// <see cref="SnippetBuilder.BuildInstantiationTemplate"/>, so the text is
        /// identical to what the snippet produces without the form.
        /// </remarks>
        private static UiSelectionForm? DescribePortConnections(ParsedDocument parsedDocument, int index)
        {
            Verilog.Items.ModuleInstantiation? instantiation =
                SnippetBuilder.FindInstantiationAt(parsedDocument, index);
            if (instantiation == null)
            {
                return new UiSelectionForm
                {
                    Title = "Fill Port Connections",
                    EmptyMessage = "the caret is not inside a module instantiation",
                };
            }

            Module? module = instantiation.GetInstancedBuildingBlock() as Module;
            if (module == null)
            {
                return new UiSelectionForm
                {
                    Title = "Fill Port Connections",
                    EmptyMessage = "the instantiated module could not be resolved",
                };
            }

            BuildingBlock? enclosing = parsedDocument.GetBuildingBlockAt(
                SnippetBuilder.LastIndex(instantiation.BeginIndexReference));

            List<UiSelectionRow> rows = new();
            foreach (Port port in module.Ports.Values)
            {
                instantiation.PortConnection.TryGetValue(port.Name, out var connection);
                string? current = connection?.CreateString();

                // The candidates are the enclosing module's signals, matching the
                // port name the way auto-connect does - one rule, one
                // implementation (AutoConnectBuilder.GetCandidates).
                List<string> candidates = enclosing == null
                    ? new List<string>()
                    : AutoConnect.AutoConnectBuilder.GetCandidates(port, enclosing);

                rows.Add(new UiSelectionRow
                {
                    Key = port.Name,
                    Label = port.Name,
                    // The parser's own coloured declaration (`input [7:0] DATA_I`),
                    // so the form shows the port the way the editor's hover does
                    // instead of a monochrome name. The split into runs is
                    // VerilogLabelUi's job - the same projection the hover uses.
                    RichLabel = VerilogLabelUi.ToUi(
                        port.GetLabel(), UiTextKind.Monospace, "port:" + port.Name),
                    // The connection and the candidate are signal references, so
                    // they carry the colour the parser gave the signal an accept
                    // would write (net / register / variable).
                    ValueTone = SignalTone(enclosing, candidates),
                    Direction = DirectionName(port.Direction),
                    Group = port.PortGroupName,
                    CurrentValue = current,
                    Candidates = candidates,
                    // A written select / concatenation must not be replaced by a
                    // whole signal name: "accept" on such a row keeps the text.
                    KeepsExistingValue = KeepsExisting(current, candidates),
                });
            }

            return new UiSelectionForm
            {
                Title = (module.Name + " " + (instantiation.Name ?? "")).Trim(),
                Subtitle = "Accept the signal for each port, then Apply.",
                EmptyMessage = "the instantiated module has no ports",
                Rows = rows,
                StaleMessage = "the instantiation is no longer at the caret; reopen the form",
                Apply = (at, selections) => ApplyPortConnections(parsedDocument, at, selections),
            };
        }

        /// <summary>
        /// Rebuilds the instantiation with the chosen connections and returns the
        /// edit that replaces it.
        /// </summary>
        private static UiSelectionApplyResult? ApplyPortConnections(
            ParsedDocument parsedDocument,
            int index,
            IReadOnlyDictionary<string, string?> selections)
        {
            Verilog.Items.ModuleInstantiation? instantiation =
                SnippetBuilder.FindInstantiationAt(parsedDocument, index);
            if (instantiation?.LastIndexReference == null) return null;

            Module? module = instantiation.GetInstancedBuildingBlock() as Module;
            if (module == null) return null;

            int start = SnippetBuilder.LastIndex(instantiation.BeginIndexReference);
            int end = SnippetBuilder.LastIndex(instantiation.LastIndexReference) + 1;
            string indent = SnippetBuilder.GetIndent(parsedDocument, start);
            BuildingBlock? enclosing = parsedDocument.GetBuildingBlockAt(start);

            // The chosen connections are written into the parse tree first, so the
            // shared template renders exactly what the user picked (the same path
            // auto-connect's Apply takes).
            foreach (KeyValuePair<string, string?> selection in selections)
            {
                if (string.IsNullOrEmpty(selection.Value))
                {
                    instantiation.PortConnection.Remove(selection.Key);
                    continue;
                }
                instantiation.PortConnection[selection.Key] =
                    Verilog.Expressions.Expression.CreateTempExpression(selection.Value!);
            }

            SnippetTemplate template = SnippetBuilder.BuildInstantiationTemplate(
                module, instantiation.Name, indent, instantiation, enclosing);

            // The form is applied as a plain edit (there are no tab stops to fill
            // in any more - the user just decided every value), so the plain
            // rendering is what goes into the document. It comes from the same
            // template the snippet uses, so the two cannot drift.
            string text = template.ToPlainText(new List<SnippetField>());

            return new UiSelectionApplyResult { Start = start, End = end, NewText = text };
        }

        /// <summary>
        /// True when <paramref name="current"/> is a written value the candidate
        /// list cannot reproduce, so accepting the row must keep it.
        /// </summary>
        private static bool KeepsExisting(string? current, List<string> candidates)
        {
            if (string.IsNullOrEmpty(current)) return false;
            foreach (string candidate in candidates)
            {
                if (string.Equals(candidate, current, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static string DirectionName(Port.DirectionEnum direction) => direction switch
        {
            Port.DirectionEnum.Input => "input",
            Port.DirectionEnum.Output => "output",
            Port.DirectionEnum.Inout => "inout",
            Port.DirectionEnum.Ref => "ref",
            _ => "",
        };

        /// <summary>
        /// The palette slot of the signal the first candidate names, or null.
        /// </summary>
        /// <remarks>
        /// The candidates are elements of the ENCLOSING module, so the parser
        /// already knows whether each is a net / register / variable - the colour
        /// the editor paints a reference with. The rule is shared with
        /// auto-connect (<see cref="AutoConnect.AutoConnectBuilder.ToneOfSignal"/>)
        /// so the two forms cannot colour the same signal differently.
        /// </remarks>
        private static SystemVerilogCore.Documents.VerilogColorType? SignalTone(
            BuildingBlock? enclosing, IReadOnlyList<string> candidates) =>
            AutoConnect.AutoConnectBuilder.ToneOfSignal(enclosing, candidates);
    }
}
