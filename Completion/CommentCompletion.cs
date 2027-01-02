using System;
using System.Collections.Generic;
using System.Linq;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;

namespace SystemVerilogCore.Completion
{
    /// <summary>
    /// Completion inside a comment: after an annotation command such as
    /// <c>@sync</c>, offer the names the annotation can take.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only after an annotation word.</b> A comment is prose; offering the
    /// project's signal names in the middle of a sentence would be noise, and it
    /// would fire on every keystroke because the client now requests completion
    /// inside comments at all (see the <c>editor.quickSuggestions</c> default in
    /// the extension). The trigger is therefore the annotation command itself:
    /// the caret must sit after <c>@sync</c> (or another command that takes a
    /// name) and before the comment ends.
    /// </para>
    /// <para>
    /// <b>Why this lives in Core.</b> Which words are commands, and which names a
    /// command accepts, are parser knowledge - the same tables the annotation
    /// parser reads (<see cref="AnnotationCommands"/>, the building block's
    /// named elements). A host that re-derived them would drift from the
    /// parser's opinion of what <c>@sync CLK</c> means.
    /// </para>
    /// </remarks>
    public static class CommentCompletion
    {
        /// <summary>
        /// The candidates at <paramref name="index"/>, or null when the caret is
        /// not in a comment or not after an annotation command.
        /// </summary>
        /// <remarks>
        /// Null (not an empty list) is the "not my case" answer, so the caller can
        /// fall back to the ordinary completion without having to tell "no
        /// candidates" from "not applicable".
        /// </remarks>
        public static IReadOnlyList<CompletionProvider.CompletionEntry>? GetItems(
            ParsedDocument parsedDocument,
            IVerilogTextDocument document,
            int index)
        {
            if (parsedDocument == null || document == null) return null;
            if (index < 0 || index > document.Length) return null;

            if (!TryGetCommentAt(document, index, out int commentStart, out int commentEnd)) return null;
            if (!TryGetAnnotationAt(document, commentStart, index, out string command, out int nameStart))
                return null;

            // Everything the caret has typed for this name so far, so the client
            // filters as usual and the server does not have to re-ask.
            string prefix = document.CreateString(nameStart, Math.Max(0, index - nameStart)).Trim();

            return BuildItems(parsedDocument, command, prefix);
        }

        /// <summary>
        /// Finds the comment that contains <paramref name="index"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Scans from the start of the line and tracks string literals, because
        /// <c>"http://x"</c> contains <c>//</c> that is not a comment. That is the
        /// only lexical state needed here: the caret is being typed into, so the
        /// text around it may be half-finished.
        /// </para>
        /// <para>
        /// A block comment (<c>/* */</c>) is followed back to its opener, and a
        /// line comment (<c>//</c>) runs to the end of the line. Anything else
        /// means "not in a comment", which is the caller's signal to use the
        /// ordinary completion.
        /// </para>
        /// </remarks>
        private static bool TryGetCommentAt(
            IVerilogTextDocument document, int index, out int commentStart, out int commentEnd)
        {
            commentStart = -1;
            commentEnd = -1;

            int line = document.GetLineAt(index);
            int lineStart = document.GetLineStartIndex(line);
            int lineEnd = lineStart + document.GetLineLength(line);

            bool inString = false;
            for (int i = lineStart; i < Math.Min(index, lineEnd); i++)
            {
                char ch = document.GetCharAt(i);
                if (inString)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"') { inString = true; continue; }

                if (ch == '/' && i + 1 < lineEnd && document.GetCharAt(i + 1) == '/')
                {
                    commentStart = i;
                    commentEnd = lineEnd;
                    return true;
                }
                if (ch == '/' && i + 1 < lineEnd && document.GetCharAt(i + 1) == '*')
                {
                    // A block comment that opens on this line: its end may be
                    // further down, but only the text up to the caret matters.
                    commentStart = i;
                    commentEnd = FindBlockCommentEnd(document, i + 2);
                    return true;
                }
                if (ch == '*' && i + 1 < lineEnd && document.GetCharAt(i + 1) == '/')
                {
                    // The caret is after a block comment that closed on this
                    // line: not in a comment.
                    return false;
                }
            }

            // No line comment opened before the caret on this line. It may still
            // be inside a block comment that opened on an earlier line.
            int open = FindOpenBlockComment(document, lineStart);
            if (open < 0) return false;
            commentStart = open;
            commentEnd = FindBlockCommentEnd(document, open + 2);
            return true;
        }

