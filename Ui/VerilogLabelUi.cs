using System.Collections.Generic;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// Turns the parser's <see cref="VerilogLabel"/> into a UI tree the
    /// server-described forms can render.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this exists.</b> A form row wants to show
    /// <c>input [7:0] DATA_I</c> the way the editor's hover does - each run in
    /// its palette colour. <see cref="UiText.Text"/> is one string, so the run
    /// boundaries and colours cannot be carried by a single node; the shape that
    /// fits the existing vocabulary is a horizontal <see cref="UiStack"/> with
    /// one <see cref="UiText"/> per run, each carrying its
    /// <see cref="UiText.Tone"/>.
    /// </para>
    /// <para>
    /// <b>No new node type.</b> The renderer already paints stacks of texts, so
    /// a host that can draw a form can draw a coloured label with no change. The
    /// alternative - a <c>richText</c> node with a run list - would be a second
    /// text vocabulary that every host has to implement.
    /// </para>
    /// <para>
    /// <b>The conversion lives here, not in a host.</b> Which run is which tone
    /// is already decided by the parser; splitting the label is a mechanical
    /// projection of that decision. Putting it in the language server would mean
    /// the desktop editor writes the same loop, and the two would drift.
    /// </para>
    /// </remarks>
    public static class VerilogLabelUi
    {
        /// <summary>
        /// <paramref name="label"/> as a horizontal stack of coloured runs, or
        /// null when it carries no text.
        /// </summary>
        /// <param name="label">The parser's label.</param>
        /// <param name="kind">
        /// The row role every run inherits (usually
        /// <see cref="UiTextKind.Monospace"/>: a label is code).
        /// </param>
        /// <param name="idPrefix">
        /// Node id prefix. Run <c>i</c> gets <c>"&lt;idPrefix&gt;:i"</c>, so a
        /// host can address one run (a future click / tooltip per run) without
        /// this method inventing a scheme. Null gives the runs no id.
        /// </param>
        public static UiNode? ToUi(
            VerilogLabel? label,
            UiTextKind kind = UiTextKind.Monospace,
            string? idPrefix = null)
        {
            if (label == null) return null;

            // One run is the common case (a signature is a single keyword run),
            // and a stack around it would add a layout box for nothing.
            List<VerilogLabelRun> runs = new();
            foreach (VerilogLabelRun run in label.Runs)
            {
                if (string.IsNullOrEmpty(run.Text)) continue;
                runs.Add(run);
            }
            if (runs.Count == 0) return null;

            if (runs.Count == 1)
            {
                return RunToText(runs[0], kind, idPrefix, 0);
            }

            UiStack stack = new()
            {
                Id = idPrefix,
                Horizontal = true,
                // No gap: the runs are adjacent pieces of one line, so a gap
                // would break up `input [7:0] DATA_I` into words.
                Gap = 0,
            };
            for (int i = 0; i < runs.Count; i++)
            {
                stack.Children.Add(RunToText(runs[i], kind, idPrefix, i));
            }
            return stack;
        }

        /// <summary>
        /// The plain text of <paramref name="label"/>, for callers that only need
        /// a string (a tooltip, a log line, a candidate value).
        /// </summary>
        /// <remarks>
        /// Delegates to <see cref="VerilogLabel.CreateString"/> so a form and a
        /// hover can never disagree about what a label says.
        /// </remarks>
        public static string ToPlainText(VerilogLabel? label) =>
            label == null ? string.Empty : label.CreateString();

        private static UiText RunToText(
            VerilogLabelRun run, UiTextKind kind, string? idPrefix, int index)
        {
            return new UiText
            {
                Id = idPrefix == null ? null : idPrefix + ":" + index,
                Text = run.Text,
                Kind = kind,
                // A label is one line by definition (`input [7:0] DATA_I`); the
                // runs must not wrap between each other either, or the coloured
                // pieces would end up on different lines than the plain text did.
                NoWrap = true,
                Tone = run.ColorType,
            };
        }
    }
}
