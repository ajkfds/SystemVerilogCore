namespace SystemVerilogCore.Formatting
{
    /// <summary>
    /// One replacement in a document: <c>[Start, Start + Length)</c> becomes
    /// <see cref="NewText"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Offsets, not LSP ranges.</b> The formatter lives in the UI-free core, so
    /// it cannot name <c>TextEdit</c> or <c>Range</c>: those are the language
    /// server's wire types, and a core that references them drags the protocol
    /// into every host. The server converts with the same
    /// <c>ToLspRange</c> helper it uses for diagnostics, so there is one
    /// conversion, not one per feature.
    /// </para>
    /// <para>
    /// The offsets are absolute character offsets into the buffer that was
    /// formatted - the same units the parser's <c>IndexReference</c> uses, which
    /// is why no line table is involved here.
    /// </para>
    /// </remarks>
    public readonly struct FormatEdit
    {
        public FormatEdit(int start, int length, string newText)
        {
            Start = start;
            Length = length;
            NewText = newText ?? string.Empty;
        }

        /// <summary>Document-absolute start offset.</summary>
        public int Start { get; }

        /// <summary>How many characters the replacement covers.</summary>
        public int Length { get; }

        /// <summary>The replacement text.</summary>
        public string NewText { get; }

        /// <summary>Document-absolute end offset, exclusive.</summary>
        public int End => Start + Length;
    }
}
