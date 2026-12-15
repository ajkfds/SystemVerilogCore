using System.Collections.Generic;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// Turns an already projected <see cref="UiNode"/> subtree into the
    /// <see cref="UiItem"/> layer, so a form can embed it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this is needed.</b> The parser's coloured declaration
    /// (<c>input [7:0] DATA_I</c>) is projected by <see cref="VerilogLabelUi"/>
    /// into a wire subtree - the very projection the editor's hover uses - and a
    /// model carries it as a <see cref="UiNode"/> because it is UI-free data. A
    /// <see cref="UiForm"/> is built from <see cref="UiItem"/>s, and
    /// <see cref="UiPanel.Items"/> cannot hold a raw node.
    /// </para>
    /// <para>
    /// <b>No new vocabulary.</b> This only maps the four node types back onto
    /// the four item types, so the subtree still serialises to exactly what the
    /// client already renders. It is a projection, not a widget.
    /// </para>
    /// <para>
    /// <b>Ids, styles and states are dropped.</b> They belong to the row that
    /// shows the label (the row stamps its own id and state on the enclosing
    /// node), and the label itself has none of its own: it is a run list the
    /// parser produced, not an interactive element.
    /// </para>
    /// </remarks>
    internal static class UiItemImport
    {
        /// <summary>
        /// <paramref name="node"/> as an item, or null when it is null or not
        /// one of the four node types.
        /// </summary>
        public static UiItem? FromNode(UiNode? node)
        {
            switch (node)
            {
                case UiText text:
                    return new UiLabel
                    {
                        Text = text.Text,
                        Kind = text.Kind,
                        NoWrap = text.NoWrap,
                        Tone = text.Tone,
                    };

                case UiStack stack:
                {
                    UiPanel panel = new() { Horizontal = stack.Horizontal, Gap = stack.Gap };
                    foreach (UiNode child in stack.Children)
                    {
                        UiItem? item = FromNode(child);
                        if (item != null) panel.Items.Add(item);
                    }
                    return panel;
                }

                case UiButton button:
                    return new UiButtonItem { Label = button.Label, Enabled = button.Enabled };

                case UiDivider:
                    return new UiSeparator();

                default:
                    return null;
            }
        }

        /// <summary>
        /// Every item of <paramref name="node"/>, or an empty list when it is not
        /// a node (convenience for a row that has to append a run list).
        /// </summary>
        public static IReadOnlyList<UiItem> AllFromNode(UiNode? node)
        {
            UiItem? item = FromNode(node);
            return item == null ? System.Array.Empty<UiItem>() : new[] { item };
        }
    }
}
