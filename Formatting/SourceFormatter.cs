using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Snippets;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.Items;

namespace SystemVerilogCore.Formatting
{
    /// <summary>
    /// Turns a parse result into the edits that rewrite the document.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This type does not know how to lay code out.</b> Every construct has one
    /// generator - <c>ModuleInstantiation.CreateString(indent, unit, newLine)</c>
    /// and its Program / Interface / Udp siblings - and those are the same
    /// methods the editor's autoFormat tool, portConnectionCreate, autoConnect and
    /// the completion snippet all call. A second layout implementation here would
    /// be the fifth opinion about where a port row goes, and the repository has
    /// already paid for that twice (see memory/state.md, "インスタンスの整形は 1
    /// タブ深く" and "portgroup コメントは文の字下げ").
    /// </para>
    /// <para>
    /// So what is here is only the <b>bookkeeping</b>: which constructs to visit,
    /// what indent and line ending to hand over, which of the resulting edits the
    /// requested range actually asked for, and the guarantee that two edits never
    /// overlap. That is the part the language server must not do itself, because
    /// it would need the parser to decide it.
    /// </para>
    /// </remarks>
    public static class SourceFormatter
    {
        /// <summary>
        /// Every edit that reformats the whole document, in document order.
        /// </summary>
        /// <remarks>
        /// Delegates to <see cref="FormatRange"/> with the whole buffer, so the two
        /// entry points cannot disagree about what is in scope: there is one
        /// implementation of "which constructs are visited".
        /// </remarks>
        public static IReadOnlyList<FormatEdit> FormatDocument(
            ParsedDocument? parsedDocument,
            FormatOptions? options = null)
        {
            IVerilogTextDocument? document = parsedDocument?.VerilogDocument;
            if (document == null) return Array.Empty<FormatEdit>();
            return FormatRange(parsedDocument, 0, document.Length, options);
        }

        /// <summary>
        /// The edits for the constructs that <b>overlap</b> <c>[start, end)</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Overlap, not containment.</b> A range that covers one line of an
        /// instantiation still asks for that instantiation to be tidied; requiring
        /// the whole statement to sit inside the range meant "format the selection"
        /// did nothing at all in the most common case (the user selected the port
        /// rows they had just typed).
        /// </para>
        /// <para>
        /// <b>Whole constructs, not slices.</b> The replacement always spans the
        /// entire statement, because a partially rewritten instantiation is not
        /// valid syntax - the layout is about the relationship between the rows.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<FormatEdit> FormatRange(
            ParsedDocument? parsedDocument,
            int start,
            int end,
            FormatOptions? options = null)
        {
            List<FormatEdit> edits = new List<FormatEdit>();
            if (parsedDocument?.Root == null) return edits;

            IVerilogTextDocument? document = parsedDocument.VerilogDocument;
            if (document == null) return edits;

            options ??= new FormatOptions();
            if (options.Targets == FormatTargets.None) return edits;
            if ((options.Targets & FormatTargets.Instantiations) == 0) return edits;

            if (start < 0) start = 0;
            if (end > document.Length) end = document.Length;
            if (end <= start) return edits;

            string newLine = options.NewLine ?? DetectNewLine(document);
            string indentUnit = string.IsNullOrEmpty(options.IndentUnit) ? "\t" : options.IndentUnit;

            // Widest first, so a statement that contains another one wins the
            // overlap test and the inner edit is dropped below. Instantiations
            // nest through generate blocks, where the outer text already covers
            // the inner statement.
            List<FormatEdit> candidates = new List<FormatEdit>();
            foreach (BuildingBlock block in parsedDocument.Root.BuildingBlocks.Values)
            {
                foreach (IBuildingBlockInstantiation inst in block.GetBuildingBlockInstantiations())
                {
                    FormatEdit? edit = TryFormatInstantiation(
                        parsedDocument, document, inst, indentUnit, newLine);
                    if (edit == null) continue;
                    if (edit.Value.End <= start || edit.Value.Start >= end) continue;
                    candidates.Add(edit.Value);
                }
            }

            candidates.Sort((a, b) => a.Start != b.Start
                ? a.Start.CompareTo(b.Start)
                : b.End.CompareTo(a.End));

            int coveredUntil = -1;
            foreach (FormatEdit candidate in candidates)
            {
                // An edit that starts inside the previous replacement would be
                // applied against text that no longer exists, so it is dropped
                // rather than clipped: the outer rewrite already produced the
                // formatted form of the inner statement.
                if (candidate.Start < coveredUntil) continue;
                edits.Add(candidate);
                coveredUntil = candidate.End;
            }

            return edits;
        }