        /// <summary>
        /// Finds the annotation command the caret is typing the argument of.
        /// </summary>
        /// <param name="document">The buffer being edited.</param>
        /// <param name="commentStart">Where the enclosing comment starts.</param>
        /// <param name="index">The caret.</param>
        /// <param name="command">The command word, e.g. <c>@sync</c>.</param>
        /// <param name="nameStart">Where the argument the caret is typing begins.</param>
        /// <remarks>
        /// <para>
        /// <b>Only a command that takes names.</b> <c>@sync</c> is followed by
        /// signal names, so those are the candidates. The other commands
        /// (<c>@clock</c>, <c>@reset</c>, <c>@discard</c>, ...) either take a
        /// fixed word or nothing this host can suggest, and returning the whole
        /// project's names after them would be worse than returning nothing.
        /// </para>
        /// <para>
        /// <b>Which command is being typed.</b> The nearest command word before
        /// the caret inside the comment wins, and the argument must not already be
        /// closed by a separator (a space that starts a new word is fine - the
        /// caret is still in that word).
        /// </para>
        /// </remarks>
        private static bool TryGetAnnotationAt(
            IVerilogTextDocument document,
            int commentStart,
            int index,
            out string command,
            out int nameStart)
        {
            command = string.Empty;
            nameStart = index;

            int from = commentStart;
            // Skip the comment opener so "//" is not read as part of a word.
            if (from + 1 < document.Length && document.GetCharAt(from) == '/') from += 2;
            if (from > index) return false;

            string text = document.CreateString(from, index - from);

            int at = text.LastIndexOf('@');
            if (at < 0) return false;

            // The command word runs from '@' to the first separator.
            int after = at + 1;
            while (after < text.Length && IsWordChar(text[after])) after++;
            if (after == at + 1) return false;   // a bare '@' is not a command yet

            command = "@" + text.Substring(at + 1, after - at - 1);

            // The argument starts after the command and any whitespace / the
            // project's key-value delimiter.
            int start = after;
            while (start < text.Length && (text[start] == ' ' || text[start] == '\t' || text[start] == ':'))
            {
                start++;
            }
            nameStart = from + start;
            return true;
        }

        private static bool IsWordChar(char ch)
            => char.IsLetterOrDigit(ch) || ch == '_' || ch == '$';

        /// <summary>
        /// The names <paramref name="command"/> accepts, as completion entries.
        /// </summary>
        /// <remarks>
        /// <b>Where the names come from.</b> The same place the annotation parser
        /// looks: the enclosing building block's data objects. <c>@sync CLK</c>
        /// names a clock in scope, so offering the scope's signals is offering
        /// exactly what the parser would resolve. The fixed words
        /// (<c>clock</c> / <c>reset</c>) are added because <c>@sync</c> accepts
        /// them as roles rather than names.
        /// </remarks>
        private static IReadOnlyList<CompletionProvider.CompletionEntry> BuildItems(
            ParsedDocument parsedDocument,
            string command,
            string prefix)
        {
            List<CompletionProvider.CompletionEntry> items = new();

            // Only @sync takes a list of names today. Returning nothing for the
            // others is deliberate: a wrong suggestion is worse than none.
            AnnotationCommands commands = parsedDocument.Root?.File?.ProjectSettings?.AnnotationCommands
                ?? new AnnotationCommands();
            if (!string.Equals(command, commands.Synchronized, StringComparison.Ordinal)) return items;

            foreach (string role in new[] { "clock", "reset" })
            {
                if (!Matches(role, prefix)) continue;
                items.Add(new CompletionProvider.CompletionEntry
                {
                    Text = role,
                    Kind = 14,              // LSP CompletionItemKind.Keyword
                    Detail = "sync role",
                });
            }

            BuildingBlock? block = parsedDocument.Root?.BuildingBlocks.Values.FirstOrDefault();
            if (block != null)
            {
                foreach (INamedElement element in block.NamedElements.Values)
                {
                    if (element is not DataObject dataObject) continue;
                    string name = dataObject.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    if (!Matches(name, prefix)) continue;
                    items.Add(new CompletionProvider.CompletionEntry
                    {
                        Text = name,
                        Kind = 6,           // LSP CompletionItemKind.Variable
                        Detail = "signal",
                    });
                }
            }

            return items;
        }

        /// <summary>
        /// Whether <paramref name="name"/> is still a candidate for
        /// <paramref name="prefix"/>.
        /// </summary>
        /// <remarks>
        /// The client filters as the user types, but the server also filters so a
        /// host that does not re-filter gets the same list. Case-insensitive: a
        /// signal is spelled the same way regardless of how it was typed.
        /// </remarks>
        private static bool Matches(string name, string prefix)
            => prefix.Length == 0 || name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>End index of the block comment opened just before <paramref name="from"/>.</summary>
        private static int FindBlockCommentEnd(IVerilogTextDocument document, int from)
        {
            for (int i = from; i + 1 < document.Length; i++)
            {
                if (document.GetCharAt(i) == '*' && document.GetCharAt(i + 1) == '/') return i;
            }
            return document.Length;
        }

        /// <summary>
        /// Start of a block comment that is still open at <paramref name="before"/>,
        /// or -1.
        /// </summary>
        /// <remarks>
        /// Scans the document from the top: a block comment has no line-local
        /// marker, so there is nothing cheaper that is also correct. Completion
        /// runs on a keystroke, and this only runs when the line-local scan found
        /// no line comment, so the cost is bounded by the file size in the rare
        /// case of a multi-line comment.
        /// </remarks>
        private static int FindOpenBlockComment(IVerilogTextDocument document, int before)
        {
            int open = -1;
            bool inString = false;
            for (int i = 0; i < before; i++)
            {
                char ch = document.GetCharAt(i);
                if (inString)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"') { inString = true; continue; }
                if (ch == '/' && i + 1 < before && document.GetCharAt(i + 1) == '/')
                {
                    // skip the line comment
                    while (i < before && document.GetCharAt(i) != '\n') i++;
                    continue;
                }
                if (ch == '/' && i + 1 < before && document.GetCharAt(i + 1) == '*')
                {
                    open = i;
                    i += 2;
                    while (i + 1 < before
                        && !(document.GetCharAt(i) == '*' && document.GetCharAt(i + 1) == '/'))
                    {
                        i++;
                    }
                    if (i + 1 >= before) return open;   // still open
                    open = -1;
                    i++;
                    continue;
                }
            }
            return open;
        }
    }
}
