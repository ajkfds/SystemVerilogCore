using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// A server-described UI, built as a tree of <see cref="UiItem"/>s and
    /// rendered onto the wire as <see cref="UiNode"/>s.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What this is for.</b> A form used to be written as a method that
    /// hand-built a node tree, plus a <c>Handle(UiEvent)</c> that recovered the
    /// meaning of a click from an id string (<c>"accept:3"</c> → split on
    /// <c>':'</c> → <c>int.TryParse</c> → call a method). Both halves describe the
    /// same structure, so every state change meant writing the shape again and
    /// keeping the two in step.
    /// </para>
    /// <para>
    /// With this type the structure is the state: add items to
    /// <see cref="Contents"/>, give them <see cref="UiItem.Clicked"/> /
    /// <see cref="UiItem.KeyPressed"/> handlers, and change their properties to
    /// change what the user sees. <see cref="Render"/> is the only place that
    /// knows about <see cref="UiNode"/>, and <see cref="Handle"/> is the only place
    /// that routes an event.
    /// </para>
    /// <para>
    /// <b>It is an <see cref="IUiController"/>.</b> That is what keeps this a
    /// refactor of the server and not a change to the protocol: <c>rtl/ui/open</c>
    /// and <c>rtl/ui/event</c> are untouched, and so is every host.
    /// </para>
    /// <para>
    /// <b>Nothing here decides anything.</b> Which rows a tool has, what "accept"
    /// means, how a value is applied - all of that stays in the tool's own class.
    /// This type only knows about items, focus and events.
    /// </para>
    /// </remarks>
    public sealed class UiForm : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        /// <remarks>
        /// The client sends every handled key with this node id, so the form can
        /// recognise "this is a key, route it" without the client knowing which
        /// item has the focus.
        /// </remarks>
        public const string RootNodeId = "root";

        /// <summary>
        /// Counter behind the generated ids. Static so two forms never mint the
        /// same id - an event that arrives for a superseded panel then cannot hit
        /// an item of the new one.
        /// </summary>
        private static int nextItemKey;

        /// <summary>Heading (the module + instance, or whatever the form is about).</summary>
        public string Title { get; set; } = "";

        /// <summary>One line of instructions under the heading.</summary>
        public string? Subtitle { get; set; }

        /// <summary>
        /// The form's content, in visual order. This is the UI.
        /// </summary>
        public List<UiItem> Contents { get; } = new();

        /// <summary>
        /// The item that has the keyboard focus, or null for none.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Set by the form's own handlers (a click focuses what was clicked, an
        /// arrow key moves to the next focusable item). A key goes to the focused
        /// item first, then outwards through its ancestors, then to
        /// <see cref="KeyDown"/> - so a row can consume ArrowDown and a form can
        /// still see Enter.
        /// </para>
        /// <para>
        /// This is what replaced the "selection index" the selection form used to
        /// keep privately: it is the same idea, but the framework routes the keys
        /// so a new form gets it for free.
        /// </para>
        /// </remarks>
        public UiItem? Focused { get; set; }

        /// <summary>
        /// Raised for a key no item consumed, after the bubble reached the top.
        /// </summary>
        public Action<UiKeyEvent>? KeyDown { get; set; }

        /// <summary>Raised when the client reports the panel was closed.</summary>
        public Action? Closed { get; set; }

        /// <summary>True once <see cref="Close"/> was called (or the client closed).</summary>
        public bool IsClosed { get; private set; }

        /// <summary>
        /// Adds an item to <see cref="Contents"/> and returns it, so a form can be
        /// written as a chain.
        /// </summary>
        public T Add<T>(T item) where T : UiItem
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            Contents.Add(item);
            return item;
        }

        /// <summary>
        /// The focusable items, depth first, in the order they are drawn.
        /// </summary>
        /// <remarks>
        /// The order IS the navigation order: ArrowDown goes to the next one, so a
        /// form never has to declare an order separately from its layout.
        /// </remarks>
        public List<UiItem> Focusables()
        {
            List<UiItem> result = new();
            CollectFocusables(Contents, result);
            return result;
        }

        private static void CollectFocusables(IEnumerable<UiItem> items, List<UiItem> result)
        {
            foreach (UiItem item in items)
            {
                if (!item.Visible) continue;
                if (item.Focusable) result.Add(item);
                if (item is UiPanel panel) CollectFocusables(panel.Items, result);
            }
        }

        /// <summary>
        /// Moves the focus by <paramref name="delta"/> focusable items, clamped at
        /// both ends.
        /// </summary>
        /// <remarks>
        /// Clamped rather than wrapped: the desktop forms clamp, and wrapping makes
        /// "hold ArrowDown to get to the bottom" overshoot into the first row.
        /// </remarks>
        public void MoveFocus(int delta)
        {
            List<UiItem> focusables = Focusables();
            if (focusables.Count == 0) return;

            int current = Focused == null ? -1 : focusables.IndexOf(Focused);
            int next = current < 0
                ? (delta > 0 ? 0 : focusables.Count - 1)
                : current + delta;

            if (next < 0) next = 0;
            if (next >= focusables.Count) next = focusables.Count - 1;
            Focused = focusables[next];
        }

        /// <summary>Marks the form closed; the next <see cref="Handle"/> reports it.</summary>
        public void Close()
        {
            IsClosed = true;
            Closed?.Invoke();
        }

        /// <summary>
        /// Projects the form onto the node tree the client renders.
        /// </summary>
        /// <remarks>
        /// The whole tree every time. The wire carries the whole tree anyway
        /// (<c>rtl/ui/event</c> answers with one), so diffing here would be an
        /// optimisation with no effect on what is sent - and a form is small.
        /// </remarks>
        public UiNode Build()
        {
            UiStack root = new() { Id = RootNodeId, Gap = 8 };

            if (!string.IsNullOrEmpty(Title))
            {
                root.Children.Add(new UiText
                {
                    Id = "title",
                    Text = Title,
                    Kind = UiTextKind.Monospace,
                });
            }

            if (!string.IsNullOrEmpty(Subtitle))
            {
                root.Children.Add(new UiText
                {
                    Id = "sub",
                    Text = Subtitle!,
                    Kind = UiTextKind.Muted,
                });
            }

            foreach (UiItem item in Contents)
            {
                UiNode? node = RenderItem(item);
                if (node != null) root.Children.Add(node);
            }
            return root;
        }

        /// <summary>
        /// One item as a node, or null when it is not visible.
        /// </summary>
        /// <remarks>
        /// Shared with <see cref="UiPanel"/> so a panel's children are rendered by
        /// exactly the same rules as the form's - including the id assignment, which
        /// must not happen twice for the same item.
        /// </remarks>
        internal static UiNode? RenderItem(UiItem item)
        {
            if (item == null || !item.Visible) return null;
            return item.Render(ResolveId(item));
        }

        /// <summary>
        /// The id to stamp on <paramref name="item"/>: the one the author gave it,
        /// or a generated one that stays with the item.
        /// </summary>
        /// <remarks>
        /// Generated ids are assigned once, on first render, and then kept on the
        /// item: a form re-renders on every event, so an id that changed per render
        /// would make an in-flight click address a different item.
        /// </remarks>
        private static string ResolveId(UiItem item)
        {
            if (!item.NeedsGeneratedId) return item.Id!;

            return item.GeneratedId ??= "n" + (++nextItemKey).ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Routes one interaction.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Never throws: an unexpected event, or a handler that throws, leaves the
        /// form as it was and re-renders. A server-described form must not be able
        /// to take the language server down.
        /// </para>
        /// <para>
        /// A key goes to the focused item, then outwards through its ancestors,
        /// then to <see cref="KeyDown"/> - stopping wherever a handler sets
        /// <see cref="UiKeyEvent.Handled"/>.
        /// </para>
        /// </remarks>
        public UiActionResult Handle(UiEvent uiEvent)
        {
            if (uiEvent == null) return UiActionResult.WithTree(Build());

            try
            {
                switch (uiEvent.Kind)
                {
                    case "close":
                        Close();
                        return UiActionResult.Close(Build());

                    case "key":
                        DispatchKey(uiEvent);
                        break;

                    case "input":
                        DispatchInput(uiEvent);
                        break;

                    case "click":
                    case "context":
                        DispatchClick(uiEvent);
                        break;
                }
            }
            catch (Exception)
            {
                // Contained on purpose; see the remarks.
            }

            return IsClosed
                ? UiActionResult.Close(Build())
                : UiActionResult.WithTree(Build());
        }

        private void DispatchClick(UiEvent uiEvent)
        {
            UiItem? item = Find(uiEvent.NodeId);
            if (item == null) return;

            // A click focuses what it hits (when it can hold the focus), so a
            // keyboard follow-up acts on the row the user just used.
            if (item.Focusable) Focused = item;

            item.Clicked?.Invoke(uiEvent);
        }

        /// <summary>
        /// Routes a value change to the field that owns it.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Typing is not clicking.</b> A field reports every edit as
        /// <c>kind: "input"</c>; sending it through <see cref="DispatchClick"/>
        /// would run the item's <see cref="UiItem.Clicked"/> handler, which means
        /// "the user activated this row". Keeping the two apart is what lets a
        /// form re-validate on each keystroke without every row having to inspect
        /// <see cref="UiEvent.Kind"/>.
        /// </para>
        /// <para>
        /// A field that is not focusable still accepts input (the host put the
        /// caret in it), so the focus is set when it can be.
        /// </para>
        /// </remarks>
        private void DispatchInput(UiEvent uiEvent)
        {
            UiItem? item = Find(uiEvent.NodeId);
            if (item == null) return;

            if (item.Focusable) Focused = item;

            if (item is UiInputItem input)
            {
                input.ApplyInput(uiEvent);
                return;
            }

            // An "input" aimed at something that is not a field: treat it as the
            // free-form payload the older rows used it for (the message view's
            // scope switch), so nothing that already worked stops working.
            item.Clicked?.Invoke(uiEvent);
        }

        private void DispatchKey(UiEvent uiEvent)
        {
            UiKeyEvent key = new()
            {
                Key = uiEvent.Key ?? "",
                Source = uiEvent,
            };

            // Focused item, then its ancestors: a row handler can consume the key
            // so the form's own handler does not also act on it.
            for (UiItem? item = Focused; item != null && !key.Handled; item = ParentOf(item))
            {
                item.KeyPressed?.Invoke(key);
            }

            if (!key.Handled) KeyDown?.Invoke(key);
        }

        /// <summary>
        /// The item whose ancestor chain contains <paramref name="child"/>, or null.
        /// </summary>
        private UiItem? ParentOf(UiItem child)
        {
            if (child == null) return null;
            return ParentIn(Contents, child);
        }

        private static UiItem? ParentIn(IEnumerable<UiItem> items, UiItem child)
        {
            foreach (UiItem item in items)
            {
                if (item is not UiPanel panel) continue;
                foreach (UiItem candidate in panel.Items)
                {
                    if (ReferenceEquals(candidate, child)) return item;
                    UiItem? deeper = ParentIn(panel.Items, child);
                    if (deeper != null) return deeper;
                }
            }
            return null;
        }

        /// <summary>
        /// The visible item with <paramref name="id"/>, or null.
        /// </summary>
        /// <remarks>
        /// Matched against the id that was RENDERED, so an item the author named and
        /// an item the form generated are both reachable from the same event.
        /// </remarks>
        public UiItem? Find(string? id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return FindIn(Contents, id);
        }

        private static UiItem? FindIn(IEnumerable<UiItem> items, string id)
        {
            foreach (UiItem item in items)
            {
                if (!item.Visible) continue;
                if (string.Equals(item.Id ?? item.GeneratedId, id, StringComparison.Ordinal))
                {
                    return item;
                }
                if (item is UiPanel panel)
                {
                    UiItem? found = FindIn(panel.Items, id);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }
}
