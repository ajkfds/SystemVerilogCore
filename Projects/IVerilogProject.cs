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
        /// <remarks>
        /// Named as the concrete <see cref="Data.VerilogItemProject"/>: the tree
        /// is this assembly's and its root IS the project, so the parser asks it
        /// directly (the item at a relative path, a file by name) instead of
        /// going through a two-method contract.
        /// </remarks>
        Data.VerilogItemProject Items { get; }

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

        // NOTE: `IVerilogDiagnosticLog? Log` used to sit here. It had no
        // implementation - the language server returned null - so every write
        // through it was a silent no-op. The parser now records what it could
        // not resolve on the parse result itself (`UnfoundModules`), and
        // SimulationSetup collects the human-readable lines when it walks.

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
    // deleted - see the note at the end of this file

    // NOTE: `IVerilogItemTree` / `IVerilogItem` / `IVerilogItemList` used to sit
    // here. They were the parser's view of the tree because the tree lived in
    // the editor (`CodeEditor2.Data.Item`); it is `Data.VerilogItem` now, in
    // this assembly, and there is one host. The three contracts therefore only
    // wrapped the class - and `IVerilogItem.Items` forced an explicit
    // implementation that re-typed the child list. They are deleted;
    // `IVerilogProject.Items` is a `Data.VerilogItem` and the include walk uses
    // that class's own members.
}
