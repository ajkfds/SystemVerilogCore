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
            if (file == null || parsedDocument == null) return null;
            if (index < 0) return null;

            // Same buffer preparation as CompletionProvider (one implementation,
            // so the two cannot drift).
            IVerilogTextDocument? codeDocument = CompletionProvider.PrepareCompletionBuffer(parsedDocument, file);
            if (codeDocument == null) return null;
            if (index > codeDocument.Length) return null;

            // The argument index is derived from the TEXT, not from the partial
            // parse's caret hint.
            //
            // The parser records a hint from inside its argument loop, and that
            // loop's index is one behind at every boundary the user actually
            // types at: the partial parse ends at the caret, so after "f(1," the
            // caret is EOF and the loop's trailing hint still names argument 0;
            // after "f(1" the expression parser swallows the "1" and the loop
            // returns before hinting at all. The result was a popup describing
            // the PREVIOUS argument (or nothing). Counting the separators the
            // user has typed cannot drift like that.
            SignatureEntry? fromText = ResolveFromText(file, parsedDocument, codeDocument, index);
            if (fromText != null) return new[] { fromText };

            // Fallback: whatever hint the partial parse managed to record.
            CompletionContext context =
                new CompletionContext(file, parsedDocument, index, codeDocument);
            if (context.AutoCompleteItems.Count == 0) context.AppendAll();

            List<SignatureEntry> entries = new List<SignatureEntry>();
            HashSet<string> seen = new HashSet<string>();
            foreach (VerilogLabel item in context.CarletPopupItems)
            {
                if (item == null) continue;
                string label = item.CreateString();
                if (string.IsNullOrEmpty(label)) continue;
                if (!seen.Add(label)) continue;
                entries.Add(new SignatureEntry { Label = label });
            }
            return entries.Count == 0 ? null : entries;
        }

        /// <summary>
        /// Resolves the argument hint from the call text before the caret: finds
        /// the enclosing <c>(</c>, resolves the called function / task, counts
        /// the top-level commas before the caret, and names that port.
        /// </summary>
        /// <returns>
        /// The hint, or null when the caret is not inside a call's argument list
        /// or the callee cannot be resolved (the caller then falls back to the
        /// partial parse's hint).
        /// </returns>
        /// <remarks>
        /// Only the text between the opening <c>(</c> and the caret is inspected,
        /// so a call on an earlier line or a nested call in an earlier argument
        /// cannot shift the count: nesting is tracked with a depth counter, and
        /// only commas at depth 0 separate arguments.
        /// </remarks>
        private static SignatureEntry? ResolveFromText(
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            IVerilogTextDocument codeDocument,
            int index)
        {
            int open = FindOpenParenthesis(codeDocument, index, out int argumentIndex);
            if (open < 0) return null;

            string? callee = ReadCalleeName(codeDocument, open);
            if (string.IsNullOrEmpty(callee)) return null;

            IPortNameSpace? portNameSpace = ResolvePortNameSpace(parsedDocument, file, index, callee!);
            if (portNameSpace == null)
            {
                // `f(` with nothing typed yet: the caret sits at the end of the
                // file's parsed text, where there is no enclosing region to take
                // a scope from. The enclosing BLOCK still answers, and a function
                // call's arguments are normally typed inside one.
                Verilog.BuildingBlocks.BuildingBlock? block = parsedDocument.GetBuildingBlockAt(index);
                portNameSpace = block?.GetNamedElementUpward(callee!) as IPortNameSpace;
            }
            if (portNameSpace == null) return null;
            if (argumentIndex >= portNameSpace.PortsList.Count) return null;

            return new SignatureEntry { Label = portNameSpace.PortsList[argumentIndex].GetLabel().CreateString() };
        }

        /// <summary>
        /// The offset of the <c>(</c> that opens the argument list containing
        /// <paramref name="index"/>, or -1 when the caret is not inside one.
        /// </summary>
        /// <param name="argumentIndex">
        /// How many top-level commas precede the caret, i.e. which argument is
        /// being typed.
        /// </param>
        private static int FindOpenParenthesis(IVerilogTextDocument document, int index, out int argumentIndex)
        {
            argumentIndex = 0;
            if (index <= 0) return -1;

            // Walk back over the current line only: a call that is still open at
            // the start of the line is not a construct this provider can name
            // (the opening parenthesis and the callee are on an earlier line).
            int line = document.GetLineAt(index);
            int lineStart = document.GetLineStartIndex(line);

            int depth = 0;
            for (int i = index - 1; i >= lineStart; i--)
            {
                char c = document.GetCharAt(i);
                if (c == ')' || c == ']' || c == '}') { depth++; continue; }
                if (c == '[' || c == '{')
                {
                    if (depth > 0) depth--;
                    continue;
                }
                if (c == '(')
                {
                    if (depth == 0) return i;
                    depth--;
                    continue;
                }
                if (c == ',' && depth == 0) argumentIndex++;
            }
            return -1;
        }

        /// <summary>
        /// The identifier immediately before <paramref name="open"/> (the called
        /// function / task name), or null when there is none.
        /// </summary>
        private static string? ReadCalleeName(IVerilogTextDocument document, int open)
        {
            int end = open - 1;
            while (end >= 0 && char.IsWhiteSpace(document.GetCharAt(end))) end--;
            if (end < 0) return null;
            if (!IsWordChar(document.GetCharAt(end))) return null;

            int start = end;
            while (start > 0 && IsWordChar(document.GetCharAt(start - 1))) start--;
            return document.CreateString(start, end - start + 1);
        }

        private static bool IsWordChar(char c) =>
            char.IsLetterOrDigit(c) || c == '_' || c == '$';

        /// <summary>
        /// The called function / task's port list, looked up in the scope around
        /// <paramref name="index"/> and then in the project's compilation units.
        /// </summary>
        private static IPortNameSpace? ResolvePortNameSpace(
            ParsedDocument parsedDocument,
            IVerilogSourceFile file,
            int index,
            string callee)
        {
            NameSpace? scope = parsedDocument.GetNameSpace(
                IndexReference.Create(parsedDocument.IndexReference, index));
            IPortNameSpace? found = scope?.GetNamedElementUpward(callee) as IPortNameSpace;
            if (found != null) return found;

            // A function declared at compilation-unit scope is registered in the
            // unit name space rather than reachable from the block.
            VerilogProjectSettings? settings = file.ProjectSettings;
            if (settings == null) return null;
            return settings.UnitNameSpace.Get(callee) as IPortNameSpace;
        }
    }
}
