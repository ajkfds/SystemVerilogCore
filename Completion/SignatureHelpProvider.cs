using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Verilog;

namespace SystemVerilogCore.Completion
{
    /// <summary>
    /// UI-free signature-help provider for hosts that do not drive the editor.
    ///
    /// <para>
    /// The parser already computes the "argument hint" for the caret position
    /// (the port / parameter label of the argument being typed) and stores it in
    /// <see cref="CompletionContext.CarletPopupItems"/> during the partial parse.
    /// This provider drives the same partial parse and converts those popup items
    /// into plain signature strings, so a host without an Avalonia dispatcher
    /// (the language server, the tests) can serve
    /// <c>textDocument/signatureHelp</c>.
    /// </para>
    ///
    /// <para>
    /// The parser does not model a full call signature (name + all parameters +
    /// active parameter index) at the caret, so this reports the single hint the
    /// editor would show as one signature with no parameter list. That keeps the
    /// LSP result honest: it is exactly what the editor displays.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.SignatureHelpAdapter</c>) and took the plugin's
    /// concrete <c>VerilogFile</c>, so the language server had to reference the
    /// editor stack to answer a signature-help request.
    /// </para>
    /// </summary>
    public static class SignatureHelpProvider
    {
        /// <summary>One signature hint (the label the editor would pop up).</summary>
        public sealed class SignatureEntry
        {
            /// <summary>The hint text.</summary>
            public string Label { get; init; } = "";
        }

        /// <summary>
        /// Returns the signature hints at the given index (caret position), or
        /// null when signature help is unavailable (no parse result / out of
        /// range index / no hint at the caret).
        /// </summary>
        public static IReadOnlyList<SignatureEntry>? GetSignatures(
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index)
        {
            IReadOnlyList<VerilogLabel>? labels =
                GetSignatureLabels(file, parsedDocument, index);
            if (labels == null) return null;

            List<SignatureEntry> entries = new List<SignatureEntry>();
            foreach (VerilogLabel label in labels)
            {
                entries.Add(new SignatureEntry { Label = label.CreateString() });
            }
            return entries;
        }

        /// <summary>
        /// The same hints as <see cref="GetSignatures"/>, but as the parser's
        /// own <see cref="VerilogLabel"/> runs instead of flattened text, or null
        /// when there is no hint at the caret.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why the labels and not the strings.</b> A label is a list of text
        /// runs each carrying a palette index, so a host can draw it in colour.
        /// The standard LSP signature help cannot: its
        /// <c>SignatureInformation.label</c> is plain text, which is why that
        /// popup is monochrome. A host that wants the hint coloured renders it
        /// from here (the language server puts it in the hover, whose inline
        /// HTML keeps the palette colours).
        /// </para>
        /// <para>
        /// <see cref="GetSignatures"/> is a projection of this, so the two
        /// cannot drift.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<VerilogLabel>? GetSignatureLabels(
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index)
        {
            if (file == null || parsedDocument == null) return null;
            if (index < 0) return null;

            // Same buffer preparation as CompletionProvider (one implementation,
            // so the two cannot drift).
            IVerilogTextDocument? codeDocument = CompletionProvider.PrepareCompletionBuffer(parsedDocument, file);
            if (codeDocument == null) return null;
            if (index > codeDocument.Length) return null;

            CompletionContext context =
                new CompletionContext(file, parsedDocument, index, codeDocument);
            if (context.AutoCompleteItems.Count == 0) context.AppendAll();

            List<VerilogLabel> labels = new List<VerilogLabel>();
            HashSet<string> seen = new HashSet<string>();
            foreach (VerilogLabel item in context.CarletPopupItems)
            {
                if (item == null) continue;
                string label = item.CreateString();
                if (string.IsNullOrEmpty(label)) continue;
                // The parser can record the same hint twice (a named port is
                // reached from both the reference and the connection). Compare
                // the TEXT: the labels are separate objects.
                if (!seen.Add(label)) continue;
                labels.Add(item);
            }
            return labels.Count == 0 ? null : labels;
        }
    }
}
