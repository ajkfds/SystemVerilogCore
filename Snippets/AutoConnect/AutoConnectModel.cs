using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Snippets.AutoConnect
{
    /// <summary>
    /// One port row of the auto-connect form: the port, its current
    /// connection (if any) and the signals the editor would offer as a
    /// replacement.
    ///
    /// <para>
    /// This is the UI-free description of what the desktop editor's
    /// <c>AutoConnectWindow</c> shows. The window itself only renders these rows;
    /// deciding which signal matches a port lives in
    /// <see cref="AutoConnectBuilder"/>, so the LSP host and the desktop editor
    /// share one implementation.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives under <c>Snippets</c>.</b> Auto-connect is one of the
    /// editor's tools, and every other tool lives in
    /// <see cref="SystemVerilogCore.Snippets"/> next to
    /// <see cref="SnippetProvider"/> / <see cref="SnippetFormBuilder"/>. Keeping
    /// it in a namespace of its own made it look like a separate subsystem, and
    /// the form builders that have to reach it (<see cref="SnippetFormBuilder"/>)
    /// had to spell <c>AutoConnect.AutoConnectBuilder</c> from inside the
    /// snippets namespace. It is a snippet, so it sits with the snippets; the
    /// type names are unchanged.
    /// </para>
    /// </summary>
    public sealed class AutoConnectPort
    {
        /// <summary>Port name as declared on the instantiated module.</summary>
        public string Name { get; init; } = "";

        /// <summary>
        /// The parser's coloured declaration of the port
        /// (<c>input [7:0] DATA_I</c>) as a UI node, or null.
        /// </summary>
        /// <remarks>
        /// Built once, here, from <c>Port.GetLabel()</c> - the same label the
        /// editor's hover renders - so the form shows what the parser resolved
        /// instead of re-deriving it from the name. The model is UI-free data
        /// already (it holds <c>UiSelectionRow</c>s one layer up), and
        /// <c>UiNode</c> is UI-free too, so this does not pull a toolkit in.
        /// </remarks>
        public Ui.UiNode? RichLabel { get; init; }

        /// <summary><c>input</c> / <c>output</c> / <c>inout</c> / <c>ref</c>.</summary>
        public string Direction { get; init; } = "";

        /// <summary>
        /// Port group name (the <c>// @group</c> annotation), or null. The
        /// editor prints a comment row whenever this changes.
        /// </summary>
        public string? PortGroup { get; init; }

        /// <summary>
        /// The connection currently written in the instantiation, or null when
        /// the port is not connected yet.
        /// </summary>
        public string? CurrentConnection { get; init; }

        /// <summary>
        /// Signals the editor offers for this port, best match first. The
        /// editor's rule is "a signal whose name equals the port name (or the
        /// port name without an <c>_I</c> / <c>_O</c> / <c>_IO</c> suffix)".
        /// </summary>
        public IReadOnlyList<string> Candidates { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Palette slot for the connection and the candidate, or null for the
        /// default foreground.
        /// </summary>
        /// <remarks>
        /// Both are references to a signal, so the parser's resolved colour (net /
        /// register / variable) is what the editor paints them with - the same
        /// reason the port's own label is coloured.
        /// </remarks>
        public SystemVerilogCore.Documents.VerilogColorType? ValueTone { get; init; }

        /// <summary>
        /// True when the port already has a connection and no better candidate
        /// exists, i.e. the row needs no user decision.
        /// </summary>
        public bool IsSettled { get; init; }

        /// <summary>
        /// True when <see cref="CurrentConnection"/> is not a plain signal name
        /// (a bit / part select such as <c>AAA[2:1]</c>, a concatenation,
        /// <c>~x</c>, ...).
        ///
        /// <para>
        /// The candidates are whole signal names, so replacing such a
        /// connection with <c>Candidates[0]</c> would silently drop the select.
        /// A host must keep the existing text for these rows unless the user
        /// explicitly picks a different connection: "accept" on an untouched
        /// row means "keep what is written".
        /// </para>
        /// </summary>
        public bool KeepsExistingConnection { get; init; }
    }

    /// <summary>
    /// The whole auto-connect form: the instantiated module, the instance name
    /// and one row per port.
    /// </summary>
    public sealed class AutoConnectModel
    {
        /// <summary>Instantiated module name (the type).</summary>
        public string ModuleName { get; init; } = "";

        /// <summary>Instance name written in the instantiation.</summary>
        public string InstanceName { get; init; } = "";

        /// <summary>One row per port, in declaration order.</summary>
        public IReadOnlyList<AutoConnectPort> Ports { get; init; } = Array.Empty<AutoConnectPort>();

        /// <summary>
        /// Why the form could not be built (caret not on an instantiation,
        /// module not resolved, ...). Null when <see cref="Ports"/> is usable.
        /// </summary>
        public string? Message { get; init; }
    }
}
