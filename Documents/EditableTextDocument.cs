using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// An editable, string-backed document that implements the parser's document
    /// contract and keeps what the parser writes into it.
    ///
    /// <para>
    /// <b>Why this exists.</b> <see cref="PlainTextDocument"/> is deliberately
    /// throw-away: the parser tokenises a slice, a hint line or a macro body,
    /// reads the result and discards the buffer, so its write methods are no-ops.
    /// A host that OWNS a buffer needs the opposite: the colour spans, the fold
    /// regions and the document version are part of its state and outlive one
    /// parse. This type is that buffer.
    /// </para>
    ///
    /// <para>
    /// <b>Why it lives here.</b> It is plain data over a string - no UI toolkit,
    /// no host type - and both hosts need it (the language server parses its
    /// in-memory files with it, and a host that edits text has the same
    /// requirements). Keeping it in the contract assembly is what lets the data
    /// layer hold the buffer instead of borrowing the editor's document.
    /// </para>
    ///
    /// <para>
    /// <b>Version.</b> A host passes the client's document version
    /// (<c>didChange</c>) so readers can tell a cached parse result from a stale
    /// one. A buffer replaced without a version carries the previous one forward
    /// rather than restarting, because a reset would make an edited file look
    /// unchanged.
    /// </para>
    /// </summary>
    public sealed class EditableTextDocument : IVerilogTextDocument
    {
        private string text;
        private int[] lineStarts;

        /// <summary>Creates a buffer over <paramref name="text"/> at version 1.</summary>
        public EditableTextDocument(string text)
            : this(text, 1, null)
        {
        }

        /// <summary>Creates a buffer over <paramref name="text"/> stamped with <paramref name="version"/>.</summary>
        public EditableTextDocument(string text, ulong version)
            : this(text, version, null)
        {
        }

        /// <summary>
        /// Creates a buffer over <paramref name="text"/> that reports
        /// <paramref name="file"/> as its owner.
        /// </summary>
        /// <param name="file">
        /// The file the buffer belongs to. A parse drops a message when the buffer
        /// belongs to no file (there would be nothing to attach it to), so a host
        /// that parses in memory has to hand its file here for the diagnostics to
        /// survive.
        /// </param>
        public EditableTextDocument(string text, ulong version, IVerilogDocumentFile? file)
        {
            this.text = text ?? string.Empty;
            lineStarts = ComputeLineStarts(this.text);
            Version = version == 0 ? 1 : version;
            File = file;
        }

        /// <summary>Length of the text.</summary>
        public int Length => text.Length;

        /// <summary>Number of lines (a trailing newline starts a last, empty line).</summary>
        public int LineCount => lineStarts.Length;

        /// <summary>
        /// The document version this buffer reports. Set from the client's
        /// <c>didChange</c> version so cached parse results can be validated
        /// against it.
        /// </summary>
        public ulong Version { get; private set; }

        /// <summary>
        /// The file this buffer belongs to, so a parse can attach diagnostics to
        /// it. Null when the buffer is not owned by a file.
        /// </summary>
        public IVerilogDocumentFile? File { get; set; }

        // ---- what the parser writes ------------------------------------------

        /// <summary>
        /// Colour spans, in document order, as (index, length, palette). The
        /// parser appends here while tokenising; a host reads them back to render
        /// (the language server turns them into semantic tokens).
        /// </summary>
        public List<VerilogColorSpan> Colors { get; } = new();

        /// <summary>
        /// Drops everything the parser wrote, so a RE-parse starts from a clean
        /// table.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Required, not tidiness.</b> Both lists are append-only while a parse
        /// runs, so re-parsing into the same buffer stacked the new spans ON TOP
        /// of the previous ones. Measured on one file declaring modA/modB/modC:
        /// clicking the instances in turn produced 72 → 111 → 150 colour spans
        /// (28 → 56 → 84 of them inactive), and after the second click EVERY
        /// module was grey - including the one just selected - because the first
        /// click's "modA is inactive" span was still there.
        /// </para>
        /// <para>
        /// The fold regions accumulated the same way (6 → 9 → 12), so a re-parsed
        /// file grew a duplicate fold arrow per click.
        /// </para>
        /// </remarks>
        public void ResetParserOutput()
        {
            Colors.Clear();
            FoldRegions.Clear();
        }

        /// <summary>
        /// Fold regions the parser recorded on this buffer.
        /// </summary>
        public List<VerilogFoldRegion> FoldRegions { get; } = new();

        void IVerilogTextDocument.SetColorAt(int index, byte colorIndex, int length)
        {
            if (length <= 0) return;
            Colors.Add(new VerilogColorSpan(index, length, colorIndex));
        }

        /// <summary>
        /// No-op: a host reports diagnostics from the parse result rather than
        /// from marks painted into the buffer.
        /// </summary>
        void IVerilogTextDocument.SetMarkAt(int index, int length, byte markIndex)
        {
        }

        void IVerilogTextDocument.AppendBlock(int startIndex, int lastIndex) =>
            FoldRegions.Add(new VerilogFoldRegion(startIndex, lastIndex, null));

        void IVerilogTextDocument.AppendBlock(
            int startIndex, int lastIndex, string name, bool defaultClose) =>
            FoldRegions.Add(new VerilogFoldRegion(startIndex, lastIndex, name));

        IReadOnlyList<VerilogColorSpan> IVerilogTextDocument.GetColorSpans() => Colors;

        IReadOnlyList<VerilogFoldRegion> IVerilogTextDocument.GetFoldRegions() => FoldRegions;

        // ---- text ------------------------------------------------------------

        string IVerilogTextDocument.CreateString() => text;

        string IVerilogTextDocument.CreateString(int startIndex, int length) =>
            GetText(startIndex, length);

        int IVerilogTextDocument.GetLineLength(int line) => GetLineText(line).Length;

        /// <summary>
        /// A fresh buffer with the same text; colours are not carried over.
        /// </summary>
        /// <remarks>
        /// The parser snapshots a document before tokenising an <c>include</c>, so
        /// the snapshot must not share the colour list with the live buffer.
        /// </remarks>
        IVerilogTextDocument IVerilogTextDocument.CreateSnapshot() =>
            new EditableTextDocument(text, Version);

        /// <summary>The whole text.</summary>
        public string GetText() => text;

        /// <summary>The text between <paramref name="startIndex"/> and <paramref name="length"/>.</summary>
        public string GetText(int startIndex, int length)
        {
            if (startIndex < 0) startIndex = 0;
            if (startIndex >= text.Length) return string.Empty;
            if (startIndex + length > text.Length) length = text.Length - startIndex;
            return text.Substring(startIndex, length);
        }

        /// <summary>The character at <paramref name="index"/>, or '\0' when out of range.</summary>
        public char GetCharAt(int index) => index < 0 || index >= text.Length ? '\0' : text[index];

        /// <summary>
        /// The text of <paramref name="line"/> (0-based) without its line ending.
        /// </summary>
        public string GetLineText(int line)
        {
            if (line < 0 || line >= lineStarts.Length) return string.Empty;
            int start = lineStarts[line];
            int end = line + 1 < lineStarts.Length ? lineStarts[line + 1] : text.Length;
            while (end > start && (text[end - 1] == '\n' || text[end - 1] == '\r'))
            {
                end--;
            }
            return text.Substring(start, end - start);
        }

        /// <summary>The 0-based line containing <paramref name="index"/>.</summary>
        public int GetLineAt(int index)
        {
            if (lineStarts.Length == 0) return 0;
            int lo = 0, hi = lineStarts.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (lineStarts[mid] <= index) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>The index where <paramref name="line"/> (0-based) starts.</summary>
        public int GetLineStartIndex(int line)
        {
            if (line < 0) return 0;
            if (line >= lineStarts.Length) return text.Length;
            return lineStarts[line];
        }

        /// <summary>Length of <paramref name="line"/> (0-based), without its line ending.</summary>
        public int GetLineLength(int line) => GetLineText(line).Length;

        /// <summary>
        /// The word around <paramref name="index"/>, or false when the character
        /// there is not part of a word.
        /// </summary>
        public bool TryGetWord(int index, out int wordStart, out int wordLength)
        {
            wordStart = 0;
            wordLength = 0;
            if (index < 0 || index >= text.Length) return false;
            if (!IsWordChar(text[index])) return false;

            int start = index;
            while (start > 0 && IsWordChar(text[start - 1])) start--;
            int end = index;
            while (end < text.Length && IsWordChar(text[end])) end++;
            wordStart = start;
            wordLength = end - start;
            return true;
        }

        private static bool IsWordChar(char c) =>
            char.IsLetterOrDigit(c) || c == '_' || c == '$';

        private static int[] ComputeLineStarts(string text)
        {
            if (text.Length == 0) return new[] { 0 };
            int count = 1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n') count++;
            }
            int[] starts = new int[count];
            starts[0] = 0;
            int index = 1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n' && index < count) starts[index++] = i + 1;
            }
            return starts;
        }
    }
}
