using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Menus
{
    /// <summary>
    /// The node a navigate-node menu is being built for, described the same way
    /// by every host.
    ///
    /// <para>
    /// The desktop editor knows the node as a <c>NavigatePanelNode</c> and VS Code
    /// knows it as a tree item, but every row only needs the same handful of
    /// facts: which kind of node it is, which file it represents, and the paths
    /// the file operations act on. Keeping that in one plain class is what lets
    /// <see cref="NavigateNodeMenuBuilder"/> serve both hosts without knowing
    /// either UI.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.NavigateNodeMenuContext</c>), so the language
    /// server had to reference the editor stack to build a node menu. The file is
    /// the UI-free <see cref="IVerilogSourceFile"/> contract now.
    /// </para>
    /// </summary>
    public sealed class NavigateNodeMenuContext
    {
        /// <summary>Kind of node the menu is for.</summary>
        public HierarchyMenuCatalog.AppliesTo Kind { get; init; } = HierarchyMenuCatalog.AppliesTo.None;

        /// <summary>
        /// The file the node belongs to. For an instance this is the instance's
        /// own parse result (it carries the parameter overrides written at the
        /// instantiation), which is what the simulation setup needs.
        /// </summary>
        public IVerilogSourceFile? File { get; init; }

        /// <summary>Text shown in the tree for the node.</summary>
        public string? NodeLabel { get; init; }

        /// <summary>Readable instance path ("u_mid.u_leaf"); null for files.</summary>
        public string? InstancePath { get; init; }

        /// <summary>
        /// URI of the file the instance chain's ROOT lives in, or null for a
        /// plain file node.
        /// </summary>
        /// <remarks>
        /// <b>The chain is relative to this file, not to
        /// <see cref="File"/>.</b> For an instance node, <see cref="File"/> is the
        /// INSTANTIATED module's source (a different document), while the chain
        /// of names was accumulated while walking the tree from the file the
        /// expansion was requested on. Resolving the chain against
        /// <see cref="File"/> therefore fails for anything below the first level,
        /// and the row then answered for the module's DECLARED parameters instead
        /// of the instance's overrides.
        /// </remarks>
        public string? ParentUri { get; init; }

        /// <summary>
        /// The instance names below <see cref="ParentUri"/>, outermost first;
        /// empty for a file node.
        /// </summary>
        /// <remarks>
        /// This is the tree's own addressing (the same pair the listing reports
        /// and <c>rtl/reparse</c> carries), so a row that needs the instance's
        /// parse can ask for exactly the node the user right-clicked.
        /// </remarks>
        public IReadOnlyList<string> InstancePathSegments { get; init; } = Array.Empty<string>();

        /// <summary>Workspace-relative path ("src/rtl/top.sv"), used by Copy Path.</summary>
        public string? WorkspaceRelativePath { get; init; }

        /// <summary>Absolute path of the node's file.</summary>
        public string? FsPath { get; init; }

        /// <summary>
        /// Absolute directory the node lives in: a folder node is its own
        /// directory, a file / instance uses the directory of its file. This is
        /// where the Add operations create the new item.
        /// </summary>
        public string? DirPath { get; init; }

        /// <summary>
        /// Produces the body of the "simulation setup" row, or null when this
        /// host cannot collect it.
        ///
        /// <para>
        /// The row lists the files the simulator would compile, which is collected
        /// by walking the host's item tree. That tree belongs to the host (the
        /// editor's project / the language server's workspace), so the collection
        /// is a host operation: this contract only carries the callback, and the
        /// row reports itself as unavailable when no host supplied one.
        /// </para>
        /// <para>
        /// <b>It is the expensive callback.</b> Collecting the list means walking
        /// every instantiation of the design, which needs the bodies of every
        /// module below the top - so a host parses the hierarchy to the leaves
        /// before answering, and the invocation takes as long as that parse. It is
        /// therefore called only when the user invokes the row, never while
        /// BUILDING the menu (see <see cref="NavigateNodeMenuBuilder.Build"/>).
        /// </para>
        /// </summary>
        public Func<NavigateNodeMenuContext, string?>? SimulationSetupText { get; init; }

        /// <summary>
        /// Re-parses the whole hierarchy and returns a short report, or null when
        /// this host cannot.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The "Parse All Items" row. Only the host can drive the parser, so the
        /// work is a host operation and this contract carries the callback - the
        /// same shape as <see cref="SimulationSetupText"/>.
        /// </para>
        /// <para>
        /// <b>It ignores the re-parse request flags on purpose.</b> The flags
        /// (<c>VerilogItem.ReparseRequested</c>) let a pass skip items an edit did
        /// not touch, but their propagation can miss. This row is what the user
        /// reaches for when the tree looks stale, so it must not depend on them.
        /// </para>
        /// </remarks>
        public Func<NavigateNodeMenuContext, string?>? ParseAllItemsText { get; init; }

        /// <summary>
        /// Maps the VS Code node kind string ("folder" / "file" / "instance")
        /// onto the catalog flags. Unknown kinds yield
        /// <see cref="HierarchyMenuCatalog.AppliesTo.None"/>, which makes the
        /// menu empty rather than wrong.
        /// </summary>
        public static HierarchyMenuCatalog.AppliesTo KindFromName(string? nodeKind)
        {
            switch (nodeKind)
            {
                case "project": return HierarchyMenuCatalog.AppliesTo.Project;
                case "folder": return HierarchyMenuCatalog.AppliesTo.Folder;
                case "file": return HierarchyMenuCatalog.AppliesTo.File;
                case "instance": return HierarchyMenuCatalog.AppliesTo.Instance;
                case "header": return HierarchyMenuCatalog.AppliesTo.Header;
                case "package": return HierarchyMenuCatalog.AppliesTo.Package;
                default: return HierarchyMenuCatalog.AppliesTo.None;
            }
        }
    }
}
