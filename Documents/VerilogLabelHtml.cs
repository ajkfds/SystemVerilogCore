using System.Collections.Generic;
using System.Net;
using System.Text;

namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// Renders a <see cref="VerilogLabel"/> as inline-coloured HTML, using the
    /// parser's own palette.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why inline HTML and not a fenced code block.</b> A fence would let a
    /// TextMate grammar re-derive the colours from the TEXT, which works only
    /// where the text identifies the colour (a direction keyword, a number). A
    /// port NAME cannot be identified that way - the same word is a net, a
    /// register or a variable depending on what the parser resolved - so the
    /// grammar has to guess and gets some of them wrong. That form is gone.
    /// </para>
    /// <para>
    /// This renderer carries the palette index the parser actually recorded, so
    /// the colour is exact. The host must set <c>supportHtml</c> on the markdown
    /// it builds, because VS Code's sanitizer strips <c>style</c> otherwise;
    /// <c>isTrusted</c> is <b>not</b> needed (measured). See
    /// <see cref="ContainsMarkup"/> for how the host detects this form.
    /// </para>
    /// <para>
    /// <b>Every text run is HTML-encoded.</b> The label contains file content
    /// (signal names, comments), so a raw <c>&lt;</c> would let a crafted source
    /// file inject markup into a trusted hover. The <c>style</c> value is
    /// palette-derived and never user text.
    /// </para>
    /// </remarks>
    public static class VerilogLabelHtml
    {
        /// <summary>
        /// Renders <paramref name="label"/> as a bare run of coloured
        /// <c>&lt;span&gt;</c>s, or null when the label carries no text.
        /// </summary>
        public static string? ToHtml(VerilogLabel? label)
        {
            if (label == null) return null;

            // No wrapper element: the output is a bare run of coloured spans.
            // A wrapping element (div) around them made VS Code render the
            // colours as plain text, so the run must start with the first span.
            StringBuilder sb = new();

            bool wroteAny = false;
            foreach (VerilogLabelRun run in label.Runs)
            {
                if (string.IsNullOrEmpty(run.Text)) continue;
                wroteAny = true;

                string text = WebUtility.HtmlEncode(run.Text);
                if (run.ColorType is { } colorType)
                {
                    sb.Append("<span style=\"color:")
                      .Append(VerilogColorPalette.ToHex(colorType))
                      .Append(";\">")
                      .Append(text)
                      .Append("</span>");
                }
                else
                {
                    sb.Append(text);
                }
            }

            // A label run can end with CRLF (Net.AppendLabel appends one). A raw
            // CR inside the markdown makes VS Code treat the whole block as
            // literal text, so the spans lose their colour - the parser emits
            // CRLF, the markdown parser wants LF.
            string html = sb.ToString()
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .TrimEnd('\n');
            return wroteAny && html.Length > 0 ? html : null;
        }

        /// <summary>
        /// True when <paramref name="markdown"/> carries inline colours this
        /// renderer produced.
        /// </summary>
        /// <remarks>
        /// The host uses this to decide whether the block needs
        /// <c>supportHtml</c>. Keying it on the rendered markup rather than on a
        /// setting keeps the two in step: the server decides what it sends, and
        /// plain markdown is never given the HTML flag.
        /// </remarks>
        public static bool ContainsMarkup(string? markdown) =>
            !string.IsNullOrEmpty(markdown)
            && markdown!.Contains("<span style=\"color:", System.StringComparison.Ordinal);
    }
}
