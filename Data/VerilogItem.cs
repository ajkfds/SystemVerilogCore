using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// A node of the project's item tree: the structure the editor's
    /// NavigatePanel shows and the parser walks to resolve <c>include</c>s and
    /// instantiations.
    ///
    /// <para>
    /// <b>Why this exists.</b> The tree used to live only in the editor
    /// (<c>CodeEditor2.Data.Item</c>), so a host without the editor had no tree:
    /// the language server ended up keeping the editor's items anyway (to
    /// resolve <c>include</c>s and to run the editor's Updater), which made the
    /// parser depend on the editor assembly for a data structure that has
    /// nothing to do with a UI.
    /// </para>
    ///
    /// <para>
    /// This is the UI-free version of that type. It carries the same shape -
    /// a name, a project-relative path, an ordered dictionary of children, a
    /// parent link, a change notification - and nothing that needs a UI toolkit.
    /// The editor keeps its own <c>Data.Item</c> (it has more: dirty state,
    /// buffers, node mapping), so the two coexist for now; the editor will move
    /// onto this type later.
    /// </para>
    ///
    /// <para>
    /// <b>What is deliberately absent.</b> No dispatcher (a data change is
    /// announced, and the subscriber decides how to surface it), no document, no
    /// file-system probing. Those belong to the host that owns the buffer.
    /// </para>
    /// </summary>
    public class VerilogItem : IDisposable,
        // The parser's view of a tree item: its name, its relative path and its
        // children. Implementing it here is what lets the parser walk this tree
        // without naming the editor's Item.
        Projects.IVerilogItem,
        // The hierarchy builder's view of a node.
        //
        // `Children` is the INSTANCE hierarchy (TreeNodeChildren), not the item
        // tree (Items): the builder must not see include-resolution entries as
        // tree nodes. Declared explicitly so the two child lists cannot be
        // confused - mixing them put instance nodes into the path tree and broke
        // include resolution (measured: 22 tests).
        Tree.IVerilogTreeNode
    {
        private WeakReference<VerilogItem>? parent;

        // ---- Tree.IVerilogTreeNode ---------------------------------------

        Tree.VerilogTreeNodeKind Tree.IVerilogTreeNode.Kind => this switch
        {
            VerilogInstanceItem instance => instance.InstancedBuildingBlock
                is Verilog.BuildingBlocks.Interface
                    ? Tree.VerilogTreeNodeKind.InterfaceInstance
                    : Tree.VerilogTreeNodeKind.ModuleInstance,
            _ => Tree.VerilogTreeNodeKind.File,
        };

        string? Tree.IVerilogTreeNode.InstanceKey => (this as VerilogInstanceItem)?.InstanceKey;

        Parsing.IParsedDocument? Tree.IVerilogTreeNode.ParsedResult => ParsedResult;

        IReadOnlyList<Tree.IVerilogTreeNode> Tree.IVerilogTreeNode.Children => TreeNodeChildren;

        // ---- Projects.IVerilogItem ---------------------------------------
        // Additive only: the parser declares Name / RelativePath / Items, and
        // this type already has them under the same names, so the contract is
        // satisfied by the members below. `Items` is the child list (the parser
        // reads it as the read-only view, IVerilogItemList is the write side).

        Projects.IVerilogItemList? Projects.IVerilogItem.Items => Items;

        /// <summary>Unique id of this item (host-defined).</summary>
        public virtual string ID { get; init; } = string.Empty;

        /// <summary>Project-relative path, '/'-separated.</summary>
        public virtual string RelativePath { get; set; } = string.Empty;

        /// <summary>Display name.</summary>
        public virtual string Name { get; set; } = string.Empty;

        /// <summary>
        /// The project this item belongs to, or null when it is not attached yet.
        /// </summary>
        public virtual VerilogItemProject? Project { get; set; }

        /// <summary>
        /// This item's parent, or null for a root. Held weakly: a child must not
        /// keep a removed subtree alive.
        /// </summary>
        public virtual VerilogItem? Parent
        {
            get
            {
                if (parent == null) return null;
                parent.TryGetTarget(out VerilogItem? target);
                return target;
            }
            set => parent = value == null ? null : new WeakReference<VerilogItem>(value);
        }

        /// <summary>This item's children.</summary>
        public virtual VerilogItemList Items { get; } = new();

        /// <summary>
        /// The instance-tree children the builder produced for this item.
        ///
        /// <para>
        /// Separate from <see cref="Items"/> on purpose: <c>Items</c> is the item
        /// tree the parser resolves paths in (files and folders), while this is
        /// the instance hierarchy a host shows. Mixing them put instance nodes
        /// into the include-resolution tree and broke it.
        /// </para>
        /// </summary>
        public List<Tree.IVerilogTreeNode> TreeNodeChildren { get; } = new();

        /// <summary>
        /// This item's own parse result, or null when it has not been parsed.
        /// </summary>
        public Parsing.IParsedDocument? ParsedResult { get; set; }

        /// <summary>True once the item has been removed from its parent.</summary>
        public virtual bool IsDeleted { get; private set; }

        /// <summary>
        /// Raised when this item (or its children) changed in a way the host may
        /// want to show: a child was added or removed, a parse result landed.
        ///
        /// <para>
        /// The data layer only <b>announces</b> the change; <b>how</b> it reaches
        /// the user is the subscriber's job. The desktop editor marshals it onto
        /// its UI thread, the language server pushes
        /// <c>rtl/hierarchyInvalidated</c> to the client. That split is what keeps
        /// this type free of a dispatcher.
        /// </para>
        /// </summary>
        public event Action<VerilogItem>? PresentationChanged;

        /// <summary>Announces a change to the subscribers (see <see cref="PresentationChanged"/>).</summary>
        public void NotifyPresentationChanged() => PresentationChanged?.Invoke(this);

        /// <summary>
        /// Removes this item from its parent and announces the change.
        /// </summary>
        /// <remarks>
        /// No thread marshalling: this is a data change, and a host without a
        /// dispatcher would either deadlock or silently skip it.
        /// </remarks>
        public virtual void Remove()
        {
            if (Parent != null)
            {
                Parent.Items.TryRemove(Name);
                IsDeleted = true;
                Parent.NotifyPresentationChanged();
            }
        }

        /// <summary>
        /// The descendant at <paramref name="relativePath"/> ('/'-separated,
        /// relative to this item), or null.
        /// </summary>
        public virtual VerilogItem? GetItem(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return this;

            VerilogItem current = this;
            foreach (string segment in relativePath.Split(
                new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (segment == ".") continue;
                if (!current.Items.TryGetValue(segment, out VerilogItem? child) || child == null)
                {
                    return null;
                }
                current = child;
            }
            return current;
        }

        /// <summary>Every descendant matching <paramref name="match"/>, depth first.</summary>
        public virtual List<VerilogItem> FindItems(
            Func<VerilogItem, bool> match, Func<VerilogItem, bool> stop)
        {
            List<VerilogItem> result = new();
            foreach (VerilogItem child in Items)
            {
                if (stop(child)) continue;
                if (match(child)) result.Add(child);
                result.AddRange(child.FindItems(match, stop));
            }
            return result;
        }

        public virtual void Dispose()
        {
        }
    }

    /// <summary>
    /// The children of a <see cref="VerilogItem"/>: an ordered dictionary, so a
    /// walk is stable and a lookup by name is direct.
    ///
    /// <para>
    /// Replaces the editor's <c>Item.ItemList</c> for hosts that do not have it.
    /// The contract <see cref="Projects.IVerilogItemList"/> is implemented here so
    /// the parser can record an on-demand parsed instance without naming a host.
    /// </para>
    /// </summary>
    public class VerilogItemList : IEnumerable<VerilogItem>, Projects.IVerilogItemList
    {
        private readonly Dictionary<string, VerilogItem> items = new(StringComparer.Ordinal);
        private readonly List<string> order = new();

        /// <summary>Adds or replaces the child under <paramref name="name"/>.</summary>
        public void AddOrUpdate(string name, VerilogItem item)
        {
            if (string.IsNullOrEmpty(name) || item == null) return;
            if (!items.ContainsKey(name)) order.Add(name);
            items[name] = item;
        }

        /// <summary>Removes the child under <paramref name="name"/>.</summary>
        public bool TryRemove(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!items.Remove(name)) return false;
            order.Remove(name);
            return true;
        }

        /// <summary>The child under <paramref name="name"/>, or null.</summary>
        public bool TryGetValue(string name, out VerilogItem? item)
        {
            if (items.TryGetValue(name, out VerilogItem? found))
            {
                item = found;
                return true;
            }
            item = null;
            return false;
        }

        /// <summary>Number of children.</summary>
        public int Count => items.Count;

        /// <summary>Every child, in insertion order.</summary>
        public IReadOnlyList<VerilogItem> GetSnapShot()
        {
            List<VerilogItem> result = new(order.Count);
            foreach (string name in order)
            {
                if (items.TryGetValue(name, out VerilogItem? item) && item != null) result.Add(item);
            }
            return result;
        }

        public IEnumerator<VerilogItem> GetEnumerator() => GetSnapShot().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        // ---- Projects.IVerilogItemList -----------------------------------
        // The parser records an on-demand parsed instance here so the host's tree
        // shows it. Additive: the editor's own list keeps its richer surface.

        void Projects.IVerilogItemList.AddOrUpdate(string name, Projects.IVerilogItem item)
        {
            if (item is VerilogItem verilogItem) AddOrUpdate(name, verilogItem);
        }
    }
}
