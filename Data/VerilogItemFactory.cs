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

        public VerilogItemFactory(VerilogItemProject project)
        {
            this.project = project ?? throw new ArgumentNullException(nameof(project));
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

            return new VerilogInstanceItem
            {
                ID = block.Name,
                Name = block.Name,
                RelativePath = block.File?.FileRelativePath ?? string.Empty,
                Project = project,
                InstancedBuildingBlockName = block.Name,
                InstancedBuildingBlock = block,
                ParsedResult = block.File?.VerilogParsedResult,
            };
        }

        public IVerilogTreeNode? CreateImportedPackage(
            IVerilogTreeNode parent, string packageName)
        {
            if (string.IsNullOrEmpty(packageName)) return null;

            string relativePath = ResolveRelativePath(packageName);
            return new VerilogItem
            {
                ID = packageName,
                Name = packageName,
                RelativePath = relativePath,
                Project = project,
                ParsedResult = project.FindByRelativePath(relativePath)?.ParsedResult,
            };
        }

        public IVerilogTreeNode? CreateHeader(
            IVerilogTreeNode parent, IVerilogIncludeFile include)
        {
            if (include == null) return null;

            string relativePath = include.SourceFile?.FileRelativePath ?? include.IncludeId;
            return new VerilogIncludeFile
            {
                ID = include.IncludeId,
                Name = Path.GetFileName(relativePath),
                RelativePath = relativePath,
                Project = project,
                SourceFile = include.SourceFile,
                ParsedDocument = include.IncludeParsedDocument,
                InstancedReference = include.InstancedReference,
            };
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

            return new VerilogInstanceItem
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
            };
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
