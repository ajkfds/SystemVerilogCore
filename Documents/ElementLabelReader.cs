namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// Exposes the parser's element labels to a host that renders them as
    /// inline-coloured HTML (the language server).
    ///
    /// <para>
    /// The desktop editor paints a mouse-over hint by turning the label's runs
    /// into a <c>ColorLabel</c>. A markdown host has no such primitive, so the
    /// runs are turned into <c>&lt;span style="color:...;"&gt;</c> elements by
    /// <see cref="VerilogLabelHtml"/>, which carries the palette index the
    /// parser recorded - not a colour re-derived from the text.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.ElementLabelAdapter</c>) and read the
    /// palette off the Avalonia-based <c>CodeDrawStyle</c>, so the language
    /// server had to reference the editor stack to render a hover. The parser
    /// already builds the labels, so nothing needs a host type.
    /// </para>
    /// </summary>
    public static class ElementLabelReader
    {
        /// <summary>
        /// The plain signature as a label, ready for
        /// <see cref="VerilogLabelHtml.ToHtml"/>.
        /// </summary>
        /// <remarks>
        /// A building block has no parser label of its own, so the signature is
        /// one keyword run plus the name. Building it as a
        /// <see cref="VerilogLabel"/> rather than a string keeps the HTML
        /// renderer free of a "this text is a signature" special case.
        /// </remarks>
        public static VerilogLabel? BuildSignatureLabel(ISystemVerilogNamedElement? element)
        {
            if (element == null) return null;
            if (string.IsNullOrEmpty(element.Name)) return null;

            string signature = HoverContent.BuildSignature(element);
            if (string.IsNullOrEmpty(signature)) return null;

            VerilogLabel label = new();
            // The whole signature is one declaration keyword run, the same way
            // the parser colours `module` / `interface` / `package`.
            label.AppendText(signature, VerilogColorType.Keyword);
            return label;
        }

        /// <summary>
        /// The label the editor's mouse-over hint renders for this element, or
        /// null when the element type has no label.
        /// </summary>
        public static VerilogLabel? BuildLabel(Verilog.INamedElement? element)
        {
            if (element == null) return null;

            // Mirrors ParsedDocument.GetHintContent: only these element kinds
            // carry a hint label in the editor.
            try
            {
                VerilogLabel label = new();
                switch (element)
                {
                    case Verilog.DataObjects.DataObject dataObject:
                        dataObject.AppendLabel(label);
                        return label;
                    case Verilog.Function function:
                        function.AppendLabel(label);
                        return label;
                    case Verilog.Task_ task:
                        task.AppendLabel(label);
                        return label;
                    case Verilog.DataObjects.Typedef typedef:
                        typedef.AppendLabel(label);
                        return label;
                    default:
                        return null;
                }
            }
            catch
            {
                // A hint must never fail the hover request: an unresolved
                // cross-project element can throw while describing itself.
                return null;
            }
        }
    }
}
