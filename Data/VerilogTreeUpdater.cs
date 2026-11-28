using System;
using System.Collections.Generic;
using SystemVerilogCore.Tree;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// Rebuilds a <see cref="VerilogItem"/>'s children from its parse result.
    ///
    /// <para>
    /// <b>This is the information-gathering core.</b> Which children a file has,
    /// which instantiation becomes which node, when an existing node can be
    /// reused - all of that is a rule about the parse result, not about a UI, and
    /// it lives in <see cref="VerilogTreeBuilder"/>. This type is the one place
    /// that <b>applies</b> those rules to the project's item tree
    /// (<see cref="VerilogItemProject"/>), which is also UI-free.
    /// </para>
    ///
    /// <para>
    /// <b>Hosts do not build the tree.</b> They hold their own item tree, and when
    /// the tree changes they rebuild their own view:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item>the desktop editor subscribes from <c>NavigatePanelNode</c> and
    /// repaints on its UI thread,</item>
    /// <item>the language server subscribes from <c>LspHandler</c> and pushes
    /// <c>rtl/hierarchyInvalidated</c> so the client re-fetches.</item>
    /// </list>
    ///
    /// <para>
    /// <b>Why no dispatcher here.</b> A host with a UI thread has to marshal its
    /// own repaint; that is a host concern, so this method runs synchronously on
    /// the calling thread and only announces the change
    /// (<see cref="VerilogItem.NotifyPresentationChanged"/>). Callers that must
    /// not block marshal their own call.
    /// </para>
    ///
    /// <para>
    /// <b>Relationship to the editor's <c>VerilogCommon.Updater</c>.</b> That one
    /// applies the same rules to the editor's own item type
    /// (<c>CodeEditor2.Data.Item</c>), which this assembly cannot name. The two
    /// therefore run in parallel while both tree types exist: this one owns the
    /// UI-free tree, that one owns the editor's. They must stay behaviourally
    /// identical - both delegate the CONTENT to <see cref="VerilogTreeBuilder"/>,
    /// which is what keeps them from drifting.
    /// </para>
    /// </summary>
    public static class VerilogTreeUpdater
    {
        /// <summary>
        /// Rebuilds <paramref name="item"/>'s children from its parse result and
        /// announces the change.
        /// </summary>
        /// <param name="item">The item to refresh.</param>
        /// <param name="factory">
        /// Creates this host's nodes for the builder. A host that has no tree of
        /// its own passes its own factory; the language server uses one that wraps
        /// <see cref="VerilogItem"/> nodes.
        /// </param>
        /// <param name="buildingBlockName">
        /// For an instance, the building block it was parsed as; null for a file,
        /// which lists its own building blocks.
        /// </param>
        /// <returns>The children now registered, in display order.</returns>
        public static IReadOnlyList<IVerilogTreeNode> Update(
            VerilogItem item,
            IVerilogTreeNodeFactory factory,
            string? buildingBlockName = null)
        {
            if (item == null || factory == null) return Array.Empty<IVerilogTreeNode>();

            IReadOnlyList<IVerilogTreeNode> nodes = VerilogTreeBuilder.BuildChildren(
                AsTreeNode(item), factory, buildingBlockName);

            // Replace the child list atomically: the tree is read by other
            // threads (the parser, a hierarchy request), so it must never be
            // observed half-updated.
            List<string> stale = new();
            foreach (VerilogItem existing in item.Items.GetSnapShot()) stale.Add(existing.Name);

            HashSet<string> kept = new(StringComparer.Ordinal);
            foreach (IVerilogTreeNode node in nodes)
            {
                if (node is not VerilogItem child) continue;
                item.Items.AddOrUpdate(child.Name, child);
                kept.Add(child.Name);
                stale.Remove(child.Name);
            }

            // Drop the ones the parse result no longer contains.
            foreach (string name in stale)
            {
                if (kept.Contains(name)) continue;
                item.Items.TryRemove(name);
            }

            item.NotifyPresentationChanged();
            return nodes;
        }

        /// <summary>
        /// <paramref name="item"/> as the builder's node.
        ///
        /// <para>
        /// A <see cref="VerilogItem"/> is not an <see cref="IVerilogTreeNode"/> (it
        /// carries the item tree, not the instance hierarchy), so the root is
        /// wrapped. The wrapper is what lets the builder ask the same questions it
        /// asks a host's node.
        /// </para>
        /// </summary>
        private static IVerilogTreeNode AsTreeNode(VerilogItem item)
            => item as IVerilogTreeNode ?? new ItemNode(item);

        /// <summary>
        /// The builder's view of a <see cref="VerilogItem"/>: its kind, its
        /// instance key and its parse result, read from the item.
        /// </summary>
        private sealed class ItemNode : IVerilogTreeNode
        {
            private readonly VerilogItem item;

            public ItemNode(VerilogItem item) => this.item = item;

            public VerilogTreeNodeKind Kind => item is VerilogInstanceItem instance
                ? (instance.InstancedBuildingBlock is Verilog.BuildingBlocks.Interface
                    ? VerilogTreeNodeKind.InterfaceInstance
                    : VerilogTreeNodeKind.ModuleInstance)
                : VerilogTreeNodeKind.File;

            public string Name => item.Name;

            public string RelativePath => item.RelativePath;

            public string? InstanceKey => (item as VerilogInstanceItem)?.InstanceKey;

            public Parsing.IParsedDocument? ParsedResult => item switch
            {
                VerilogInstanceItem instance => instance.ParsedResult,
                VerilogItemFile file => file.ParsedResult,
                _ => null,
            };

            public IReadOnlyList<IVerilogTreeNode> Children => item.TreeNodeChildren;
        }
    }
}
