using System;
using System.Collections.Generic;
using SystemVerilogCore.Parsing;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// An <c>include</c>d header, as the parser's include contract.
    ///
    /// <para>
    /// The UI-free counterpart of the editor's <c>VerilogHeaderInstance</c>. The
    /// parser records one per <c>include</c> so a later pass can re-parse the
    /// included file together with its parent; the editor's version is also an
    /// item-tree node, but none of that is used while parsing.
    /// </para>
    ///
    /// <para>
    /// It is an item-tree node too (<see cref="VerilogItem"/>), so the host's
    /// tree can show it without a second representation.
    /// </para>
    /// </summary>
    public sealed class VerilogIncludeFile : VerilogItem, Documents.IVerilogIncludeFile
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

        // ---- Documents.IVerilogIncludeFile -------------------------------

        string Documents.IVerilogIncludeFile.IncludeId => ID;

        IParsedDocument? Documents.IVerilogIncludeFile.IncludeParsedDocument => ParsedDocument;

        Documents.IVerilogSourceFile? Documents.IVerilogIncludeFile.SourceFile => SourceFile;

        object? Documents.IVerilogIncludeFile.InstancedReference => InstancedReference;

        void Documents.IVerilogIncludeFile.CloseInclude()
        {
        }
    }

    /// <summary>
    /// Creates the include instances the parser records, over a
    /// <see cref="VerilogItemProject"/>'s own tree.
    ///
    /// <para>
    /// <b>Why this is a host concern.</b> An <c>include</c> produces a wrapper
    /// around the included file's buffer: the parser records it so a later pass
    /// can re-parse that file with its parent. The wrapper is an item-tree node
    /// (the editor's <c>VerilogHeaderInstance</c> is a NavigatePanel entry), which
    /// is why the parser asks the host for one instead of naming the type. This
    /// implementation resolves the target through the project's tree, so a host
    /// without the editor can still resolve includes.
    /// </para>
    /// </summary>
    public sealed class VerilogIncludeFileFactory : Documents.IVerilogIncludeFileFactory
    {
        private readonly VerilogItemProject project;

        /// <summary>
        /// Resolves a source file for an include target: given the project-relative
        /// path, return the file that can parse it, or null when it is not loaded.
        /// </summary>
        /// <remarks>
        /// Supplied by the host because only it knows where its buffers live: the
        /// language server keeps them in its own table, the editor in its item
        /// tree. The factory deliberately does not guess.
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
        public Documents.IVerilogIncludeFile? Create(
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
