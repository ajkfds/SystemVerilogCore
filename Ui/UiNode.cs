using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// Visual emphasis of a <see cref="UiNode"/>. These are <b>semantic</b>
    /// tokens, not colours: each host maps them to its own palette
    /// (<c>--vscode-*</c> variables in the VS Code webview, Avalonia brushes in
    /// the desktop editor). Passing raw CSS from the server would break theme
    /// following and let markup leak into the data layer.
    /// </summary>
    [JsonConverter(typeof(CamelCaseEnumConverter<UiStyle>))]
    public enum UiStyle
    {
        /// <summary>No special emphasis.</summary>
        Default,

        /// <summary>The main action of the view (Apply).</summary>
        Primary,

        /// <summary>A secondary action (Cancel).</summary>
        Secondary,

        /// <summary>A destructive / rejecting action.</summary>
        Danger,

        /// <summary>An accepting / positive action.</summary>
        Success,

        /// <summary>De-emphasised text (headers, hints, comments).</summary>
        Muted,

        /// <summary>The row / item the keyboard is currently on.</summary>
        Selected,
    }

    /// <summary>
    /// Semantic state of a row, used for the accept / reject indicator and the
    /// row's own emphasis. The decision of <b>which state a row is in</b> belongs
    /// to the controller (server side), never to the renderer.
    /// </summary>
    [JsonConverter(typeof(CamelCaseEnumConverter<UiState>))]
    public enum UiState
    {
        /// <summary>Not a stateful row.</summary>
        None,

        /// <summary>The row will be written with a candidate that differs from what is written.</summary>
        Accepted,

        /// <summary>The row keeps exactly what is already written.</summary>
        Kept,

        /// <summary>The user rejected the row: the port stays unconnected.</summary>
        Rejected,

        /// <summary>No connection and no candidate: nothing can be decided.</summary>
        Empty,
    }

    /// <summary>How a <see cref="UiText"/> should be rendered.</summary>
    [JsonConverter(typeof(CamelCaseEnumConverter<UiTextKind>))]
    public enum UiTextKind
    {
        /// <summary>Body text.</summary>
        Normal,

        /// <summary>De-emphasised text.</summary>
        Muted,

        /// <summary>Fixed-width text (identifiers, expressions).</summary>
        Monospace,

        /// <summary>Error text.</summary>
        Error,

        /// <summary>Success text.</summary>
        Success,

        /// <summary>Warning text.</summary>
        Warning,
    }

    /// <summary>
    /// One node of a host-rendered UI tree.
    ///
    /// <para>
    /// <b>Why this exists.</b> The auto-connect form used to be written twice:
    /// an Avalonia window in the editor and ~300 lines of DOM building plus a
    /// state machine in the VS Code webview. Both re-derived the same things
    /// ("is this row kept?", "what does accept mean?"), which is exactly the
    /// drift the architecture note forbids ("判断・計算・知識 = C#",
    /// "VS Code API 型への変換 = TS").
    /// </para>
    ///
    /// <para>
    /// A webview runs in another process, so a C# object cannot be handed to
    /// JavaScript. Instead the server describes the UI as this tree and the
    /// client renders it with a small, fixed vocabulary. Interaction travels
    /// back as <see cref="UiEvent"/> (a node id plus a kind), and the server
    /// answers with a new tree plus optional <see cref="HostAction"/>s. That is
    /// the same shape the node menu already uses
    /// (<c>NavigateNodeMenuBuilder.InvokeResult</c> / <c>ClientOperation</c>):
    /// C# decides, the host performs.
    /// </para>
    ///
    /// <para>
    /// The vocabulary is deliberately tiny (stack / text / button / divider).
    /// Every widget added here must be implemented by every host, so a new type
    /// is a two-sided change; anything that cannot be expressed with these four
    /// does not belong in a server-described form.
    /// </para>
    /// </summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(UiStack), "stack")]
    [JsonDerivedType(typeof(UiText), "text")]
    [JsonDerivedType(typeof(UiButton), "button")]
    [JsonDerivedType(typeof(UiDivider), "divider")]
    public abstract class UiNode
    {
        /// <summary>
        /// Stable identifier of this node inside the tree. The renderer echoes
        /// it back in <see cref="UiEvent.NodeId"/> so the controller can tell
        /// which row / button was used.
        /// </summary>
        [JsonPropertyName("id")]
        public string? Id { get; init; }

        /// <summary>Semantic emphasis; null means "no special emphasis".</summary>
        [JsonPropertyName("style")]
        public UiStyle? Style { get; init; }

        /// <summary>Semantic row state; null for nodes that are not rows.</summary>
        [JsonPropertyName("state")]
        public UiState? State { get; init; }

        /// <summary>
        /// Handler id fired when the node is activated (click / Enter). Null
        /// when the node is not interactive. The controller maps it to a method
        /// in <see cref="IUiController.Handle"/>.
        /// </summary>
        [JsonPropertyName("onClick")]
        public string? OnClick { get; init; }

        /// <summary>Hover text.</summary>
        [JsonPropertyName("tooltip")]
        public string? Tooltip { get; init; }
    }

    /// <summary>
    /// A vertical or horizontal group of nodes.
    ///
    /// <para>
    /// This is the only layout primitive: a form is a stack of stacks. Anything
    /// more (grids, absolute positions) would need per-host layout code and is
    /// not worth it for the forms this server describes.
    /// </para>
    /// </summary>
    public sealed class UiStack : UiNode
    {
        /// <summary>Lay the children out left to right instead of top to bottom.</summary>
        [JsonPropertyName("horizontal")]
        public bool Horizontal { get; init; }

        /// <summary>Space between children, in device-independent pixels.</summary>
        [JsonPropertyName("gap")]
        public int Gap { get; init; }

        /// <summary>The children, in visual order.</summary>
        [JsonPropertyName("children")]
        public List<UiNode> Children { get; } = new();
    }

    /// <summary>A run of text.</summary>
    public sealed class UiText : UiNode
    {
        /// <summary>The text itself. Never markup: hosts escape it.</summary>
        [JsonPropertyName("text")]
        public string Text { get; init; } = "";

        /// <summary>How to render it.</summary>
        [JsonPropertyName("kind")]
        public UiTextKind Kind { get; init; }

        /// <summary>
        /// The parser's palette slot for this run, or null for the host's
        /// default foreground.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why the parser's own enum and not a UI one.</b> These values are
        /// what <see cref="SystemVerilogCore.Documents.VerilogLabelRun.ColorType"/>
        /// already carries, so a label can be split into <see cref="UiText"/>
        /// runs with no mapping table that could drift - there is exactly one
        /// definition of "what colour is a net". A UI-side enum would be a
        /// second copy of the same list, and the two would disagree the first
        /// time the palette gained a slot.
        /// </para>
        /// <para>
        /// <b>It is a semantic name, not a colour.</b> <c>Net</c> / <c>Keyword</c>
        /// / <c>Register</c> say what the parser knows the text to BE; each host
        /// maps them onto its own palette. That is the same rule
        /// <see cref="UiStyle"/> follows, so no CSS crosses the wire.
        /// </para>
        /// <para>
        /// <b>Separate from <see cref="Kind"/> on purpose</b>, exactly like
        /// <see cref="NoWrap"/>: <see cref="Kind"/> is one choice (normal /
        /// muted / monospace / error / ...) describing the row's ROLE, while the
        /// tone is the syntax colour of one run inside it. Folding the two
        /// together would lose the severity colour the moment a message row
        /// gained a syntax colour - the failure the NoWrap note already records.
        /// </para>
        /// </remarks>
        /// <remarks>
        /// Serialised as the member NAME in camelCase (<c>net</c>, <c>keyword</c>),
        /// not as the numeric slot. The renderer looks the colour up in the tone
        /// table the server sends with the form, and the table is keyed by name;
        /// a number would also bind the client to the enum's ordering, which the
        /// palette explicitly forbids changing.
        /// </remarks>
        [JsonPropertyName("tone")]
        [JsonConverter(typeof(CamelCaseEnumConverter<SystemVerilogCore.Documents.VerilogColorType>))]
        public SystemVerilogCore.Documents.VerilogColorType? Tone { get; init; }

        /// <summary>
        /// True when this text is one line that must not be wrapped: the host
        /// keeps it on a single line and scrolls the view sideways instead.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Separate from <see cref="Kind"/> on purpose. <see cref="Kind"/> is
        /// <b>one</b> choice - a text is normal, muted, monospace, an error, ...
        /// - while "must not wrap" is orthogonal: a warning line can also be a
        /// single line. Folding it into the enum would have made the Messages
        /// rows lose their severity colour the moment they stopped wrapping.
        /// </para>
        /// <para>
        /// Used by the Messages pane: a row is <c>glyph[line] message</c>, and
        /// wrapping it in a narrow sidebar split the text mid-word so that
        /// consecutive entries ran together. <b>Whether</b> a text is one line is
        /// a domain decision (it follows from the row's shape), so the server
        /// states it; <b>how</b> to honour it (a horizontal scrollbar, an
        /// ellipsis, ...) is the host's.
        /// </para>
        /// </remarks>
        [JsonPropertyName("noWrap")]
        public bool NoWrap { get; init; }
    }

    /// <summary>A push button.</summary>
    public sealed class UiButton : UiNode
    {
        /// <summary>Caption.</summary>
        [JsonPropertyName("label")]
        public string Label { get; init; } = "";

        /// <summary>False renders the button greyed out and inert.</summary>
        [JsonPropertyName("enabled")]
        public bool Enabled { get; init; } = true;
    }

    /// <summary>A horizontal rule.</summary>
    public sealed class UiDivider : UiNode
    {
    }
}
