using System.Collections.Generic;
using System.Text;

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
    /// This type only supplies the two things a host cannot do itself without
    /// duplicating parser rules: <b>which word</b> is under the caret (the same
    /// word-character rule the tokenizer uses) and <b>how the hint renders</b>
    /// (severity glyphs, then the coloured label fence).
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
        /// Renders the hint as markdown: the messages at the position, then the
        /// element's coloured declaration label.
        /// </summary>
        /// <returns>
        /// The markdown, or null when the hint carries neither messages nor a
        /// label (the caller then has nothing to show).
        /// </returns>
        public static string? ToMarkdown(VerilogHintContent? content) =>
            ToMarkdown(content, null);

        /// <summary>
        /// Renders the hint, using <paramref name="labelBlock"/> in place of the
        /// hint's own label.
        /// </summary>
        /// <param name="content">The hint content.</param>
        /// <param name="labelBlock">
        /// A pre-rendered label block to use instead of
        /// <see cref="ToLabelMarkdown"/>'s, or null to use the hint's own label.
        /// </param>
        /// <remarks>
        /// The hint resolves its element with a <b>small partial parse of one
        /// line</b>, which is what makes it work at any position - but a
        /// single-line probe cannot see what the enclosing parse recorded about
        /// that element. A comment annotation is the case that matters: the
        /// <c>// @sync:clk</c> line belongs to the declaration in the file's
        /// full parse, so the probe's label omits it. A host that has the full
        /// parse can pass its richer label here and keep the annotation lines,
        /// while the messages still come from the hint.
        /// </remarks>
        public static string? ToMarkdown(VerilogHintContent? content, string? labelBlock) =>
            ToMarkdown(content, labelBlock, html: false);

        /// <summary>
        /// Renders the hint, choosing the label's form.
        /// </summary>
        /// <param name="content">The hint content.</param>
        /// <param name="labelBlock">
        /// A pre-rendered label block, or null to render <c>content.Label</c>.
        /// </param>
        /// <param name="html">
        /// Render the label as inline-coloured HTML instead of a fenced code
        /// block. The host must mark the markdown trusted for the colours to
        /// show; see <see cref="VerilogLabelHtml"/>.
        /// </param>
        /// <remarks>
        /// The messages stay plain markdown either way - only the label carries
        /// palette colours, and only it has two forms.
        /// </remarks>
        public static string? ToMarkdown(
            VerilogHintContent? content, string? labelBlock, bool html)
        {
            if (content == null) return null;

            string? messages = MessagesToMarkdown(content);
            string? label = labelBlock
                ?? (html ? VerilogLabelHtml.ToHtml(content.Label) : ToLabelMarkdown(content.Label));

            if (messages == null) return label;
            if (label == null) return messages;
            // An HTML block must not be glued to the message paragraph with a
            // single newline: markdown would fold it into the paragraph.
            return messages + "\n\n" + label;
        }

        /// <summary>
        /// The messages at the position as one markdown line each:
        /// <c>glyph message</c>.
        /// </summary>
        /// <remarks>
        /// Each line is its own paragraph (<c>\n\n</c>), because a single
        /// newline inside a markdown paragraph is rendered as a space - the
        /// messages would otherwise run together on one line.
        /// </remarks>
        public static string? MessagesToMarkdown(VerilogHintContent? content)
        {
            if (content == null || content.Messages.Count == 0) return null;

            StringBuilder sb = new();
            foreach (VerilogHintMessage message in content.Messages)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append(SeverityGlyph(message.Severity));
                sb.Append(' ');
                sb.Append(message.Text);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The hint's label as a fenced code block, or null when the position
        /// has no labelled element.
        /// </summary>
        public static string? ToLabelMarkdown(VerilogLabel? label) =>
            VerilogLabelRuns.ToFencedCodeBlock(label, ElementLabelReader.LabelLanguage);

        /// <summary>
        /// Severity glyph, matching the Messages pane
        /// (<c>MessageListController.SeverityGlyph</c>) so one design reads the
        /// same in both places.
        /// </summary>
        /// <remarks>
        /// Kept here rather than shared with the pane because the pane keys its
        /// glyphs by the wire severity string while a hint carries the parser's
        /// <see cref="VerilogHintSeverity"/>; a shared table would need a
        /// translation layer that is larger than the table.
        /// </remarks>
        public static string SeverityGlyph(VerilogHintSeverity severity) => severity switch
        {
            VerilogHintSeverity.Error => "\u25cf",    // filled circle
            VerilogHintSeverity.Warning => "\u25b2",  // triangle
            VerilogHintSeverity.Notice => "\u25a0",   // square
            _ => "\u25cb",                            // hollow circle
        };
    }
}
