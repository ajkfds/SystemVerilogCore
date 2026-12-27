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
        // The hierarchy builder's view of a node. `Children` is `Items`, so the
        // instance hierarchy and the item tree are one structure.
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

        // An instance knows the project its block was resolved in; a file node
        // never is a cross-project reference (it IS the project's own file).
        bool Tree.IVerilogTreeNode.IsCrossProject =>
            (this as VerilogInstanceItem)?.IsCrossProject ?? false;

        IReadOnlyList<Tree.IVerilogTreeNode> Tree.IVerilogTreeNode.Children =>
            Items.GetSnapShot();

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
        /// This item's own parse result, or null when it has not been parsed.
        ///
        /// <para>
        /// Virtual because a host may keep the result somewhere else: the
        /// language server's file holds it in the buffer it parses into, and
        /// answering from there keeps the tree and the buffer from disagreeing
        /// about what was parsed.
        /// </para>
        /// </summary>
        public virtual Parsing.IParsedDocument? ParsedResult { get; set; }

        /// <summary>True once the item has been removed from its parent.</summary>
        public virtual bool IsDeleted { get; private set; }

        /// <summary>
        /// Set when this item's parse result may be out of date, so a re-parse
        /// pass should visit it. Cleared once the pass has parsed it.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why the item carries it and not only the parse result.</b> A parse
        /// result describes one file; an ITEM is the thing a hierarchy walk
        /// visits. An instance whose source file was edited, and the file node
        /// itself, are two different items - and the walk needs to know which of
        /// them to revisit without re-parsing the whole design.
        /// </para>
        /// <para>
        /// <b>It starts true</b>: an item nobody has parsed yet is by definition
        /// out of date.
        /// </para>
        /// <para>
        /// <b>This flag is an optimisation, never a correctness requirement.</b>
        /// Setting it wrongly only costs a wasted parse; clearing it wrongly
        /// leaves a stale tree, so the propagation below errs towards setting it.
        /// The "Parse All Items" menu row ignores it entirely and re-parses
        /// everything, which is the escape hatch when the propagation missed
        /// something.
        /// </para>
        /// </remarks>
        public bool ReparseRequested { get; private set; } = true;

        /// <summary>Marks this item as needing a re-parse (see <see cref="ReparseRequested"/>).</summary>
        public void RequestReparse() => ReparseRequested = true;

        /// <summary>Clears <see cref="ReparseRequested"/> after this item was parsed.</summary>
        public void ClearReparseRequest() => ReparseRequested = false;

        /// <summary>
        /// The file this item is parsed from, or null when it is not a file.
        /// </summary>
        /// <remarks>
        /// <b>Held weakly and pointing UP the tree</b>, the opposite direction from
        /// <see cref="Parent"/>. A file is the thing whose text an edit changes, so
        /// it is where a re-parse request is born; the items below it are what a
        /// walk visits. Without this link the only way to propagate an edit to
        /// them is to walk the whole tree looking for the file, which is the cost
        /// the flag exists to avoid.
        ///
        /// It must be weak for the same reason <see cref="Parent"/> is: an item
        /// must not keep a file alive after the file has been closed and dropped.
        /// </remarks>
        private WeakReference<VerilogItem>? sourceItem;

        /// <summary>
        /// The file item this item is parsed from (this item itself for a file
        /// node), or null when it cannot be reached.
        /// </summary>
        public VerilogItem? SourceItem
        {
            get
            {
                if (this is VerilogItemFile) return this;
                if (sourceItem == null) return null;
                sourceItem.TryGetTarget(out VerilogItem? target);
                return target;
            }
            set => sourceItem = value == null ? null : new WeakReference<VerilogItem>(value);
        }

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
        /// Fills in this item's parse result if it is still missing, so its
        /// children can be listed.
        ///
        /// <para>
        /// <b>Why the item carries this.</b> An instance has to be parsed AS
        /// ITSELF (with the parameter overrides written at the instantiation)
        /// before its children exist: a <c>generate if</c> branch depends on the
        /// override, so the instantiated file's plain parse cannot answer it.
        /// Only the host knows how to run that parse (which buffer, which
        /// engine), so it installs this hook when it creates the item. The tree
        /// walkers (the updater, the hierarchy listing) then ask the ITEM to be
        /// ready instead of holding a second tree with that knowledge in it.
        /// </para>
        ///
        /// <para>
        /// Null means "already available, or not obtainable here": a file is
        /// parsed by its host before it is listed, and a leaf (a package, an
        /// include) never needs one.
        /// </para>
        /// </summary>
        public Action<VerilogItem>? ParseIfNeeded { get; set; }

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
    /// Replaces the editor's <c>Item.ItemList</c>. It used to implement
    /// <c>Projects.IVerilogItemList</c> so the parser could record an on-demand
    /// parsed instance without naming a host; the parser names this class now.
    /// </para>
    /// </summary>
    public class VerilogItemList : IEnumerable<VerilogItem>
    {
        // <b>Guarded, because the hierarchy walk is (or can be) concurrent.</b>
        // A plain Dictionary + List was not: AddOrUpdate is a three-step
        // operation (ContainsKey -> order.Add -> items[name] = item), so two
        // threads could corrupt `order` or throw "Collection was modified" from
        // GetSnapShot while another thread added a child.
        //
        // The lock is per LIST, not global: two files' children are independent,
        // and the walk touches many files. A ConcurrentDictionary alone would not
        // do, because `order` has to stay consistent with `items` (the tree's
        // display order is part of what the listing promises).
        private readonly object sync = new();
        private readonly Dictionary<string, VerilogItem> items = new(StringComparer.Ordinal);
        private readonly List<string> order = new();

        /// <summary>Adds or replaces the child under <paramref name="name"/>.</summary>
        public void AddOrUpdate(string name, VerilogItem item)
        {
            if (string.IsNullOrEmpty(name) || item == null) return;
            lock (sync)
            {
                if (!items.ContainsKey(name)) order.Add(name);
                items[name] = item;
            }
        }

        /// <summary>Removes the child under <paramref name="name"/>.</summary>
        public bool TryRemove(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            lock (sync)
            {
                if (!items.Remove(name)) return false;
                order.Remove(name);
                return true;
            }
        }

        /// <summary>The child under <paramref name="name"/>, or null.</summary>
        public bool TryGetValue(string name, out VerilogItem? item)
        {
            lock (sync)
            {
                if (items.TryGetValue(name, out VerilogItem? found))
                {
                    item = found;
                    return true;
                }
                item = null;
                return false;
            }
        }

        /// <summary>Number of children.</summary>
        public int Count
        {
            get { lock (sync) return items.Count; }
        }

        /// <summary>Every child, in insertion order.</summary>
        /// <remarks>
        /// A snapshot taken under the lock: the caller gets a stable list it can
        /// walk while another thread adds or removes a child. Without the lock
        /// this threw "Collection was modified" from the hierarchy walk.
        /// </remarks>
        public IReadOnlyList<VerilogItem> GetSnapShot()
        {
            lock (sync)
            {
                List<VerilogItem> result = new(order.Count);
                foreach (string name in order)
                {
                    if (items.TryGetValue(name, out VerilogItem? item) && item != null) result.Add(item);
                }
                return result;
            }
        }

        public IEnumerator<VerilogItem> GetEnumerator() => GetSnapShot().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
