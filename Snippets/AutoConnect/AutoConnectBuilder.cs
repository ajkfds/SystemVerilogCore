using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SystemVerilogCore.Snippets.AutoConnect
{
    /// <summary>
    /// UI-free auto-connect form builder.
    ///
    /// <para>
    /// The desktop editor's <c>Views.AutoConnectWindow</c> shows one row per port
    /// of the instantiated module, with the signal the editor would connect. That
    /// window mixes two things: deciding <b>which signal matches a port</b> (pure
    /// logic) and <b>rendering the list</b> (Avalonia). This builder keeps only
    /// the first part, so the LSP host can serve the same form to VS Code
    /// (rendered as a webview) without an Avalonia dispatcher.
    /// </para>
    ///
    /// <para>
    /// The matching rule is the editor's: a signal whose name equals the port
    /// name, or the port name with an <c>_I</c> / <c>_O</c> / <c>_IO</c> suffix
    /// removed (case-insensitive). Candidates are ordered best match first.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives under <c>Snippets</c>.</b> Auto-connect is one of the
    /// editor's tools and every other tool lives in
    /// <see cref="SystemVerilogCore.Snippets"/>. The rule only reads the parse
    /// tree, so it needs no host type; the namespace was the only thing that made
    /// it look like a separate subsystem.
    /// </para>
    /// </summary>
    public static class AutoConnectBuilder
    {
        /// <summary>Port name suffixes the editor strips when matching signals.</summary>
        private static readonly string[] RemovePortSuffixes = { "_I", "_O", "_IO" };

        /// <summary>
        /// Builds the auto-connect form for the module instantiation that
        /// contains <paramref name="index"/>. Returns a model whose
        /// <see cref="AutoConnectModel.Message"/> explains why the form is empty
        /// when the caret is not on a resolvable instantiation.
        /// </summary>
        public static AutoConnectModel Build(
            Verilog.ParsedDocument parsedDocument,
            int index)
        {
            if (parsedDocument?.Root == null)
            {
                return new AutoConnectModel { Message = "the file has not been parsed yet" };
            }

            Verilog.BuildingBlocks.BuildingBlock? enclosing = parsedDocument.GetBuildingBlockAt(index);
            if (enclosing == null)
            {
                return new AutoConnectModel { Message = "the caret is not inside a module" };
            }

            Verilog.Items.ModuleInstantiation? instantiation =
                FindInstantiationAt(enclosing, parsedDocument, index);
            if (instantiation == null)
            {
                return new AutoConnectModel { Message = "the caret is not on a module instantiation" };
            }

            Verilog.BuildingBlocks.BuildingBlock? instanced = instantiation.GetInstancedBuildingBlock();
            if (instanced is not Verilog.IPortNameSpace portNameSpace)
            {
                return new AutoConnectModel
                {
                    Message = "the instantiated module could not be resolved",
                    ModuleName = instantiation.SourceName ?? "",
                    InstanceName = instantiation.Name ?? "",
                };
            }

            List<AutoConnectPort> ports = new();
            foreach (Verilog.DataObjects.Port port in portNameSpace.PortsList)
            {
                string? current = null;
                if (instantiation.PortConnection.TryGetValue(port.Name, out Verilog.Expressions.Expression? expression)
                    && expression != null)
                {
                    current = expression.CreateString();
                }

                List<string> candidates = GetCandidates(port, enclosing);
                ports.Add(new AutoConnectPort
                {
                    Name = port.Name,
                    Direction = DirectionName(port.Direction),
                    RichLabel = SystemVerilogCore.Ui.VerilogLabelUi.ToUi(
                        port.GetLabel(), SystemVerilogCore.Ui.UiTextKind.Monospace,
                        "port:" + port.Name),
                    PortGroup = port.PortGroupName,
                    CurrentConnection = current,
                    Candidates = candidates,
                    // A row needs no decision when it is already connected and
                    // no better candidate exists (the editor's Accept() would
                    // pick candidates[0], which is the same signal).
                    IsSettled = current != null
                        && (candidates.Count == 0 || candidates[0] == current),
                    // The candidates are whole signal names, so an existing
                    // connection that is a select / expression (AAA[2:1],
                    // {a, b}, ~x, ...) must not be replaced by candidates[0]:
                    // that would drop the select. The host keeps the written
                    // text for these rows.
                    KeepsExistingConnection = IsExpressionConnection(current, candidates),
                    // The connection and the candidate are signal references, so
                    // they carry the colour the parser gave the candidate signal
                    // (net / register / variable). Resolved from the enclosing
                    // module's elements; null when nothing matches (then the row
                    // keeps the default foreground).
                    ValueTone = ToneOfSignal(enclosing, candidates),
                });
            }

            return new AutoConnectModel
            {
                ModuleName = instantiation.SourceName ?? "",
                InstanceName = instantiation.Name ?? "",
                Ports = ports,
            };
        }

        /// <summary>
        /// The module instantiation whose source range contains
        /// <paramref name="index"/>, or null. Mirrors the editor's
        /// <c>AutoConnectSnippet</c> lookup (BeginIndexReference ..
        /// LastIndexReference).
        /// </summary>
        private static Verilog.Items.ModuleInstantiation? FindInstantiationAt(
            Verilog.BuildingBlocks.BuildingBlock enclosing,
            Verilog.ParsedDocument parsedDocument,
            int index)
        {
            Verilog.IndexReference iref = Verilog.IndexReference.Create(parsedDocument, null!, index);

            Verilog.Items.ModuleInstantiation? found = null;
            foreach (Verilog.Items.IBuildingBlockInstantiation instance
                     in enclosing.GetBuildingBlockInstantiations())
            {
                if (instance is not Verilog.Items.ModuleInstantiation module) continue;
                if (iref.IsSmallerThan(instance.BeginIndexReference)) continue;
                if (instance.LastIndexReference == null) continue;
                if (iref.IsGreaterThan(instance.LastIndexReference)) continue;
                found = module;
            }
            return found;
        }

        /// <summary>
        /// Signals of the enclosing module that match <paramref name="port"/>,
        /// best match first.
        ///
        /// <para>
        /// This is the <b>only</b> implementation of the rule. The desktop
        /// editor's <c>AutoConnectWindow.ConnectionItem.GetCantidates</c> calls
        /// it too, so the two hosts can never offer different candidates
        /// (previously each kept its own copy and they drifted).
        /// </para>
        /// </summary>
        public static List<string> GetCandidates(
            Verilog.DataObjects.Port port,
            Verilog.BuildingBlocks.BuildingBlock enclosing)
        {
            List<string> candidates = new();
            string portName = port.Name;

            foreach (Verilog.INamedElement element in enclosing.NamedElements)
            {
                if (string.Equals(element.Name, portName, StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(element.Name);
                    continue;
                }

                foreach (string suffix in RemovePortSuffixes)
                {
                    // The editor compares the suffix case-sensitively, but port
                    // names are commonly written lower-case (data_i) while the
                    // suffix list is upper-case, so match case-insensitively to
                    // keep the same intent.
                    if (!port.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                    string stripped = port.Name.Substring(0, port.Name.Length - suffix.Length);
                    if (string.Equals(element.Name, stripped, StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add(element.Name);
                        break;
                    }
                }
            }

            // de-duplicate while keeping the best-match order
            return candidates.Distinct(StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// The palette slot of the signal named by the first candidate, or null
        /// when it cannot be resolved.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The candidates are names taken from the enclosing module's elements,
        /// so the parser already knows whether each one is a net, a register or a
        /// variable. That is what the editor paints a reference with, and the
        /// form shows the same colour - the tone is never derived from the TEXT
        /// (a name alone cannot tell a net from a register).
        /// </para>
        /// <para>
        /// The first candidate is the one an accept writes, so its slot is the
        /// row's value tone. One tone per row keeps the model flat: the value and
        /// the candidate are both references to that one signal.
        /// </para>
        /// </remarks>
        internal static SystemVerilogCore.Documents.VerilogColorType? ToneOfSignal(
            Verilog.BuildingBlocks.BuildingBlock? enclosing, IReadOnlyList<string> candidates)
        {
            if (enclosing == null || candidates.Count == 0) return null;

            string name = candidates[0];
            foreach (Verilog.INamedElement element in enclosing.NamedElements)
            {
                if (!string.Equals(element.Name, name, StringComparison.Ordinal)) continue;

                // The parser's own slot. `Normal` means "no particular colour",
                // so it is reported as null and the host keeps its foreground.
                SystemVerilogCore.Documents.VerilogColorType tone =
                    (SystemVerilogCore.Documents.VerilogColorType)(byte)element.ColorType;
                return tone == SystemVerilogCore.Documents.VerilogColorType.Normal
                    ? null
                    : tone;
            }
            return null;
        }

        /// <summary>
        /// True when <paramref name="current"/> is an existing connection that
        /// the candidate list cannot reproduce, so "accept" must keep it.
        ///
        /// <para>
        /// Candidates are plain signal names taken from the enclosing module's
        /// namespace. Anything else - <c>AAA[2:1]</c>, <c>{a, b}</c>,
        /// <c>~x</c>, <c>obj.field</c>, a literal - is a deliberate connection
        /// the user wrote; replacing it with the whole signal would silently
        /// change the design. Such a row therefore keeps its text unless the
        /// user picks another connection explicitly.
        /// </para>
        ///
        /// <para>
        /// A connection is "reproducible" only when it is exactly one of the
        /// candidates, or when there are no candidates at all (nothing to
        /// replace it with).
        /// </para>
        /// </summary>
        private static bool IsExpressionConnection(string? current, List<string> candidates)
        {
            if (string.IsNullOrEmpty(current)) return false;
            foreach (string candidate in candidates)
            {
                if (string.Equals(candidate, current, StringComparison.Ordinal)) return false;
            }
            // Either an expression (AAA[2:1], {a, b}, ~x, ...) or a plain name
            // that simply has no matching signal in this module. Both must keep
            // the written text: there is nothing that can reproduce it.
            return true;
        }

        private static string DirectionName(Verilog.DataObjects.Port.DirectionEnum direction) => direction switch
        {
            Verilog.DataObjects.Port.DirectionEnum.Input => "input",
            Verilog.DataObjects.Port.DirectionEnum.Output => "output",
            Verilog.DataObjects.Port.DirectionEnum.Inout => "inout",
            Verilog.DataObjects.Port.DirectionEnum.Ref => "ref",
            _ => "",
        };

        /// <summary>
        /// The source range of the module instantiation at
        /// <paramref name="index"/>: its first token through its terminating
        /// <c>;</c> (end exclusive).
        ///
        /// <para>
        /// The hosts replace the instantiation as a whole when the form is
        /// applied, so both need the range. It used to be computed inside the
        /// LSP handler, which meant the desktop host would have needed a copy.
        /// </para>
        /// </summary>
        public static bool TryGetInstantiationRange(
            Verilog.ParsedDocument? parsedDocument,
            int index,
            out int start,
            out int end)
        {
            start = 0;
            end = 0;
            if (parsedDocument?.Root == null) return false;

            Verilog.BuildingBlocks.BuildingBlock? enclosing = parsedDocument.GetBuildingBlockAt(index);
            if (enclosing == null) return false;

            Verilog.Items.ModuleInstantiation? instantiation =
                FindInstantiationAt(enclosing, parsedDocument, index);
            if (instantiation?.LastIndexReference == null) return false;

            start = instantiation.BeginIndexReference.Indexes[^1];
            end = instantiation.LastIndexReference.Indexes[^1] + 1;
            return end > start;
        }

        /// <summary>
        /// Applies the user's choices and returns the replacement text for the
        /// instantiation, or null when the instantiation cannot be rebuilt.
        ///
        /// <para>
        /// <paramref name="selections"/> maps a port name to the signal to
        /// connect; a port missing from the map (or mapped to null / "") is
        /// left unconnected. The instantiation's <c>PortConnection</c> is
        /// updated in place and <c>CreateString</c> regenerates the text, the
        /// same way the editor's <c>AutoConnectWindow.Complete()</c> does.
        /// </para>
        ///
        /// <para>
        /// <b>The indent is taken from the instantiation, not from the caret.</b>
        /// It used to be passed in by the host, which read the indent of the
        /// caret's line - and the caret is usually ON a port row (the user opens
        /// the form from there). That row is already one tab deeper than the
        /// statement, so each accept fed the deeper indent back in and the
        /// connections crept rightwards: run auto-connect / accept repeatedly on
        /// a port line and the indent grows without bound. Deriving it from the
        /// instantiation's first token makes the operation idempotent.
        /// </para>
        /// </summary>
        public static string? Apply(
            Verilog.ParsedDocument parsedDocument,
            int index,
            IReadOnlyDictionary<string, string?> selections)
        {
            if (parsedDocument?.Root == null) return null;
            Verilog.BuildingBlocks.BuildingBlock? enclosing = parsedDocument.GetBuildingBlockAt(index);
            if (enclosing == null) return null;

            Verilog.Items.ModuleInstantiation? instantiation =
                FindInstantiationAt(enclosing, parsedDocument, index);
            if (instantiation?.BeginIndexReference == null) return null;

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

            string indent = GetInstantiationIndent(parsedDocument, instantiation);
            return instantiation.CreateString(indent);
        }

        /// <summary>
        /// The leading whitespace of the line the instantiation <b>starts</b> on.
        /// </summary>
        /// <remarks>
        /// Read from the statement, never from the caret: the caret is normally
        /// on a port row, which is already indented one level deeper, so using it
        /// made every re-apply add a level (see <see cref="Apply"/>).
        /// </remarks>
        private static string GetInstantiationIndent(
            Verilog.ParsedDocument parsedDocument,
            Verilog.Items.ModuleInstantiation instantiation)
        {
            Documents.IVerilogTextDocument? document = parsedDocument.VerilogDocument;
            if (document == null) return string.Empty;

            int start = instantiation.BeginIndexReference!.Indexes[^1];
            if (start < 0) return string.Empty;
            if (start > document.Length) start = document.Length;

            int line = document.GetLineAt(start);
            int lineStart = document.GetLineStartIndex(line);

            StringBuilder sb = new();
            for (int i = lineStart; i < document.Length; i++)
            {
                char ch = document.GetCharAt(i);
                if (ch != ' ' && ch != '\t') break;
                sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}
