namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// An autocomplete candidate the parser (or a snippet builder) produces.
    ///
    /// <para>
    /// The parser builds completion candidates as it walks the tree (keywords,
    /// macros, system tasks / functions, declared elements, members). Those
    /// candidates used to be the editor's <c>AutoCompleteItem</c>, which is why
    /// the completion path kept a reference to the editor assembly. This type
    /// carries exactly the data the parser decides - label, palette index, icon
    /// path and kind - so a host can wrap it in its own presentation type.
    /// </para>
    ///
    /// <para>
    /// <b>One type, two shapes.</b> Most candidates insert their own label (a
    /// keyword, a signal name). Two kinds do not: a module name expands to a
    /// whole instantiation (parameter overrides plus one named connection per
    /// port), and a block keyword such as <c>begin</c> expands to its skeleton.
    /// Those carry <see cref="InsertText"/> explicitly and report
    /// <see cref="IsSnippet"/> = true, which is the only difference - so there
    /// is one class with an optional expansion rather than two classes and an
    /// interface (which is what this used to be:
    /// <c>IVerilogAutocompleteItem</c> + <c>VerilogAutocompleteCandidate</c> +
    /// <c>VerilogSnippetCandidate</c>).
    /// </para>
    ///
    /// <para>
    /// The expansion text is built by the UI-free snippet builders. The tab
    /// stops use VS Code's <c>${n}</c> syntax; a host that cannot insert
    /// snippets can still use <see cref="InsertText"/> as plain text (the
    /// placeholders are readable).
    /// </para>
    /// </summary>
    public sealed class VerilogAutocompleteCandidate
    {
        public VerilogAutocompleteCandidate(
            string label,
            byte colorIndex,
            SystemVerilogAutocompleteItemKind kind,
            string? iconPath = null,
            string? insertText = null)
        {
            Label = label;
            ColorIndex = colorIndex;
            Kind = kind;
            IconPath = iconPath;
            InsertText = insertText ?? label;
        }

        /// <summary>Text shown in the candidate list.</summary>
        public string Label { get; }

        /// <summary>
        /// Text to insert when the candidate is accepted.
        ///
        /// <para>
        /// Usually the same as <see cref="Label"/>, but not always: see the
        /// class remarks. Keeping the two separate means a host can insert the
        /// right text without re-deriving it from the label.
        /// </para>
        /// </summary>
        public string InsertText { get; }

        /// <summary>
        /// True when <see cref="InsertText"/> differs from <see cref="Label"/>,
        /// i.e. the insertion is a snippet body rather than the label itself.
        ///
        /// <para>
        /// A host maps this to its own insertion format (the language server
        /// sets LSP <c>InsertTextFormat.Snippet</c>). It is derived, not stored,
        /// so the two values cannot disagree.
        /// </para>
        /// </summary>
        public bool IsSnippet => !string.Equals(InsertText, Label, System.StringComparison.Ordinal);

        /// <summary>Palette index for the label colour.</summary>
        public byte ColorIndex { get; }

        /// <summary>Optional icon asset path (host-specific), or null.</summary>
        public string? IconPath { get; }

        /// <summary>
        /// What kind of thing the candidate names (keyword, variable, module,
        /// ...).
        ///
        /// <para>
        /// Hosts need this to pick their own presentation - the language server
        /// maps it to an LSP <c>CompletionItemKind</c>, a rich host to its popup
        /// icon. Keeping it here means neither has to infer the kind from the
        /// label.
        /// </para>
        /// </summary>
        public SystemVerilogAutocompleteItemKind Kind { get; }
    }
}
