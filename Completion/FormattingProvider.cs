using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Snippets;
using SystemVerilogCore.Verilog;

namespace SystemVerilogCore.Completion
{
    /// <summary>
    /// UI-free formatting provider for hosts that do not drive the editor.
    ///
    /// <para>
    /// The editor's "autoFormat" tool rewrites the module instantiation under the
    /// caret (port connections aligned, one per line). That logic lives in
    /// <c>ModuleInstantiation.CreateString(indent)</c> and is UI-free; this
    /// provider drives it and returns plain text edits, so a host without an
    /// Avalonia dispatcher (the language server, the tests) can serve
    /// <c>textDocument/formatting</c>.
    /// </para>
    ///
    /// <para>
    /// Only module instantiations are reformatted (the same scope as the editor's
    /// tool). Everything else is left untouched, so the returned edit list is
    /// empty when the document has no instantiation to format.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.FormattingAdapter</c>) and read the indent
    /// through the plugin's concrete document, so the language server had to
    /// reference the editor stack to answer a format request. The indent comes
    /// from <see cref="SnippetBuilder.GetIndent"/> now, which reads the document
    /// contract.
    /// </para>
    /// </summary>
    public static class FormattingProvider
    {
        /// <summary>One replacement: [Start, End) in the document → NewText.</summary>
        public sealed class TextEditEntry
        {
            /// <summary>Document-absolute start offset.</summary>
            public int Start { get; init; }

            /// <summary>Document-absolute end offset, exclusive.</summary>
            public int End { get; init; }

            /// <summary>The replacement text.</summary>
            public string NewText { get; init; } = "";
        }

        /// <summary>
        /// Returns the edits that reformat every module instantiation in the
        /// document, or an empty list when there is nothing to format.
        /// </summary>
        public static IReadOnlyList<TextEditEntry> GetFormattingEdits(ParsedDocument? parsedDocument)
        {
            return GetFormattingEdits(parsedDocument, new SystemVerilogCore.Formatting.FormatOptions());
        }

        /// <summary>
        /// The same edits, formatted with the caller's indent unit and line ending.
        /// </summary>
        /// <remarks>
        /// Delegates to <see cref="SystemVerilogCore.Formatting.SourceFormatter"/>:
        /// the visiting rules live there now, so this type is the shape a
        /// <see cref="TextEditEntry"/> needs and nothing more. Keeping a second
        /// copy of the loop here is what let the two drift apart before.
        /// </remarks>
        public static IReadOnlyList<TextEditEntry> GetFormattingEdits(
            ParsedDocument? parsedDocument,
            SystemVerilogCore.Formatting.FormatOptions options)
        {
            List<TextEditEntry> edits = new List<TextEditEntry>();
            foreach (SystemVerilogCore.Formatting.FormatEdit edit
                     in SystemVerilogCore.Formatting.SourceFormatter.FormatDocument(parsedDocument, options))
            {
                edits.Add(new TextEditEntry
                {
                    Start = edit.Start,
                    End = edit.End,
                    NewText = edit.NewText,
                });
            }
            return edits;
        }
    }
}
