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
    /// <b>Why this exists next to <see cref="VerilogLabelRuns"/>.</b> The fenced
    /// block lets a TextMate grammar re-derive the colours from the TEXT, which
    /// works only where the text identifies the colour (a direction keyword, a
    /// number). A port NAME cannot be identified that way - the same word is a
    /// net, a register or a variable depending on what the parser resolved - so
    /// the grammar has to guess and gets some of them wrong.
    /// </para>
    /// <para>
    /// This renderer carries the palette index the parser actually recorded, so
    /// the colour is exact. It is opt-in: the host must set
    /// <c>supportHtml</c> and <c>isTrusted</c> on the markdown it builds,
    /// because VS Code's sanitizer strips <c>style</c> otherwise. See
    /// <see cref="ContainsMarkup"/> for how the two forms are told apart.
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
        /// The wrapper element every rendered label is put in. It is what
        /// <see cref="ContainsMarkup"/> looks for, so the two renderings cannot be
        /// confused.
        /// </summary>


        /// <summary>
        /// Renders <paramref name="label"/> as a <c>&lt;div&gt;</c> of coloured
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
        /// True when <paramref name="markdown"/> is HTML this renderer produced
        /// (i.e. the hover carries inline colours rather than a fence).
        /// </summary>
        /// <remarks>
        /// The host uses this to decide whether the block needs
        /// <c>supportHtml</c> / <c>isTrusted</c>. Keying it on the rendered
        /// markup rather than on a setting keeps the two in step: the server can
        /// be switched without the client having to be told separately, and a
        /// plain fence is never made trusted.
        /// </remarks>
        public static bool ContainsMarkup(string? markdown) =>
            !string.IsNullOrEmpty(markdown)
            && markdown!.Contains("<span style=\"color:", System.StringComparison.Ordinal);
    }
}
