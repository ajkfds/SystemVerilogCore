namespace SystemVerilogCore.Projects
{
    /// <summary>
    /// A project (workspace) as the parser sees it: the root of an item tree
    /// plus the per-project settings.
    ///
    /// <para>
    /// The editor calls this a <c>Project</c>; the language server maps it to a
    /// workspace folder. Both need the same three things while parsing:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item>a name, used by <c>// @project &lt;name&gt;</c> to reference a
    /// different project's modules,</item>
    /// <item>the project's settings (<c>ProjectProperty</c>: macros, system
    /// functions, name spaces, rule set, ...),</item>
    /// <item>the root of the item tree, so <c>`include</c> can be resolved.</item>
    /// </list>
    ///
    /// <para>
    /// This assembly stays UI-free: no Avalonia, no editor types.
    /// </para>
    /// </summary>
    public interface IVerilogProject
    {
        /// <summary>
        /// Project name. It is the value written in a
        /// <c>// @project &lt;name&gt;</c> annotation and the key
        /// <see cref="IVerilogProject.ResolveProject"/> looks a project up by.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// The root of this project's item tree.
        /// </summary>
        IVerilogItemTree Items { get; }

        /// <summary>
        /// This project's parser settings, or null when none are configured.
        ///
        /// <para>
        /// Named as the concrete <see cref="Verilog.VerilogProjectSettings"/>
        /// rather than through a settings interface: that class is the only
        /// settings type, so a parse site can read the name spaces and tables
        /// without a cast (and without a cast that can fail). The
        /// editor's <c>Project.ProjectProperties["Verilog"]</c> and the language
        /// server's per-workspace settings are both this type.
        /// </para>
        /// </summary>
        Verilog.VerilogProjectSettings? Settings { get; }

        /// <summary>
        /// Resolves another loaded project by name, for
        /// <c>// @project &lt;name&gt;</c> references.
        ///
        /// <para>
        /// Returns null when no project with that name is loaded, in which case
        /// the caller keeps using the local project. Hosts implement this over
        /// their own project registry (the editor's <c>Global.Projects</c>, the
        /// language server's per-workspace-folder projects).
        /// </para>
        /// </summary>
        IVerilogProject? ResolveProject(string name);

        /// <summary>
        /// The sink for the parser's informational log lines, or null when the
        /// host has nowhere to show them.
        ///
        /// <para>
        /// Parse sites used to call the editor's static
        /// <c>Controller.AppendLog</c> directly to report things like
        /// "## unfound module X at Y". That made the parser reference the editor
        /// assembly and left the language server calling a UI singleton that
        /// does not exist there. Hosts that have no log view simply return null
        /// and the line is dropped - a log line never affects the parse result.
        /// </para>
        /// </summary>
        Parsing.IVerilogDiagnosticLog? Log { get; }

        /// <summary>
        /// Creates the include instances the parser records for
        /// <c>include</c> directives, or null when this host cannot make them.
        ///
        /// <para>
        /// The include wrapper is an item-tree node, so the parser asks the
        /// project for a factory rather than building one itself. A host with no
        /// item tree returns null and the parser reports the include as
        /// unresolved.
        /// </para>
        ///
        /// <para>
        /// Named as the concrete <see cref="Data.VerilogIncludeFileFactory"/>:
        /// it is the only factory, and it registers into a
        /// <see cref="Data.VerilogItemProject"/> tree.
        /// </para>
        /// </summary>
        Data.VerilogIncludeFileFactory? IncludeFileFactory { get; }

        /// <summary>
        /// The absolute path of <paramref name="relativePath"/> under this
        /// project's root, or null when it has none.
        /// </summary>
        /// <remarks>
        /// The simulator backend needs absolute paths, and a file list can span
        /// projects - each file has to be resolved against the project that owns
        /// it, so this is asked of the project rather than of a global root.
        /// </remarks>
        string? GetAbsolutePath(string? relativePath);
    }

    // NOTE: `IVerilogProjectResolver` used to sit here (a `FindProject(name)`
    // lookup). Nothing implemented it: `IVerilogProject.ResolveProject` is the
    // method the parser actually calls, and each host answers it its own way
    // (`VerilogItemProject.ProjectResolver` delegate for the language server).

    /// <summary>
    /// The item tree of a project: a root item that can be searched.
    ///
    /// <para>
    /// The parser only ever asks two questions of it, both from
    /// <c>`include</c> resolution:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item>find the file at a project-relative path (same-folder
    /// include),</item>
    /// <item>find a file by name anywhere in the project (fallback when the
    /// include path has a directory prefix).</item>
    /// </list>
    /// </summary>
    public interface IVerilogItemTree
    {
        /// <summary>
        /// Returns the item at the given project-relative path, or null.
        /// The path is '/'-separated.
        /// </summary>
        IVerilogItem? FindByRelativePath(string relativePath);

        /// <summary>
        /// Returns a file item whose name matches <paramref name="fileName"/>,
        /// or null. Used as the include fallback.
        /// </summary>
        IVerilogItem? FindByName(string fileName);
    }

    /// <summary>
    /// An item in a project's tree: a folder or a file.
    /// </summary>
    public interface IVerilogItem
    {
        /// <summary>Display name (usually the file name).</summary>
        string Name { get; }

        /// <summary>Project-relative path, '/'-separated.</summary>
        string RelativePath { get; }

        /// <summary>
        /// This item's children, or null when it has none.
        ///
        /// <para>
        /// Read-only view: the parser walks the tree through it (hierarchy and
        /// include resolution). Writing is a separate concern
        /// (<see cref="IVerilogItemList"/>) because only one path needs it and
        /// only the editor can service it.
        /// </para>
        /// </summary>
        IVerilogItemList? Items { get; }
    }
}
