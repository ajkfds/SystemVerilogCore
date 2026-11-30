namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// An autocomplete candidate whose insertion text is a snippet, i.e. it
    /// differs from its label.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="VerilogAutocompleteCandidate"/> answers "insert the label", which
    /// is right for a keyword or a signal name but wrong for two kinds of
    /// candidate the parser produces:
    /// </para>
    /// <list type="bullet">
    /// <item>a module name, which expands to a whole instantiation
    /// (parameter overrides plus one named connection per port),</item>
    /// <item>a block keyword such as <c>begin</c>, which expands to its
    /// skeleton.</item>
    /// </list>
    /// <para>
    /// The expansion text is built by the UI-free snippet builders, so it lives
    /// here rather than in a host. The tab stops use VS Code's <c>${n}</c> syntax;
    /// a host that cannot insert snippets can still use <see cref="InsertText"/>
    /// as plain text (the placeholders are readable).
    /// </para>
    /// </remarks>
    public sealed class VerilogSnippetCandidate : IVerilogAutocompleteItem
    {
        public VerilogSnippetCandidate(
            string label,
            string insertText,
            SystemVerilogAutocompleteItemKind kind,
            byte colorIndex,
            string? iconPath = null)
        {
            Label = label;
            InsertText = insertText;
            Kind = kind;
            ColorIndex = colorIndex;
            IconPath = iconPath;
        }

        /// <inheritdoc />
        public string Label { get; }

        /// <inheritdoc />
        public string InsertText { get; }

        /// <inheritdoc />
        public byte ColorIndex { get; }

        /// <inheritdoc />
        public string? IconPath { get; }

        /// <inheritdoc />
        public SystemVerilogAutocompleteItemKind Kind { get; }
    }
}
