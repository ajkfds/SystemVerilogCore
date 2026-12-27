using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// Something the host has to perform because the server cannot: applying
    /// text edits, closing the panel, showing a message.
    ///
    /// <para>
    /// This is the same idea as <c>NavigateNodeMenuBuilder.ClientOperation</c>:
    /// the server decides <b>what</b> and <b>where</b>, the host only executes
    /// it, because VS Code has to go through its own API
    /// (<c>WorkspaceEdit</c>, <c>vscode.workspace.fs</c>, ...) to stay
    /// compatible with remote and virtual file systems.
    /// </para>
    /// </summary>
    public sealed class HostAction
    {
        /// <summary>
        /// <c>"applyTextEdits"</c> / <c>"closePanel"</c> / <c>"showMessage"</c> /
        /// <c>"reveal"</c> / <c>"selectHierarchyNode"</c>.
        /// </summary>
        [JsonPropertyName("kind")]
        public string Kind { get; init; } = "";

        /// <summary>
        /// Document URI for <c>reveal</c>: the file to open and scroll to.
        /// </summary>
        [JsonPropertyName("uri")]
        public string? Uri { get; init; }

        /// <summary>Zero-based line for <c>reveal</c>.</summary>
        [JsonPropertyName("line")]
        public int? Line { get; init; }

        /// <summary>Zero-based character for <c>reveal</c>.</summary>
        [JsonPropertyName("character")]
        public int? Character { get; init; }

        /// <summary>
        /// For <c>reveal</c>: length in characters of the word to SELECT, or
        /// null / 0 to only place the caret at <see cref="Character"/>.
        /// </summary>
        /// <remarks>
        /// A row of a navigation list points at an ACCESS, and an access is a
        /// word (<c>net</c> in <c>assign net = 1'b1;</c>). Revealing the position
        /// alone leaves the caret in front of it, so the user cannot tell which
        /// of several identifiers on the line was meant - and the next keystroke
        /// edits the wrong place. The length comes from the parser's own
        /// reference, so the selection is exactly the word the trace followed.
        /// </remarks>
        [JsonPropertyName("length")]
        public int? Length { get; init; }

        /// <summary>
        /// Edits for <c>applyTextEdits</c>. The host applies them in order.
        /// </summary>
        [JsonPropertyName("edits")]
        public List<HostTextEdit>? Edits { get; init; }

        /// <summary>
        /// Message text for <c>showMessage</c>.
        /// </summary>
        [JsonPropertyName("message")]
        public string? Message { get; init; }

        /// <summary>
        /// Severity for <c>showMessage</c>: <c>"info"</c> / <c>"warning"</c> /
        /// <c>"error"</c>. Null means <c>"info"</c>.
        /// </summary>
        [JsonPropertyName("severity")]
        public string? Severity { get; init; }

        /// <summary>
        /// For <c>selectHierarchyNode</c>: the chain of instance names below
        /// <see cref="Uri"/>, i.e. the node's identity in the RTL Hierarchy.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The pair (<see cref="Uri"/> = the file the chain starts at,
        /// this list = the names below it) is exactly what
        /// <c>rtl/hierarchy</c> reports as <c>parentUri</c> /
        /// <c>instancePathSegments</c>, so the client resolves it against the
        /// tree it already holds. The server never sends a node index: a sibling
        /// inserted between two requests would point at a different node.
        /// </para>
        /// <para>
        /// An empty chain addresses the file node itself (a signal declared at
        /// file / module level has no instance to descend into).
        /// </para>
        /// </remarks>
        [JsonPropertyName("instancePathSegments")]
        public List<string>? InstancePathSegments { get; init; }
    }

    /// <summary>
    /// A text replacement expressed in document offsets. Kept UI-free (no LSP
    /// types) so the desktop host can use the same structure; the LSP handler
    /// converts it to line/character ranges on the way out.
    /// </summary>
    public sealed class HostTextEdit
    {
        /// <summary>Document offset where the replacement starts.</summary>
        [JsonPropertyName("start")]
        public int Start { get; init; }

        /// <summary>Document offset where the replacement ends (exclusive).</summary>
        [JsonPropertyName("end")]
        public int End { get; init; }

        /// <summary>The text that replaces the range.</summary>
        [JsonPropertyName("newText")]
        public string NewText { get; init; } = "";
    }

    /// <summary>
    /// What handling a <see cref="UiEvent"/> produced: the tree to render next
    /// (null keeps the current one) plus whatever the host must do.
    /// </summary>
    public sealed class UiActionResult
    {
        /// <summary>
        /// The tree to render. Null means "the tree did not change"; the host
        /// then only performs <see cref="HostActions"/>.
        /// </summary>
        [JsonPropertyName("tree")]
        public UiNode? Tree { get; init; }

        /// <summary>Operations the host performs, in order.</summary>
        [JsonPropertyName("hostActions")]
        public List<HostAction> HostActions { get; } = new();

        /// <summary>Convenience: a result that only re-renders the tree.</summary>
        public static UiActionResult WithTree(UiNode tree) => new() { Tree = tree };

        /// <summary>Convenience: a result that only performs host actions.</summary>
        public static UiActionResult WithActions(params HostAction[] actions)
        {
            UiActionResult result = new();
            result.HostActions.AddRange(actions);
            return result;
        }

        /// <summary>Convenience: a result that re-renders and closes the panel.</summary>
        public static UiActionResult Close(UiNode? tree = null)
        {
            UiActionResult result = new() { Tree = tree };
            result.HostActions.Add(new HostAction { Kind = "closePanel" });
            return result;
        }
    }

    /// <summary>
    /// A server-described UI the host renders.
    ///
    /// <para>
    /// Implementations hold their own state (the selection, the pending
    /// choices, ...) and answer events by returning the next tree. That keeps
    /// the whole interaction model in C#, where it is unit-testable, and leaves
    /// the client with nothing but "render this" and "forward that".
    /// </para>
    /// </summary>
    public interface IUiController
    {
        /// <summary>The tree to render when the panel opens.</summary>
        UiNode Build();

        /// <summary>
        /// Handles one interaction. Implementations must never throw: an
        /// unexpected event should return the current tree unchanged.
        /// </summary>
        UiActionResult Handle(UiEvent uiEvent);
    }
}
