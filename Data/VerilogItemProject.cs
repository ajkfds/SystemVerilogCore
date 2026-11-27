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
    public class VerilogItemProject : VerilogItem
    {
        private readonly Dictionary<string, VerilogItem> itemsByRelativePath =
            new(StringComparer.OrdinalIgnoreCase);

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
