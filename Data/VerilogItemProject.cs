using System;
using System.Collections.Generic;
using System.IO;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// The root of a project's item tree, and the project settings the parser
    /// reads.
    ///
    /// <para>
    /// This is the UI-free counterpart of the editor's <c>Data.Project</c>: the
    /// same role (a tree root that resolves relative paths and owns the parser
    /// settings) without the editor's file watching, property editing or UI
    /// hooks. A host that has the editor keeps using the editor's project; a host
    /// that does not (the language server) uses this one.
    /// </para>
    ///
    /// <para>
    /// <b>Two projects, one tree shape.</b> Having both is deliberate for now,
    /// the same way the language server keeps its own file buffers: the editor's
    /// project is a superset (it also loads, saves and watches files), and moving
    /// it wholesale is a separate step. What matters is that the tree the parser
    /// walks has the same shape in both hosts.
    /// </para>
    /// </summary>
    public class VerilogItemProject : VerilogItem,
        // The parser's view of a project: its item tree, its settings, the
        // project registry and the host hooks. Implementing them here is what
        // lets a host without the editor hand the parser a project at all.
        Projects.IVerilogProject,
        Projects.IVerilogItemTree
    {
        private readonly Dictionary<string, VerilogItem> itemsByRelativePath =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Resolves another loaded project by name (for <c>// @project</c>), or
        /// null. The host supplies this; a host with a single project can leave
        /// it null.
        /// </summary>
        public Func<string, Projects.IVerilogProject?>? ProjectResolver { get; set; }

        /// <summary>
        /// Where the parser's informational log lines go, or null to drop them.
        /// </summary>
        public Parsing.IVerilogDiagnosticLog? Log { get; set; }

        /// <summary>
        /// Creates the include instances the parser records for
        /// <c>include</c> directives, or null when this host makes none.
        /// </summary>
        public Documents.IVerilogIncludeFileFactory? IncludeFileFactory { get; set; }

        /// <summary>
        /// Absolute root directory, or an empty string when unknown. Relative
        /// paths are resolved against it.
        /// </summary>
        public string RootPath { get; set; } = string.Empty;

        /// <summary>
        /// The parser settings of this project, or null when none are attached.
        /// </summary>
        public Projects.IVerilogProjectSettings? Settings { get; set; }

        /// <summary>
        /// The absolute path of <paramref name="relativePath"/>, or an empty
        /// string when no root is known.
        /// </summary>
        public string GetAbsolutePath(string? relativePath)
        {
            if (string.IsNullOrEmpty(RootPath)) return string.Empty;
            if (string.IsNullOrEmpty(relativePath)) return RootPath;
            return Path.Combine(
                RootPath,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// The item registered under <paramref name="relativePath"/>, or null.
        /// '/' and '\' are both accepted (the parser normalises to '/', the
        /// editor's paths use the platform separator).
        /// </summary>
        public VerilogItem? FindByRelativePath(string? relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return this;
            string normalized = Normalize(relativePath);
            return itemsByRelativePath.TryGetValue(normalized, out VerilogItem? item) ? item : null;
        }

        /// <summary>Registers <paramref name="item"/> under its relative path.</summary>
        public void RegisterRelativePath(VerilogItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.RelativePath)) return;
            itemsByRelativePath[Normalize(item.RelativePath)] = item;
        }

        /// <summary>Drops a registration (the item left the project).</summary>
        public void UnregisterRelativePath(string? relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return;
            itemsByRelativePath.Remove(Normalize(relativePath));
        }

        private static string Normalize(string relativePath) =>
            relativePath.Replace('\\', '/').Trim('/');

        // ---- Projects.IVerilogProject ------------------------------------
        // The parser-facing view. `Items` collides with VerilogItem.Items (the
        // child list), so it is an explicit implementation: the parser asks for
        // the tree ROOT, which is this project itself.

        string Projects.IVerilogProject.Name => Name;

        Projects.IVerilogItemTree Projects.IVerilogProject.Items => this;

        Projects.IVerilogProjectSettings? Projects.IVerilogProject.Settings => Settings;

        Projects.IVerilogProject? Projects.IVerilogProject.ResolveProject(string name) =>
            ProjectResolver?.Invoke(name);

        Parsing.IVerilogDiagnosticLog? Projects.IVerilogProject.Log => Log;

        Documents.IVerilogIncludeFileFactory? Projects.IVerilogProject.IncludeFileFactory =>
            IncludeFileFactory;

        /// <summary>
        /// The absolute path of <paramref name="relativePath"/> under
        /// <see cref="RootPath"/>, or null when no root is known.
        /// </summary>
        string? Projects.IVerilogProject.GetAbsolutePath(string? relativePath)
        {
            string? resolved = GetAbsolutePath(relativePath);
            return string.IsNullOrEmpty(resolved) ? null : resolved;
        }

        // ---- Projects.IVerilogItemTree -----------------------------------
        // The two questions the parser asks the tree: "the item at this relative
        // path" (same-folder include) and "a file with this name" (fallback when
        // the include path has a directory prefix).

        Projects.IVerilogItem? Projects.IVerilogItemTree.FindByRelativePath(string relativePath) =>
            FindByRelativePath(relativePath);

        Projects.IVerilogItem? Projects.IVerilogItemTree.FindByName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;

            foreach (VerilogItem item in Items)
            {
                Projects.IVerilogItem? found = FindByName(item, fileName);
                if (found != null) return found;
            }
            return null;
        }

        private static Projects.IVerilogItem? FindByName(VerilogItem item, string fileName)
        {
            if (item is VerilogItemFile
                && string.Equals(item.Name, fileName, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }

            foreach (VerilogItem child in item.Items)
            {
                Projects.IVerilogItem? found = FindByName(child, fileName);
                if (found != null) return found;
            }
            return null;
        }
    }

    /// <summary>
    /// A source file in the item tree: the node the parser resolves an
    /// <c>include</c> or an instantiation to.
    ///
    /// <para>
    /// The UI-free counterpart of the editor's <c>Data.TextFile</c>. It carries
    /// the identity the tree needs (name, relative path, absolute path, whether
    /// it is SystemVerilog) and the parse result slot; the buffer and the
    /// document stay with the host, which is why this type does not have them.
    /// </para>
    /// </summary>
    public class VerilogItemFile : VerilogItem
    {
        /// <summary>Absolute path on disk, or null for an in-memory file.</summary>
        public virtual string? AbsolutePath { get; set; }

        /// <summary>True when the file is SystemVerilog (as opposed to Verilog-2001).</summary>
        public virtual bool SystemVerilog { get; set; }
    }
}
