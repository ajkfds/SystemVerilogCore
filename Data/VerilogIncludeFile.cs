using System;
using System.Collections.Generic;
using SystemVerilogCore.Parsing;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// An <c>include</c>d header: the wrapper the parser records per
    /// <c>include</c> directive.
    ///
    /// <para>
    /// The parser records one per <c>include</c> so a later pass can re-parse
    /// the included file together with its parent and so the parent's colour
    /// table can be refreshed from it. It is also an item-tree node
    /// (<see cref="VerilogItem"/>), so the tree can show it without a second
    /// representation.
    /// </para>
    ///
    /// <para>
    /// <b>Why this is a class and not a contract.</b> It used to implement
    /// <c>Documents.IVerilogIncludeFile</c>, which existed because the editor's
    /// include node was a different type: an <c>InstanceTextFile</c> with an
    /// item-tree node, a project and a parent file. The contract therefore
    /// carried the same values under different names
    /// (<c>IncludeId</c> / <c>IncludeParsedDocument</c> / <c>SourceFile</c>) to
    /// avoid CS0229 against the editor's base interface, and every read site
    /// paid for a cast. This repository now has one host and one wrapper, so
    /// the contract only duplicated this class. It is deleted.
    /// </para>
    /// </summary>
    public sealed class VerilogIncludeFile : VerilogItem
    {
        /// <summary>The include's parse result, or null until parsed.</summary>
        public IParsedDocument? ParsedDocument { get; set; }

        /// <summary>The included file, as a source file.</summary>
        public Documents.IVerilogSourceFile? SourceFile { get; set; }

        /// <summary>
        /// Where the <c>include</c> directive appeared (the parser's opaque
        /// token). The real pass finds this entry again by position.
        /// </summary>
        public object? InstancedReference { get; set; }
    }

    /// <summary>
    /// Creates the include instances the parser records, over a
    /// <see cref="VerilogItemProject"/>'s own tree.
    ///
    /// <para>
    /// An <c>include</c> produces a wrapper around the included file's buffer:
    /// the parser records it so a later pass can re-parse that file with its
    /// parent. The wrapper is an item-tree node, so the parser asks the project
    /// for a factory instead of building one itself - the tree it registers
    /// into is the project's.
    /// </para>
    ///
    /// <para>
    /// This is a class rather than a contract for the same reason as
    /// <see cref="VerilogIncludeFile"/>: it is the only factory, and the
    /// contract around it only added a cast at the one call site.
    /// </para>
    /// </summary>
    public sealed class VerilogIncludeFileFactory
    {
        private readonly VerilogItemProject project;

        /// <summary>
        /// Resolves a source file for an include target: given the project-relative
        /// path, return the file that can parse it, or null when it is not loaded.
        /// </summary>
        /// <remarks>
        /// Supplied by the host because only it knows where its buffers live: the
        /// language server keeps them in its own table. The factory deliberately
        /// does not guess.
        /// </remarks>
        private readonly Func<string, Documents.IVerilogSourceFile?> resolveSourceFile;

        public VerilogIncludeFileFactory(
            VerilogItemProject project,
            Func<string, Documents.IVerilogSourceFile?> resolveSourceFile)
        {
            this.project = project ?? throw new ArgumentNullException(nameof(project));
            this.resolveSourceFile = resolveSourceFile
                ?? throw new ArgumentNullException(nameof(resolveSourceFile));
        }

        /// <summary>
        /// Creates the include instance for <paramref name="relativePath"/>, or
        /// null when the target cannot be resolved (the parser then reports
        /// "file not found" on the directive, which is the correct answer).
        /// </summary>
        public VerilogIncludeFile? Create(
            string relativePath,
            string name,
            Documents.IVerilogSourceFile parentFile,
            object? instancedReference,
            string id)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;

            Documents.IVerilogSourceFile? sourceFile = resolveSourceFile(relativePath);
            if (sourceFile == null) return null;

            VerilogIncludeFile include = new()
            {
                ID = id,
                Name = name,
                RelativePath = relativePath,
                Project = project,
                SourceFile = sourceFile,
                InstancedReference = instancedReference,
            };

            // Register in the tree so the host can show it and so a second pass
            // finds the same node (an include can appear twice in one file; the
            // id carries the call index).
            project.Items.AddOrUpdate(name, include);
            project.RegisterRelativePath(include);
            return include;
        }
    }
}
