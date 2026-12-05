using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Ui;

namespace SystemVerilogCore.Menus
{
    /// <summary>
    /// The <b>Property</b> row of the navigate-node menu, as a
    /// <see cref="UiSelectionForm"/>.
    ///
    /// <para>
    /// <b>What this replaces.</b> The row used to answer with a block of text
    /// (<see cref="NavigateNodeMenuBuilder.InvokeResult.Text"/>) that the client
    /// opened as a read-only document. That worked, but it is a different
    /// presentation for every host and it cannot be interacted with: the user gets
    /// a plain text dump in a tab that looks like a source file. The form
    /// mechanism the auto-connect snippet already uses is the better fit - one
    /// definition, the same rows in the desktop editor and in VS Code, and rows
    /// that can carry an action later without inventing a second shape.
    /// </para>
    ///
    /// <para>
    /// <b>Same mechanism, no second engine.</b> This only <b>describes</b> the
    /// rows; <see cref="UiSelectionFormController"/> owns the keyboard model, the
    /// selection, the states and the wire shape, exactly as it does for
    /// auto-connect. The property form is a <b>navigation list</b> (it sets
    /// <see cref="UiSelectionForm.Activate"/>), so it renders as a read-only list
    /// you browse and close with Escape - there is nothing to write, so no
    /// accept / reject / apply controls are drawn.
    /// </para>
    ///
    /// <para>
    /// <b>Why the rows are (name, value) pairs.</b> A property is a fact about the
    /// node, not a value the user picks, so the form's "current value" slot holds
    /// it and <see cref="UiSelectionForm.RenderRow"/> prints it as
    /// <c>name: value</c>. The row <see cref="UiSelectionRow.Key"/> is the property
    /// name, which is what lets a host act on one row later (a future "jump to the
    /// declaration" row) without changing the form.
    /// </para>
    /// </summary>
    public static class NodePropertyFormBuilder
    {
        /// <summary>
        /// The <c>kind</c> the client sends to <c>rtl/ui/open</c> for this form.
        /// </summary>
        /// <remarks>
        /// A form kind of its own (rather than reusing <c>snippetForm</c>) because
        /// this form is about a <b>node</b>, not about a caret position: it needs
        /// the node's identity and paths, and no document offset at all.
        /// </remarks>
        public const string FormKind = "nodeProperty";

        /// <summary>
        /// Describes the property form for <paramref name="context"/>.
        /// </summary>
        /// <param name="context">The node the Property row was run for.</param>
        /// <param name="simulationSetupText">
        /// Optional: the simulation file list, when the host can collect it. Only
        /// used for its "top:" line, so the form can name the top module.
        /// </param>
        public static UiSelectionForm Describe(
            NavigateNodeMenuContext context,
            string? simulationSetupText = null)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            List<UiSelectionRow> rows = new();
            foreach (KeyValuePair<string, string?> property in Collect(context, simulationSetupText))
            {
                rows.Add(new UiSelectionRow
                {
                    Key = property.Key,
                    Label = property.Key,
                    // The form's value slot carries the fact itself; the row
                    // renders it as "name: value".
                    CurrentValue = property.Value,
                    Candidates = Array.Empty<string>(),
                });
            }

            return new UiSelectionForm
            {
                Title = BuildTitle(context),
                Subtitle = "Read-only properties of the selected node - Esc to close.",
                EmptyMessage = "this node has no properties to show",
                Rows = rows,
                // A navigation list: the rows are facts, not decisions. Setting
                // Activate is what makes the controller draw a read-only list
                // (no accept / reject buttons, no apply button) while keeping the
                // same keyboard model and the same wire shape.
                Activate = (index, key) => Array.Empty<HostAction>(),
                RenderRow = RenderRow,
            };
        }

        /// <summary>
        /// The form's heading: the node's label and what kind of node it is.
        /// </summary>
        private static string BuildTitle(NavigateNodeMenuContext context)
        {
            string label = context.NodeLabel ?? "";
            string kind = DescribeKind(context.Kind);
            if (label.Length == 0) return "Property: " + kind;
            return "Property: " + label + "  (" + kind + ")";
        }

        /// <summary>
        /// The rows, in display order. Only facts the host actually has are
        /// listed: a node without a path or a parse result simply has fewer rows,
        /// so the form never invents a value.
        /// </summary>
        private static List<KeyValuePair<string, string?>> Collect(
            NavigateNodeMenuContext context,
            string? simulationSetupText)
        {
            List<KeyValuePair<string, string?>> rows = new();

            rows.Add(new KeyValuePair<string, string?>("kind", DescribeKind(context.Kind)));

            if (!string.IsNullOrEmpty(context.NodeLabel))
            {
                rows.Add(new KeyValuePair<string, string?>("label", context.NodeLabel));
            }
            if (!string.IsNullOrEmpty(context.InstancePath))
            {
                rows.Add(new KeyValuePair<string, string?>("instance path", context.InstancePath));
            }
            if (!string.IsNullOrEmpty(context.WorkspaceRelativePath))
            {
                rows.Add(new KeyValuePair<string, string?>("path", context.WorkspaceRelativePath));
            }
            if (!string.IsNullOrEmpty(context.FsPath))
            {
                rows.Add(new KeyValuePair<string, string?>("file", context.FsPath));
            }
            if (!string.IsNullOrEmpty(context.DirPath))
            {
                rows.Add(new KeyValuePair<string, string?>("folder", context.DirPath));
            }

            AppendParseFacts(rows, context.File);
            AppendTopModule(rows, simulationSetupText);

            return rows;
        }

