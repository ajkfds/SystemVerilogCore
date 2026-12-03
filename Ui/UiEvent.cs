using System.Text.Json.Serialization;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// One interaction the client forwards to the server.
    ///
    /// <para>
    /// The client never interprets a node; it only reports "this node was
    /// clicked" or "this key was pressed". Deciding what that means (accept the
    /// row, move the selection, apply the form) is the controller's job, so the
    /// behaviour lives in one place and can be unit-tested without a UI.
    /// </para>
    /// </summary>
    public sealed class UiEvent
    {
        /// <summary>
        /// Which open form this event belongs to (the id returned by
        /// <c>rtl/ui/open</c>).
        /// </summary>
        [JsonPropertyName("panelId")]
        public string PanelId { get; init; } = "";

        /// <summary>
        /// The <see cref="UiNode.Id"/> that was activated, or <c>"root"</c> for
        /// events that do not belong to a specific node (keyboard).
        /// </summary>
        [JsonPropertyName("nodeId")]
        public string? NodeId { get; init; }

        /// <summary>
        /// <c>"click"</c> / <c>"key"</c> / <c>"input"</c> / <c>"close"</c> /
        /// <c>"context"</c> (a free-form value the controller defined, e.g. the
        /// message view's scope switch).
        /// </summary>
        [JsonPropertyName("kind")]
        public string Kind { get; init; } = "";

        /// <summary>
        /// The key name for <c>kind = "key"</c>, using the DOM's
        /// <c>KeyboardEvent.key</c> spelling (<c>"ArrowUp"</c>, <c>"Enter"</c>,
        /// <c>" "</c>, ...). Both hosts report the same names so one controller
        /// serves both.
        /// </summary>
        [JsonPropertyName("key")]
        public string? Key { get; init; }

        /// <summary>Free-form payload (a scope name, an input value, ...).</summary>
        [JsonPropertyName("value")]
        public string? Value { get; init; }
    }
}
