using System;
using System.Collections.Generic;
using System.IO;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Tree;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.Expressions;
using SystemVerilogCore.Verilog.Items;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// Builds the nodes of a project's item tree for
    /// <see cref="VerilogTreeBuilder"/>.
    ///
    /// <para>
    /// <b>A node IS an item.</b> The builder decides which children a file has;
    /// this factory says what a node is, and the answer is a
    /// <see cref="VerilogItem"/>: a <see cref="VerilogInstanceItem"/> for an
    /// instantiation, a <see cref="VerilogIncludeFile"/> for an include, a plain
    /// <see cref="VerilogItem"/> for an imported package. There is no separate
    /// node type, so the instance hierarchy and the item tree are one structure -
    /// exactly how the editor keeps file / folder / include AND instance children
    /// in a single <c>Item.Items</c>.
    /// </para>
    ///
    /// <para>
    /// <b>Why a factory at all.</b> The builder must not decide how a node is
    /// created (a host may want its own item type, and the editor's items carry
    /// buffers and item-tree bookkeeping). Keeping creation behind this contract
    /// is what lets both hosts walk one rule set.
    /// </para>
    /// </summary>
    public sealed class VerilogItemFactory : IVerilogTreeNodeFactory
    {
        private readonly VerilogItemProject project;

        /// <summary>
        /// Installed on every instance node the factory creates, so a walker can
        /// ask the node to parse itself before listing its children.
        ///
        /// <para>
        /// The host supplies this because only it knows how to run the parse
        /// (which buffer, which engine). Keeping it here - rather than in a
        /// second tree type - is what lets the host hold no tree of its own: the
        /// node it hands out already knows how to become expandable.
        /// </para>
        /// </summary>
        private readonly Action<VerilogItem>? parseIfNeeded;

        /// <summary>
        /// Called when a node this factory created announces a presentation
        /// change, so the host can surface it (the language server pushes
        /// <c>rtl/hierarchyInvalidated</c>; the desktop editor repaints).
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>This is the subscription the language server was missing.</b>
        /// <see cref="VerilogItem.PresentationChanged"/> is an event ON THE ITEM,
        /// and <see cref="VerilogTreeUpdater"/> documents that "the language
        /// server subscribes from LspHandler" - but nothing ever did, so every
        /// <see cref="VerilogItem.NotifyPresentationChanged"/> fired into an
        /// empty subscriber list. A background parse therefore filled in a level
        /// and told nobody: the client never re-asked, and a clicked instance
        /// stayed unexpanded in the tree.
        /// </para>
        /// <para>
        /// Hooking it HERE, in the factory, is what makes it impossible to miss
        /// a node: every item the builder creates goes through
        /// <see cref="Adopt"/>, so a new node type cannot silently opt out.
        /// </para>
        /// </remarks>
        private readonly Action<VerilogItem>? presentationChanged;

        public VerilogItemFactory(VerilogItemProject project)
            : this(project, null)
        {
        }

        /// <param name="project">The project whose tree the nodes belong to.</param>
        /// <param name="parseIfNeeded">
        /// Called with an instance node before its children are listed, so the
        /// host can parse that instance (with its parameter overrides) and fill
        /// in <see cref="VerilogItem.ParsedResult"/>. Null when instances are
        /// already parsed.
        /// </param>
        public VerilogItemFactory(VerilogItemProject project, Action<VerilogItem>? parseIfNeeded)
            : this(project, parseIfNeeded, null)
        {
        }

        /// <param name="presentationChanged">
        /// Called whenever a node this factory created announces a presentation
        /// change. The host uses it to push the change to its view; null when the
        /// caller does not need it (tests, a one-shot walk).
        /// </param>
        public VerilogItemFactory(
            VerilogItemProject project,
            Action<VerilogItem>? parseIfNeeded,
            Action<VerilogItem>? presentationChanged)
        {
            this.project = project ?? throw new ArgumentNullException(nameof(project));
            this.parseIfNeeded = parseIfNeeded;
            this.presentationChanged = presentationChanged;
        }

        /// <summary>
        /// The existing child under <paramref name="key"/>, or null. Reusing it
        /// keeps its parse result and expansion state; the builder only reuses it
        /// when the instance key matches, so a different parameter override
        /// produces a new node.
        /// </summary>
        public IVerilogTreeNode? FindChild(IVerilogTreeNode parent, string key)
        {
            if (parent is not VerilogItem item) return null;
            return item.Items.TryGetValue(key, out VerilogItem? found) ? found : null;
        }

        public IVerilogTreeNode? CreateModuleInstance(
            IVerilogTreeNode parent, ModuleInstantiation instantiation)
            => CreateInstance(parent, instantiation);

        public IReadOnlyList<IVerilogTreeNode>? CreateModuleInstanceArray(
            IVerilogTreeNode parent, ModuleInstantiation instantiation)
        {
            int count = instantiation.InstanceCount;
            if (count <= 0) return null;

            List<IVerilogTreeNode> nodes = new();
            for (int i = 0; i < count; i++)
            {
                IVerilogTreeNode? node = CreateInstance(
                    parent, instantiation, instantiation.Name + "[" + i + "]");
                if (node != null) nodes.Add(node);
            }
            return nodes.Count == 0 ? null : nodes;
        }

        public IVerilogTreeNode? CreateInterfaceInstance(
            IVerilogTreeNode parent, InterfaceInstance instantiation)
            => CreateInstance(parent, instantiation);

        /// <summary>
        /// The node for a building block a multi-block file lists directly,
        /// modelled as an instance of the block itself (the editor does the same)
        /// so the block's own instantiations nest under it.
        /// </summary>
        public IVerilogTreeNode? CreateBuildingBlockNode(
            IVerilogTreeNode parent, BuildingBlock block)
        {
            if (block == null || string.IsNullOrEmpty(block.Name)) return null;

            return Adopt(parent, new VerilogInstanceItem
            {
                ID = block.Name,
                Name = block.Name,
                RelativePath = block.File?.FileRelativePath ?? string.Empty,
                Project = project,
                InstancedBuildingBlockName = block.Name,
                InstancedBuildingBlock = block,
                // The block's own file parse is what lists this block's
                // instantiations, so no on-demand parse is needed here.
                ParsedResult = block.File?.VerilogParsedResult,
            });
        }

        public IVerilogTreeNode? CreateImportedPackage(
            IVerilogTreeNode parent, string packageName)
        {
            if (string.IsNullOrEmpty(packageName)) return null;

            string relativePath = ResolveRelativePath(packageName);
            return Adopt(parent, new VerilogItem
            {
                ID = packageName,
                Name = packageName,
                RelativePath = relativePath,
                Project = project,
                ParsedResult = project.FindByRelativePath(relativePath)?.ParsedResult,
            });
        }

        public IVerilogTreeNode? CreateHeader(
            IVerilogTreeNode parent, VerilogIncludeFile include)
        {
            if (include == null) return null;

            string relativePath = include.SourceFile?.FileRelativePath ?? include.ID;
            return Adopt(parent, new VerilogIncludeFile
            {
                ID = include.ID,
                Name = Path.GetFileName(relativePath),
                RelativePath = relativePath,
                Project = project,
                SourceFile = include.SourceFile,
                ParsedDocument = include.ParsedDocument,
                InstancedReference = include.InstancedReference,
                // The include carries its own parse result, which is what the
                // tree node's ParsedResult answers with.
                ParsedResult = include.ParsedDocument,
            });
        }

        /// <summary>
        /// The instance node for <paramref name="instantiation"/>, or null when
        /// the instantiated block does not resolve (the editor skips those too, so
        /// the tree never shows a node that would expand to nothing).
        /// </summary>
        private IVerilogTreeNode? CreateInstance(
            IVerilogTreeNode parent,
            IBuildingBlockInstantiation instantiation,
            string? nameOverride = null)
        {
            string name = nameOverride
                ?? (string.IsNullOrEmpty(instantiation.Name)
                    ? instantiation.SourceName
                    : instantiation.Name);

            BuildingBlock? instanced = TryResolve(instantiation);

            // An instance whose block does not resolve is not shown: the editor
            // skips it too, so a node would otherwise advertise an expansion
            // that produces nothing.
            if (instanced == null) return null;

            string? instanceKey = InstanceKey(instantiation, instanced);

            // Reuse the existing node when its instance key matches (a different
            // parameter override is a different instance).
            if (parent is VerilogItem parentItem
                && parentItem.Items.TryGetValue(name, out VerilogItem? existing)
                && existing is VerilogInstanceItem existingInstance
                && existingInstance.InstanceKey == instanceKey)
            {
                return existing;
            }

            return Adopt(parent, new VerilogInstanceItem
            {
                ID = name,
                Name = name,
                RelativePath = instanced?.File?.FileRelativePath ?? string.Empty,
                Project = project,
                InstantiatingItem = instantiation,
                InstancedBuildingBlockName = instantiation.SourceName,
                InstancedBuildingBlock = instanced,
                // Parsed on expansion, like the editor: parsing every instance up
                // front would parse the whole design eagerly.
                ParsedResult = null,
            });
        }

        /// <summary>
        /// Makes <paramref name="node"/> a child of <paramref name="parent"/> and
        /// teaches it how to become expandable.
        ///
        /// <para>
        /// The node is registered in the parent's <see cref="VerilogItem.Items"/>
        /// straight away, so the tree the caller walks IS the project's tree - the
        /// hierarchy listing, the click path and the simulation setup then read
        /// one structure instead of three views of it. Registering here (rather
        /// than only in <see cref="VerilogTreeUpdater"/>) keeps the builder's own
        /// reuse lookup (<see cref="FindChild"/>, which reads
        /// <c>parent.Items</c>) working on the very first pass.
        /// </para>
        /// </summary>
        private VerilogItem Adopt(IVerilogTreeNode parent, VerilogItem node)
        {
            if (parseIfNeeded != null) node.ParseIfNeeded = parseIfNeeded;

            // Every node the builder creates passes through here, so this is the
            // one place that cannot miss one (see presentationChanged).
            if (presentationChanged != null)
            {
                node.PresentationChanged += presentationChanged;
            }

            if (parent is VerilogItem parentItem)
            {
                node.Parent = parentItem;
                // Point the node UP to the file it is parsed from, so an edit to
                // that file can reach this node and mark it for re-parse (see
                // VerilogItem.SourceItem). Inherited from the parent when the
                // parent is itself an instance: the file of a nested instance is
                // still the file the chain started in.
                node.SourceItem = parentItem.SourceItem ?? parentItem;
                parentItem.Items.AddOrUpdate(node.Name, node);
            }
            return node;
        }

        /// <summary>
        /// The instantiated block, or null. An unresolved cross-project instance
        /// can throw while resolving; the tree must not fail over one node.
        /// </summary>
        private static BuildingBlock? TryResolve(IBuildingBlockInstantiation instantiation)
        {
            try
            {
                return instantiation.GetInstancedBuildingBlock();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The parse-cache key of an instance (module name + parameter overrides),
        /// used to tell two instances of the same module apart.
        /// </summary>
        private static string? InstanceKey(
            IBuildingBlockInstantiation instantiation, BuildingBlock? instanced)
        {
            if (instanced?.File is not { } file) return null;
            return ParsedDocument.KeyGenerator(
                file, instantiation.SourceName,
                (Dictionary<string, Expression>?)instantiation.ParameterOverrides);
        }

        /// <summary>
        /// The project-relative path of the file that declares
        /// <paramref name="name"/>, or an empty string when it is not loaded.
        /// </summary>
        private string ResolveRelativePath(string name)
        {
            foreach (VerilogItem child in project.Items)
            {
                string? found = FindByName(child, name);
                if (found != null) return found;
            }
            return string.Empty;
        }

        private static string? FindByName(VerilogItem item, string name)
        {
            if (item is VerilogItemFile)
            {
                string fileName = Path.GetFileName(item.RelativePath);
                if (string.Equals(fileName, name, StringComparison.OrdinalIgnoreCase))
                {
                    return item.RelativePath;
                }
                if (string.Equals(
                        Path.GetFileNameWithoutExtension(fileName), name,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return item.RelativePath;
                }
            }

            foreach (VerilogItem child in item.Items)
            {
                string? found = FindByName(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
