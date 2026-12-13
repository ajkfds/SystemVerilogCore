namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// Turns <see cref="Verilog.ParsedDocument.GetHintContent"/> into what a
    /// host's mouse-over popup needs, and renders it as markdown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why a hover goes through the hint content.</b>
    /// <see cref="Verilog.ParsedDocument.GetHintContent"/> resolves the element
    /// at a position by running a <b>small partial parse</b> of just that line
    /// (<c>getPopupTarget</c> builds a throw-away buffer and parses the
    /// identifier chain there). It therefore does not depend on the file's
    /// element table being complete - which it is not while an edit is being
    /// applied, or for a file the host has only index-parsed. Asking the parser
    /// for the hint is what makes the popup show the same thing the desktop
    /// editor shows, at the position the mouse is over.
    /// </para>
    /// <para>
    /// This type only supplies what a host cannot do itself without duplicating
    /// parser rules: <b>which word</b> is under the caret (the same
    /// word-character rule the tokenizer uses) and <b>how the label renders</b>
    /// (the coloured declaration).
    /// </para>
    /// <para>
    /// <b>The messages are not rendered.</b> A language-server host already
    /// shows them: VS Code draws the published diagnostics inside the hover
    /// widget itself (glyph, text and - if the diagnostic carries one - the rule
    /// id). Appending the same text from the parser put two copies of every
    /// error in one popup:
    /// </para>
    /// <code>
    /// ● bitwidth mismatch 8 &lt;- 7 (verilog/bit-width-mismatch-8-7)   &lt;- from the diagnostic
    /// ▲ bit width mismatch 8 &lt;- 7                                    &lt;- from the hint
    /// </code>
    /// <para>
    /// So <see cref="ToMarkdown"/> renders the label only. The messages stay on
    /// <see cref="VerilogHintContent.Messages"/> for hosts that draw the popup
    /// themselves (the desktop editor), where no diagnostic widget exists.
    /// </para>
    /// </remarks>
    public static class HintContentReader
    {
        /// <summary>
        /// The parser's hint content at <paramref name="index"/>, or null when
        /// there is no word there / nothing to show.
        /// </summary>
        /// <param name="parsed">The file's parse result.</param>
        /// <param name="index">Document offset of the mouse position.</param>
        /// <remarks>
        /// The word under the caret is taken from the parse result's own buffer,
        /// so the text handed to the parser is exactly the text it tokenised.
        /// A position on whitespace or punctuation yields null, which is what
        /// makes a hover over empty space produce no popup.
        /// </remarks>
        public static VerilogHintContent? ReadAt(Verilog.ParsedDocument? parsed, int index)
        {
            if (parsed == null) return null;

            IVerilogTextDocument? document = parsed.VerilogDocument;
            if (document == null) return null;

            if (!TryGetWord(document, index, out int wordStart, out int wordLength)) return null;

            string word = document.CreateString(wordStart, wordLength);
            if (string.IsNullOrEmpty(word)) return null;

            return parsed.GetHintContent(index, word);
        }

        /// <summary>
        /// The word around <paramref name="index"/>, or false when the character
        /// there is not part of a word.
        /// </summary>
        /// <remarks>
        /// Same rule as <see cref="EditableTextDocument.TryGetWord"/> (letters,
        /// digits, <c>_</c> and <c>$</c>), written against the document contract
        /// so it works for any host's buffer.
        /// </remarks>
        private static bool TryGetWord(
            IVerilogTextDocument document, int index, out int wordStart, out int wordLength)
        {
            wordStart = 0;
            wordLength = 0;
            if (index < 0 || index >= document.Length) return false;
            if (!IsWordChar(document.GetCharAt(index))) return false;

            int start = index;
            while (start > 0 && IsWordChar(document.GetCharAt(start - 1))) start--;

            int end = index;
            while (end < document.Length && IsWordChar(document.GetCharAt(end))) end++;

            wordStart = start;
            wordLength = end - start;
            return true;
        }

        private static bool IsWordChar(char c) =>
            char.IsLetterOrDigit(c) || c == '_' || c == '$';

        /// <summary>
        /// Renders the hint as markdown: the element's coloured declaration
        /// label, and nothing else.
        /// </summary>
        /// <returns>
        /// The markdown, or null when the hint carries no label (the caller then
        /// has nothing to show).
        /// </returns>
        public static string? ToMarkdown(VerilogHintContent? content) =>
            ToMarkdown(content, null);

        /// <summary>
        /// Renders the hint, using <paramref name="labelBlock"/> in place of the
        /// hint's own label.
        /// </summary>
        /// <param name="content">The hint content.</param>
        /// <param name="labelBlock">
        /// A pre-rendered label block to use instead of the hint's own label,
        /// or null to render the hint's label.
        /// </param>
        /// <remarks>
        /// <para>
        /// The hint resolves its element with a <b>small partial parse of one
        /// line</b>, which is what makes it work at any position - but a
        /// single-line probe cannot see what the enclosing parse recorded about
        /// that element. A comment annotation is the case that matters: the
        /// <c>// @sync:clk</c> line belongs to the declaration in the file's
        /// full parse, so the probe's label omits it. A host that has the full
        /// parse can pass its richer label here and keep the annotation lines.
        /// </para>
        /// <para>
        /// <b>The messages are deliberately not rendered here</b> - the host's
        /// hover already shows them as diagnostics, so appending them again put
        /// two copies of every error in one popup. See the class remarks.
        /// </para>
        /// </remarks>
        public static string? ToMarkdown(VerilogHintContent? content, string? labelBlock)
        {
            if (content == null) return null;
            return labelBlock ?? VerilogLabelHtml.ToHtml(content.Label);
        }

    }
}
