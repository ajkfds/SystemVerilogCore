using System;

namespace SystemVerilogCore.Formatting
{
    /// <summary>
    /// What the caller wants reformatted, and with which indent.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The indent is a string, not a (tabSize, insertSpaces) pair.</b> The text
    /// generators (<c>ModuleInstantiation.CreateString(indent, indentUnit)</c> and
    /// its Program / Interface / Udp siblings) already take the indent as text and
    /// deepen it by one unit. Keeping two numbers here would mean converting them
    /// back to text at every call site, and the call site that forgets is exactly
    /// the bug this type exists to prevent (the editor's request wrote a literal
    /// tab whatever the client asked for). <see cref="FromLsp"/> is the one place
    /// that folds the LSP pair into text.
    /// </para>
    /// <para>
    /// <b>Defaults reproduce the old behaviour.</b> An empty options object formats
    /// instantiations with tabs, which is what the server did when it ignored the
    /// request's options entirely. A host that passes nothing therefore sees no
    /// change, and a test that fails means the default moved.
    /// </para>
    /// </remarks>
    public sealed class FormatOptions
    {
        /// <summary>One level of indentation. Defaults to a single tab.</summary>
        public string IndentUnit { get; init; } = "\t";

        /// <summary>
        /// The line ending to write. Null means "whatever the document already
        /// uses".
        /// </summary>
        /// <remarks>
        /// Which line ending a file has is a fact about the file, not a decision
        /// the server should make. Null lets the formatter read it from the
        /// buffer, so a CRLF document stays CRLF and an LF document is never
        /// given CRLF lines. <c>InterfaceInstance</c> used to write CRLF
        /// unconditionally, which is how a mixed-ending edit reached the user's
        /// document in the first place.
        /// </remarks>
        public string? NewLine { get; init; }

        /// <summary>
        /// Which constructs to reformat. Defaults to instantiations, i.e. the
        /// scope the server has always covered.
        /// </summary>
        public FormatTargets Targets { get; init; } = FormatTargets.Instantiations;

        /// <summary>
        /// Builds the options from an LSP <c>FormattingOptions</c> pair.
        /// </summary>
        /// <param name="tabSize">
        /// The client's tab width. Only used when <paramref name="insertSpaces"/>
        /// is true; when tabs are used the width is the editor's business.
        /// </param>
        /// <param name="insertSpaces">
        /// True when the client indents with spaces. Defaults to false (tabs) so a
        /// caller that omits the property keeps the previous behaviour.
        /// </param>
        public static FormatOptions FromLsp(int tabSize, bool insertSpaces)
        {
            if (tabSize < 1) tabSize = 1;
            return new FormatOptions
            {
                IndentUnit = insertSpaces ? new string(' ', tabSize) : "\t",
            };
        }
    }

    /// <summary>
    /// The kinds of construct the formatter can rewrite.
    /// </summary>
    /// <remarks>
    /// Flags rather than an enum of "the request kind": <c>formatting</c> and
    /// <c>rangeFormatting</c> run the same engine and differ only in the range, so
    /// "which request" is not the axis that decides what gets rewritten. The
    /// members that are not implemented yet are declared anyway, because a host
    /// that asks for them must get "nothing" rather than "the instantiations I did
    /// not ask for".
    /// </remarks>
    [Flags]
    public enum FormatTargets
    {
        None = 0,

        /// <summary>Module / program / interface / UDP instantiations.</summary>
        Instantiations = 1,

        /// <summary>Port declaration columns. Not implemented yet.</summary>
        PortDeclarations = 2,

        /// <summary>Statement bodies (<c>begin</c> / <c>end</c>). Not implemented yet.</summary>
        Statements = 4,
    }
}
