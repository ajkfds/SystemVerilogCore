using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// One element of a <see cref="UiForm"/>: the mutable, event-carrying thing a
    /// C# author builds, as opposed to <see cref="UiNode"/>, which is the
    /// immutable tree the client renders.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why two layers.</b> <see cref="UiNode"/> is the wire contract: it is
    /// serialised, it is what <c>uiRenderer.js</c> paints, and every property on
    /// it is <c>init</c>-only on purpose (a tree that changes under the serialiser
    /// is a bug). That makes it a poor thing to HOLD state in - a form that
    /// rebuilds its nodes by hand ends up with the same shape written twice, once
    /// per state.
    /// </para>
    /// <para>
    /// So a form is built from these items instead. They are ordinary mutable
    /// objects with event handlers; <see cref="UiForm.Render"/> projects them onto
    /// <see cref="UiNode"/> when the tree is needed. The client is unchanged: the
    /// items only ever emit the four node types that already exist, so this is a
    /// construction API and not a new vocabulary.
    /// </para>
    /// <para>
    /// <b>No new node type may be added here.</b> A widget that cannot be
    /// expressed as a stack / text / button / divider is a change on both sides of
    /// the wire, which is exactly what this layer exists to avoid.
    /// </para>
    /// <para>
    /// <b>Threading.</b> Items are plain mutable state with no locking: the LSP
    /// message loop handles <c>rtl/ui/*</c> serially, so a form is only ever
    /// touched from one thread. A host that marshals UI work onto another thread
    /// owns that synchronisation itself - the data layer must not take a
    /// dispatcher (see the architecture note).
    /// </para>
    /// </remarks>
    public abstract class UiItem
    {
        /// <summary>
        /// Stable identity of this item, or null to let the form assign one.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Set it when the id has to MEAN something: a test that looks a row up by
        /// name, or a client that keys something off it. Left null, the form
        /// assigns a generated id that stays with the item for its whole lifetime,
        /// so inserting or removing a sibling never re-points it.
        /// </para>
        /// <para>
        /// The value is what travels as <see cref="UiNode.Id"/> and comes back as
        /// <see cref="UiEvent.NodeId"/>, so it must be unique within one form.
        /// </para>
        /// </remarks>
        public string? Id { get; set; }

        /// <summary>
        /// False removes this item (and its children) from the rendered tree.
        /// </summary>
        /// <remarks>
        /// A separate flag rather than "add it or do not": a form usually knows the
        /// item should be there and only later learns whether it applies, and
        /// adding / removing it by hand is what makes a rebuild error-prone.
        /// </remarks>
        public bool Visible { get; set; } = true;

        /// <summary>Semantic emphasis; null means none.</summary>
        public UiStyle? Style { get; set; }

        /// <summary>Semantic row state; null for items that are not rows.</summary>
        public UiState? State { get; set; }

        /// <summary>Hover text.</summary>
        public string? Tooltip { get; set; }

        /// <summary>
        /// Raised when this item is clicked. Null makes the item inert.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The event is the whole point of this layer: the handler is ordinary C#
        /// closed over the data it needs, so the form never encodes a command into
        /// an id string and parses it back out.
        /// </para>
        /// <para>
        /// It receives the <see cref="UiEvent"/> that caused it, because some
        /// handlers need the payload the client sent (<c>value</c> for a scope
        /// switch, say) and re-deriving it from the id would be the same string
        /// surgery this replaces.
        /// </para>
        /// </remarks>
        public Action<UiEvent>? Clicked { get; set; }

        /// <summary>
        /// True when this item can take the keyboard focus.
        /// </summary>
        /// <remarks>
        /// Only focusable items receive <see cref="UiKeyEvent"/>; everything else
        /// is skipped, so a form's arrow keys are not swallowed by its labels.
        /// </remarks>
        public bool Focusable { get; set; }

        /// <summary>Raised for a key press while this item has the focus.</summary>
        public Action<UiKeyEvent>? KeyPressed { get; set; }

        /// <summary>
        /// The id <see cref="UiForm"/> assigned this item, or null before it was
        /// rendered.
        /// </summary>
        /// <remarks>
        /// Held on the ITEM, not in a map on the form, so the id survives the item
        /// being moved between panels: an event that is already in flight still
        /// addresses the same thing. It is only used when the author left
        /// <see cref="Id"/> empty.
        /// </remarks>
        internal string? GeneratedId { get; set; }

        /// <summary>
        /// True when <see cref="Id"/> has to be generated rather than read from
        /// the item, i.e. the author did not name it.
        /// </summary>
        internal bool NeedsGeneratedId => string.IsNullOrEmpty(Id);

        /// <summary>
        /// This item as the node the client renders, or null when it is not
        /// visible.
        /// </summary>
        /// <param name="id">The id to stamp on the node.</param>
        internal abstract UiNode? Render(string id);
    }

    /// <summary>
    /// A run of text.
    /// </summary>
    /// <remarks>
    /// The single-run case of a coloured label: <see cref="SetLabel"/> splits a
    /// parser label across several of these, which is why the text and the tone
    /// are plain settable properties rather than constructor arguments.
    /// </remarks>
    public sealed class UiLabel : UiItem
    {
        /// <summary>The text. Never markup: the client escapes it.</summary>
        public string Text { get; set; } = "";

        /// <summary>How to render the text.</summary>
        public UiTextKind Kind { get; set; }

        /// <summary>True when the text is one line that must not be wrapped.</summary>
        public bool NoWrap { get; set; }

        /// <summary>
        /// The parser's palette slot for this run, or null for the default
        /// foreground.
        /// </summary>
        /// <remarks>
        /// The parser's own enum, not a UI copy: it is what
        /// <c>VerilogLabelRun.ColorType</c> holds, so a label can be split into
        /// runs with no mapping table that could drift.
        /// </remarks>
        public Documents.VerilogColorType? Tone { get; set; }

        internal override UiNode? Render(string id) => new UiText
        {
            Id = id,
            Text = Text,
            Kind = Kind,
            NoWrap = NoWrap,
            Tone = Tone,
            Style = Style,
            State = State,
            OnClick = Clicked == null ? null : id,
            Tooltip = Tooltip,
        };
    }

    /// <summary>A push button.</summary>
    public sealed class UiButtonItem : UiItem
    {
        /// <summary>Caption.</summary>
        public string Label { get; set; } = "";

        /// <summary>False renders the button greyed out and inert.</summary>
        public bool Enabled { get; set; } = true;

        internal override UiNode? Render(string id) => new UiButton
        {
            Id = id,
            Label = Label,
            Enabled = Enabled,
            Style = Style,
            State = State,
            OnClick = Clicked == null ? null : id,
            Tooltip = Tooltip,
        };
    }

    /// <summary>
    /// A group of items, laid out top to bottom or left to right.
    /// </summary>
    /// <remarks>
    /// The only layout primitive, matching <see cref="UiStack"/>: a form is a
    /// stack of stacks. Anything richer (grids, absolute positions) would need
    /// per-host layout code.
    /// </remarks>
    public sealed class UiPanel : UiItem
    {
        /// <summary>Lay the children out left to right instead of top to bottom.</summary>
        public bool Horizontal { get; set; }

        /// <summary>Space between children, in device-independent pixels.</summary>
        public int Gap { get; set; }

        /// <summary>The children, in visual order.</summary>
        public List<UiItem> Items { get; } = new();

        internal override UiNode? Render(string id)
        {
            UiStack stack = new()
            {
                Id = id,
                Horizontal = Horizontal,
                Gap = Gap,
                Style = Style,
                State = State,
                OnClick = Clicked == null ? null : id,
                Tooltip = Tooltip,
            };
            foreach (UiItem item in Items)
            {
                UiNode? child = UiForm.RenderItem(item);
                if (child != null) stack.Children.Add(child);
            }
            return stack;
        }
    }

    /// <summary>A horizontal rule.</summary>
    public sealed class UiSeparator : UiItem
    {
        internal override UiNode? Render(string id) => new UiDivider
        {
            Id = id,
            Style = Style,
            State = State,
            Tooltip = Tooltip,
        };
    }

    /// <summary>
    /// A text field: a label, a value, and whether the user may edit it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is where the editing model lives.</b> <see cref="UiInput"/> is the
    /// wire shape (immutable, one snapshot); this is the thing a form holds and
    /// changes. A form reads <see cref="Value"/> when it applies, and the host
    /// reports typing through <see cref="Changed"/>.
    /// </para>
    /// <para>
    /// <b>The value is authoritative here, not in the client.</b> Every keystroke
    /// the client forwards updates <see cref="Value"/> before
    /// <see cref="Changed"/> runs, so a handler sees the new text and the form
    /// re-renders from it. That is the same rule the rest of the form follows:
    /// the server owns the state, the host draws it.
    /// </para>
    /// <para>
    /// <b>Why <see cref="Changed"/> is separate from
    /// <see cref="UiItem.Clicked"/>.</b> Typing is not clicking: a form usually
    /// wants to re-validate on every change without treating it as "the user
    /// activated this row". Keeping them apart means a field never has to check
    /// <c>UiEvent.Kind</c> to know what happened.
    /// </para>
    /// </remarks>
    public sealed class UiInputItem : UiItem
    {
        /// <summary>The field's caption.</summary>
        public string Label { get; set; } = "";

        /// <summary>
        /// The current text. Settable so a form can reset or normalise it; the
        /// host's edits arrive here through <see cref="Changed"/>.
        /// </summary>
        public string Value { get; set; } = "";

        /// <summary>Render a multi-line box instead of a single-line field.</summary>
        public bool MultiLine { get; set; }

        /// <summary>
        /// True when the value cannot be changed but can still be selected and
        /// copied (a resolved path, a computed command line).
        /// </summary>
        /// <remarks>
        /// Distinct from <see cref="UiItem.Visible"/> and from
        /// <see cref="Enabled"/>: a read-only field is fully present and readable,
        /// it just refuses edits. A host that greys it out would hide a value the
        /// user needs to copy.
        /// </remarks>
        public bool IsReadOnly { get; set; }

        /// <summary>False renders the field greyed out and inert.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Placeholder shown while <see cref="Value"/> is empty.</summary>
        public string? Placeholder { get; set; }

        /// <summary>
        /// Raised after <see cref="Value"/> was replaced by what the user typed.
        /// </summary>
        /// <remarks>
        /// The <see cref="UiEvent"/> is passed through so a handler can read the
        /// raw payload if it needs to (and so the signature matches
        /// <see cref="UiItem.Clicked"/>), but <see cref="Value"/> is already the
        /// new text - re-reading <c>uiEvent.Value</c> is optional, not required.
        /// </remarks>
        public Action<UiEvent>? Changed { get; set; }

        /// <summary>
        /// Replaces <see cref="Value"/> with what the event carried and notifies
        /// <see cref="Changed"/>.
        /// </summary>
        /// <remarks>
        /// A read-only or disabled field ignores the change: the host should not
        /// have sent it, and accepting it would let a client edit a value the
        /// server declared immutable.
        /// </remarks>
        internal void ApplyInput(UiEvent uiEvent)
        {
            if (IsReadOnly || !Enabled) return;
            Value = uiEvent.Value ?? string.Empty;
            Changed?.Invoke(uiEvent);
        }

        internal override UiNode? Render(string id) => new UiInput
        {
            Id = id,
            Label = Label,
            Value = Value,
            MultiLine = MultiLine,
            IsReadOnly = IsReadOnly,
            Enabled = Enabled,
            Placeholder = Placeholder,
            Style = Style,
            State = State,
            Tooltip = Tooltip,
        };
    }
}