        /// <summary>
        /// What the node's parse result says: error / warning counts, the building
        /// blocks it declares and the ports of the block the node stands for.
        /// </summary>
        /// <remarks>
        /// Everything here is read from the parse result, so a node whose file has
        /// not been parsed simply reports that instead of showing zeroes - "0
        /// errors" on an unparsed file would be a lie the user cannot tell apart
        /// from a clean file.
        /// </remarks>
        private static void AppendParseFacts(
            List<KeyValuePair<string, string?>> rows,
            IVerilogSourceFile? file)
        {
            if (file == null) return;

            SystemVerilogCore.Verilog.ParsedDocument? parsed =
                file.VerilogParsedResult as SystemVerilogCore.Verilog.ParsedDocument;
            if (parsed?.Root == null)
            {
                rows.Add(new KeyValuePair<string, string?>("parsed", "no (the file has not been parsed yet)"));
                return;
            }

            rows.Add(new KeyValuePair<string, string?>("errors", parsed.ErrorCount.ToString()));
            rows.Add(new KeyValuePair<string, string?>("warnings", parsed.WarningCount.ToString()));

            // The block the node stands for: the instance's own module when the
            // node is an instance, otherwise every block the file declares.
            List<SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock> blocks = new();
            foreach (SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock block
                     in parsed.Root.BuildingBlocks.Values)
            {
                if (block is SystemVerilogCore.Verilog.BuildingBlocks.Class) continue;
                if (block is SystemVerilogCore.Verilog.BuildingBlocks.InterfaceClass) continue;
                blocks.Add(block);
            }

            if (blocks.Count == 0)
            {
                rows.Add(new KeyValuePair<string, string?>("building blocks", "none"));
                return;
            }

            StringBuilder names = new();
            foreach (SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock block in blocks)
            {
                if (names.Length > 0) names.Append(", ");
                names.Append(block.Name);
            }
            rows.Add(new KeyValuePair<string, string?>("building blocks", names.ToString()));

            // Ports are what the user most often opens this form to check, so they
            // are one row per block rather than a count.
            foreach (SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock block in blocks)
            {
                if (block is not SystemVerilogCore.Verilog.IPortNameSpace portNameSpace) continue;
                if (portNameSpace.PortsList.Count == 0) continue;

                StringBuilder ports = new();
                foreach (SystemVerilogCore.Verilog.DataObjects.Port port in portNameSpace.PortsList)
                {
                    if (ports.Length > 0) ports.Append(", ");
                    ports.Append(DescribePort(port));
                }
                rows.Add(new KeyValuePair<string, string?>("ports of " + block.Name, ports.ToString()));
            }
        }

        /// <summary>
        /// The top module of the simulation, taken from the host's setup text.
        /// </summary>
        /// <remarks>
        /// The full file list is not repeated here: it is what the "Simulation
        /// Setup" row is for. Only the <c>top:</c> line is reused, because it is
        /// the one fact the property form cannot derive on its own (which
        /// instantiations the elaborated design actually reaches).
        /// </remarks>
        private static void AppendTopModule(
            List<KeyValuePair<string, string?>> rows,
            string? simulationSetupText)
        {
            if (string.IsNullOrEmpty(simulationSetupText)) return;

            foreach (string line in simulationSetupText.Split('\n'))
            {
                string trimmed = line.Trim();
                if (!trimmed.StartsWith("top:", StringComparison.Ordinal)) continue;

                string top = trimmed.Substring("top:".Length).Trim();
                if (top.Length > 0) rows.Add(new KeyValuePair<string, string?>("top module", top));
                return;
            }
        }

        /// <summary>One port, as <c>input logic clk_i</c>.</summary>
        private static string DescribePort(SystemVerilogCore.Verilog.DataObjects.Port port)
        {
            string direction = port.Direction switch
            {
                SystemVerilogCore.Verilog.DataObjects.Port.DirectionEnum.Input => "input ",
                SystemVerilogCore.Verilog.DataObjects.Port.DirectionEnum.Output => "output ",
                SystemVerilogCore.Verilog.DataObjects.Port.DirectionEnum.Inout => "inout ",
                SystemVerilogCore.Verilog.DataObjects.Port.DirectionEnum.Ref => "ref ",
                _ => "",
            };
            return direction + port.Name;
        }

        /// <summary>
        /// How one row reads: <c>name: value</c>. A property without a value reads
        /// as just its name, so the form never prints a dangling separator.
        /// </summary>
        private static string RenderRow(UiSelectionRow row, string? result)
        {
            if (string.IsNullOrEmpty(result)) return row.Label;
            return row.Label + ": " + result;
        }

        /// <summary>Human readable name of a node kind.</summary>
        internal static string DescribeKind(HierarchyMenuCatalog.AppliesTo kind) => kind switch
        {
            HierarchyMenuCatalog.AppliesTo.Project => "project",
            HierarchyMenuCatalog.AppliesTo.Folder => "folder",
            HierarchyMenuCatalog.AppliesTo.File => "file",
            HierarchyMenuCatalog.AppliesTo.Instance => "instance",
            HierarchyMenuCatalog.AppliesTo.Header => "header",
            HierarchyMenuCatalog.AppliesTo.Package => "package",
            _ => "unknown",
        };
    }
}
