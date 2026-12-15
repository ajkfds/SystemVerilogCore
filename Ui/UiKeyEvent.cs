using System.Text.Json.Serialization;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// A key press while a <see cref="UiForm"/> has the focus.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The client reports every handled key with <c>nodeId: "root"</c> (the
    /// keyboard belongs to the form, not to a widget), so the form decides where
    /// it goes: the focused item first, then outwards through its ancestors, then
    /// the form's own <see cref="UiForm.KeyDown"/>.
    /// </para>
    /// <para>
    /// <see cref="Handled"/> is what stops the bubble: a row that used ArrowDown
    /// to move the selection sets it, so a form-level handler does not also act on
    /// the same key. It is a mutable property because the event object is passed
    /// along the chain - the same shape as a DOM event's
    /// <c>stopPropagation</c> / <c>preventDefault</c>.
    /// </para>
    /// </remarks>
    public sealed class UiKeyEvent
    {
        /// <summary>
        /// The key name, in the DOM's <c>KeyboardEvent.key</c> spelling
        /// (<c>"ArrowUp"</c>, <c>"Enter"</c>, <c>" "</c>, <c>"Escape"</c>, ...).
        /// Both hosts report the same names so one form serves both.
        /// </summary>
        [JsonPropertyName("key")]
        public string Key { get; init; } = "";

        /// <summary>The event the client sent, for its payload and its panel id.</summary>
        public UiEvent Source { get; init; } = new();

        /// <summary>
        /// Set by a handler that acted on the key, so the bubble stops here.
        /// </summary>
        public bool Handled { get; set; }
    }
}