        /// <summary>
        /// Builds the replacement for one instantiation, or null when it has no
        /// extent or the generator produced nothing.
        /// </summary>
        private static FormatEdit? TryFormatInstantiation(
            ParsedDocument parsedDocument,
            IVerilogTextDocument document,
            IBuildingBlockInstantiation inst,
            string indentUnit,
            string newLine)
        {
            if (inst.BeginIndexReference == null) return null;
            if (inst.LastIndexReference == null) return null;

            int start = SnippetBuilder.LastIndex(inst.BeginIndexReference);
            int end = SnippetBuilder.LastIndex(inst.LastIndexReference);
            if (start < 0 || end < start || end >= document.Length) return null;

            string indent = SnippetBuilder.GetIndent(parsedDocument, start);
            string? formatted = Generate(inst, indent, indentUnit, newLine);
            if (string.IsNullOrEmpty(formatted)) return null;

            string original = document.CreateString(start, end - start + 1);

            // The generators return the statement without its terminating
            // semicolon; the replaced range covers it, so keep the one that was
            // there. Without this the semicolon disappeared from the file.
            if (EndsWithSemicolon(original) && !EndsWithSemicolon(formatted))
            {
                formatted = formatted.TrimEnd() + ";";
            }

            if (string.Equals(original, formatted, StringComparison.Ordinal)) return null;
            return new FormatEdit(start, end - start + 1, formatted);
        }

        /// <summary>
        /// Dispatches to the generator that owns this instantiation kind.
        /// </summary>
        /// <remarks>
        /// A switch rather than a member on <see cref="IBuildingBlockInstantiation"/>:
        /// the interface is implemented by items that have no layout at all (a port
        /// instance), and adding a text generator to it would force every
        /// implementation to answer a question it cannot.
        /// </remarks>
        private static string? Generate(
            IBuildingBlockInstantiation inst,
            string indent,
            string indentUnit,
            string newLine)
        {
            switch (inst)
            {
                case ModuleInstantiation module:
                    return module.CreateString(indent, indentUnit, newLine);
                case ProgramInstantiation program:
                    return program.CreateString(indent, indentUnit, newLine);
                case InterfaceInstance interfaceInstance:
                    return interfaceInstance.CreateString(indent, indentUnit, newLine);
                case UdpInstantiation udp:
                    return udp.CreateString(indent, indentUnit, newLine);
                default:
                    return null;
            }
        }

        private static bool EndsWithSemicolon(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.TrimEnd().EndsWith(";", StringComparison.Ordinal);
        }

        /// <summary>
        /// The line ending the document already uses, defaulting to LF.
        /// </summary>
        /// <remarks>
        /// Read from the buffer rather than taken from the client: which ending a
        /// file has is a property of the file. A request that named a different one
        /// would rewrite every line of a CRLF checkout on the first format.
        /// </remarks>
        private static string DetectNewLine(IVerilogTextDocument document)
        {
            int length = document.Length;
            for (int i = 0; i < length; i++)
            {
                if (document.GetCharAt(i) != '\n') continue;
                return i > 0 && document.GetCharAt(i - 1) == '\r' ? "\r\n" : "\n";
            }
            return "\n";
        }
    }
}
