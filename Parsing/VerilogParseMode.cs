namespace SystemVerilogCore.Parsing
{
    /// <summary>
    /// Why a document is being parsed.
    ///
    /// <para>
    /// The parser changes behaviour per mode: a full load may defer work that an
    /// interactive edit needs immediately, and a single-building-block hierarchy
    /// parse only resolves the block it was asked about. The parser therefore
    /// has to know the mode, but it must not depend on the editor's
    /// <c>DocumentParser.ParseModeEnum</c>.
    /// </para>
    ///
    /// <para>
    /// The editor's enum keeps the same values and order, and
    /// <c>DocumentParser.ParseModeEnum</c> is now an alias of this type, so both
    /// hosts share one definition.
    /// </para>
    /// </summary>
    public enum VerilogParseMode
    {
        /// <summary>Full load parse of a file opened from disk.</summary>
        LoadParse,

        /// <summary>Background parse of a file the editor has not focused.</summary>
        BackgroundParse,

        /// <summary>Interactive parse while the user is editing.</summary>
        EditParse,

        /// <summary>Parse a single building block for the hierarchy view.</summary>
        SingleHierParse,

        /// <summary>
        /// Walk the whole instance hierarchy below one node.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The hierarchy view shows only names at first: a load parse stops at
        /// the building-block header, so a large workspace costs one header per
        /// file instead of one full body. The instances below a node are
        /// therefore unknown until something walks them.
        /// </para>
        /// <para>
        /// This mode is that walk: a full parse whose result is used to
        /// materialise the instance tree, run in the background after the user
        /// clicked a node. It is deliberately distinct from
        /// <see cref="EditParse"/> because the two have different lifetimes -
        /// the edit parse must finish before the click returns (the user sees
        /// its diagnostics), while the hierarchy walk may be cancelled the
        /// moment another one starts.
        /// </para>
        /// </remarks>
        HierarchyParse,
    }
}
