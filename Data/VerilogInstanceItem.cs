using System.Collections.Generic;
using SystemVerilogCore.Parsing;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.Expressions;
using SystemVerilogCore.Verilog.Items;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// An instance node in the project's item tree: a module / interface
    /// instantiation that was parsed on demand.
    ///
    /// <para>
    /// <b>Why this is created by the parser.</b> When a file instantiates a
    /// module with parameter overrides (<c>child #(.WIDTH(4)) u(...)</c>), the
    /// override changes the port widths and the <c>generate</c> branches, so the
    /// instantiated module has to be parsed <b>as that instance</b>. The parser
    /// drives that parse itself, and the result belongs in the project's item
    /// tree - which is a UI-free structure now (<see cref="VerilogItemProject"/>),
    /// so the parser can record it without a host hook. Hosts only learn that
    /// the tree changed (<see cref="VerilogItem.PresentationChanged"/>) and
    /// rebuild their own nodes.
    /// </para>
    ///
    /// <para>
    /// <b>Why a separate type.</b> A plain <see cref="VerilogItem"/> is a file or
    /// a folder: it answers "what does this path contain". An instance answers
    /// different questions (which instantiation produced it, with which
    /// overrides, of which building block). Keeping them as separate types means
    /// the item tree never has to guess, and the instance-only facts do not
    /// pollute the path-resolution tree.
    /// </para>
    /// </summary>
    public sealed class VerilogInstanceItem : VerilogItem
    {
        /// <summary>
        /// The instantiation this node stands for. Carries the parameter
        /// overrides, which is what makes this instance's parse different from
        /// the file's plain parse.
        /// </summary>
        public IBuildingBlockInstantiation? InstantiatingItem { get; init; }

        /// <summary>
        /// The parse result produced for this instance (with its parameter
        /// overrides applied), or null until it has been parsed.
        ///
        /// <para>
        /// Overrides <see cref="VerilogItem.ParsedResult"/>: an instance's result
        /// is its own (the file parsed as this instance), not the file's plain
        /// parse, so it is stored per node.
        /// </para>
        /// </summary>
        public override Parsing.IParsedDocument? ParsedResult
        {
            get => instanceParsedResult ?? base.ParsedResult;
            set => instanceParsedResult = value;
        }

        private Parsing.IParsedDocument? instanceParsedResult;

        /// <summary>
        /// The name of the instantiated building block (the module / interface
        /// being instantiated), not the instance name.
        /// </summary>
        public string? InstancedBuildingBlockName { get; init; }

        /// <summary>
        /// The instantiated building block, once it resolves. Null while the
        /// definition has not been parsed yet.
        /// </summary>
        public BuildingBlock? InstancedBuildingBlock { get; set; }

        /// <summary>
        /// <c>true</c> when the instantiation resolves into a different project
        /// (<c>// @project &lt;name&gt;</c>).
        /// </summary>
        /// <remarks>
        /// <para>
        /// The instantiation records the name of the project it resolved the
        /// block in, so the comparison is exact and needs no second lookup: a
        /// local instance reports this project's own name and compares equal.
        /// </para>
        /// <para>
        /// Read through the contract, not the concrete
        /// <see cref="Verilog.Items.ModuleInstantiation"/>, so an interface /
        /// program / UDP instantiation is answered too (they never carry an
        /// <c>// @project</c>, so they answer <c>false</c>).
        /// </para>
        /// </remarks>
        public bool IsCrossProject
        {
            get
            {
                if (InstantiatingItem == null) return false;

                string declared = InstantiatingItem.SourceProjectName;
                if (string.IsNullOrEmpty(declared)) return false;

                // Compared against the INSTANTIATION's project, not this node's:
                // the parser recorded SourceProjectName from that very project,
                // so the two are the same object for a local instantiation. The
                // node's own Project is the UI-free item tree (named "root"),
                // which would never match and would mark every instance as
                // cross-project.
                string? ownName = InstantiatingItem.Project?.Name;
                if (string.IsNullOrEmpty(ownName)) return false;

                return !string.Equals(declared, ownName, System.StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// The instantiation's parameter overrides, as a plain dictionary.
        /// </summary>
        public IReadOnlyDictionary<string, Expression> ParameterOverrides =>
            (IReadOnlyDictionary<string, Expression>?)
                InstantiatingItem?.ParameterOverrides
            ?? new Dictionary<string, Expression>();

        /// <summary>
        /// The parse-cache key of this instance (module name + parameter
        /// overrides), used to tell two instances of the same module apart.
        /// </summary>
        public string? InstanceKey =>
            InstancedBuildingBlock?.File is { } file && InstancedBuildingBlockName is { } name
                ? Verilog.ParsedDocument.KeyGenerator(
                    file, name, (Dictionary<string, Expression>?)InstantiatingItem?.ParameterOverrides)
                : null;
    }
}
