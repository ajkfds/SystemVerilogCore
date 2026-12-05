using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Verilog;

namespace SystemVerilogCore.Snippets
{
    /// <summary>
    /// UI-free entry point for snippet requests from hosts that cannot drive the
    /// editor's interactive snippets (the language server).
    ///
    /// <para>
    /// The snippet implementations live with the parser
    /// (<c>SystemVerilogCore.Snippets.*Builder</c>): <c>AlwaysFFSnippetBuilder</c>,
    /// <c>ModuleInstanceSnippetBuilder</c>, ... . The desktop editor's
    /// <c>InteractiveSnippet</c> subclasses delegate their <c>Build</c> to those,
    /// so the editor and the VS Code extension insert exactly the same text from
    /// one implementation. This class only <b>dispatches</b> a request by name
    /// and keeps the wire shape (<see cref="SnippetResult"/> /
    /// <see cref="SnippetEntry"/>) that the LSP layer serialises.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.SnippetAdapter</c>), so the language server
    /// had to reference the editor stack to serve <c>rtl/snippet</c>. The parse
    /// tree and the text generation are both UI-free, so nothing here needs a
    /// host type.
    /// </para>
    ///
    /// <para>
    /// The host is responsible only for the mechanical part: calling
    /// <c>TextEditor.insertSnippet</c> (or replacing a range) with the returned
    /// text. Interactive key handling is not reproduced; the tab stops give the
    /// same "jump between the fields" behaviour.
    /// </para>
    /// </summary>
    public static class SnippetProvider
    {
        /// <summary>
        /// Asked to build a snippet this assembly does not define, or null when
        /// the host does not own <c>name</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why a hook and not a registry.</b> The snippets above are the
        /// editor's own tools and must stay one implementation, so they are a
        /// plain switch. A host that wants to add a snippet of its own (a
        /// wrapper's C#, a plugin) cannot extend that switch - the core assembly
        /// does not know it. The host installs one delegate at startup and the
        /// switch falls through to it, which is the same shape as
        /// <see cref="Menus.NavigateNodeMenuBuilder.ContributedRowInvoker"/> and
        /// <see cref="Documents.HoverContent.RegisterProvider"/>.
        /// </para>
        /// <para>
        /// Returning null means "not mine", so the caller still reports
        /// <c>unknown snippet: &lt;name&gt;</c> - a host can add snippets, never
        /// redefine the built-in ones (the switch is tried first).
        /// </para>
        /// <para>
        /// The hook receives the same arguments as <see cref="GetSnippets"/>, so a
        /// contributed snippet has the full context (the file, the parse result,
        /// the caret and the selection) and builds its text with
        /// <see cref="SnippetTemplate"/> like the built-in ones.
        /// </para>
        /// </remarks>
        public static Func<
            IVerilogSourceFile,
            ParsedDocument,
            int,
            string,
            string?,
            int,
            int,
            SnippetResult?>? ContributedSnippetFactory { get; set; }

        /// <summary>One snippet the host can insert or apply as a replacement.</summary>
        public sealed class SnippetEntry
        {
            /// <summary>Human readable name (shown in the command palette / picker).</summary>
            public string Label { get; init; } = "";

            /// <summary>Short description of what the snippet does.</summary>
            public string? Detail { get; init; }

            /// <summary><c>insert</c> (at the caret) or <c>replace</c> (over a range).</summary>
            public string Kind { get; init; } = SnippetKind.Insert;

            /// <summary>Replacement range start (only meaningful for <c>replace</c>).</summary>
            public int Start { get; init; }

            /// <summary>Replacement range end, exclusive (only for <c>replace</c>).</summary>
            public int End { get; init; }

            /// <summary>VS Code snippet text (<c>${1:name}</c> tab stops).</summary>
            public string SnippetText { get; init; } = "";

            /// <summary>
            /// The same snippet as plain text with every field's default inlined.
            /// The desktop editor inserts this and highlights
            /// <see cref="Fields"/>; the VS Code extension inserts
            /// <see cref="SnippetText"/>. Both come from one
            /// <see cref="SnippetTemplate"/>, so they cannot drift.
            /// </summary>
            public string PlainText { get; init; } = "";

            /// <summary>
            /// Where the editable fields sit inside <see cref="PlainText"/>
            /// (empty for snippets without fields).
            /// </summary>
            public IReadOnlyList<SnippetField> Fields { get; init; } = Array.Empty<SnippetField>();

            /// <summary>
            /// <c>true</c> when the snippet has tab stops, i.e. the user is
            /// expected to fill something in.
            /// </summary>
            public bool HasFields => Fields.Count > 0;
        }

        /// <summary>Result of a snippet request.</summary>
        public sealed class SnippetResult
        {
            /// <summary>Snippets to apply (usually one).</summary>
            public List<SnippetEntry> Snippets { get; } = new();

            /// <summary>
            /// When the request needs a further choice (e.g. which module to
            /// instantiate), the candidate names. The host shows a picker and
            /// re-requests with the chosen name.
            /// </summary>
            public List<string> Candidates { get; } = new();

            /// <summary>Why nothing was produced (shown to the user).</summary>
            public string? Message { get; set; }
        }

        /// <summary>Snippet kinds understood by <see cref="GetSnippets"/>.</summary>
        public static class SnippetKind
        {
            /// <summary>Insert at the caret.</summary>
            public const string Insert = "insert";

            /// <summary>Replace the given range.</summary>
            public const string Replace = "replace";
        }

        /// <summary>
        /// Requested snippet names (the <c>kind</c> parameter). The values match
        /// <see cref="ToolMenuCatalog.ToolId"/> so the tool menu can probe the
        /// same snippets it offers.
        /// </summary>
        public static class SnippetName
        {
            /// <summary>An always block with the clock / reset from the ports.</summary>
            public const string AlwaysFF = "alwaysFF";

            /// <summary>Reformat the instantiation at the caret.</summary>
            public const string AutoFormat = "autoFormat";

            /// <summary>Insert a module instance (with or without a chosen module).</summary>
            public const string ModuleInstance = "moduleInstance";

            /// <summary>Fill the port connections of the instantiation at the caret.</summary>
            public const string PortConnectionCreate = "portConnectionCreate";

            /// <summary>Invert the direction / suffix of the selected ports.</summary>
            public const string PortInvert = "portInvert";

            /// <summary>Generate a modport from the enclosing interface.</summary>
            public const string ModPort = "modport";

            /// <summary>
            /// Trace where the signal at the caret is driven / read, across the
            /// hierarchy. Has a row form
            /// (<see cref="SnippetFormBuilder.FormKind.ConnectionCheck"/>) and no
            /// text: the result is a list you jump from, not an edit.
            /// </summary>
            public const string ConnectionCheck = "connectionCheck";
        }

        /// <summary>
        /// Dispatches the request to the snippet implementation.
        /// </summary>
        /// <param name="file">The file being edited (its parse result is used).</param>
        /// <param name="parsedDocument">Parse result of <paramref name="file"/>.</param>
        /// <param name="index">Caret offset in the document.</param>
        /// <param name="name">One of <see cref="SnippetName"/>.</param>
        /// <param name="argument">
        /// Extra argument: the module name for <c>moduleInstance</c> /
        /// <c>portConnectionCreate</c>. Ignored by the other snippets.
        /// </param>
        /// <param name="selectionStart">Selection start (for <c>portInvert</c>).</param>
        /// <param name="selectionEnd">Selection end, exclusive (for <c>portInvert</c>).</param>
        public static SnippetResult GetSnippets(
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index,
            string name,
            string? argument,
            int selectionStart,
            int selectionEnd)
        {
            SnippetResult result = new SnippetResult();

            // A name the core does not define may belong to the host. It is asked
            // FIRST, before the "has it been parsed" gate, because a contributed
            // snippet can be literal text (a file header) that needs no parse
            // result at all. A BUILT-IN name never reaches the host: the switch
            // below answers it, so a contributed name can never shadow one of the
            // editor's tools.
            if (!IsBuiltInName(name))
            {
                SnippetResult? contributed = TryContributed(
                    file, parsedDocument, index, name, argument, selectionStart, selectionEnd);
                if (contributed != null) return contributed;

                result.Message = "unknown snippet: " + name;
                return result;
            }

            if (file == null || parsedDocument == null)
            {
                result.Message = "the file has not been parsed yet";
                return result;
            }
            if (parsedDocument.Root == null)
            {
                result.Message = "the file has not been parsed yet";
                return result;
            }

            // A host may contribute a snippet the core does not define. It is
            // asked only AFTER the built-in switch below, so a host can add a
            // name but never redefine one of the editor's tools. The hook is
            // consulted only for an UNKNOWN name, which is why it lives in the
            // switch's default branch.

            switch (name)
            {
                case SnippetName.AlwaysFF:
                    AlwaysFFSnippetBuilder.Build(parsedDocument, index, result);
                    break;
                case SnippetName.AutoFormat:
                    AutoFormatSnippetBuilder.Build(parsedDocument, index, result);
                    break;
                case SnippetName.ModuleInstance:
                    ModuleInstanceSnippetBuilder.Build(file, parsedDocument, index, argument, result);
                    break;
                case SnippetName.PortConnectionCreate:
                    PortConnectionCreateSnippetBuilder.Build(parsedDocument, index, result);
                    break;
                case SnippetName.PortInvert:
                    PortInvertSnippetBuilder.Build(parsedDocument, selectionStart, selectionEnd, result);
                    break;
                case SnippetName.ModPort:
                    ModPortSnippetBuilder.Build(parsedDocument, index, result);
                    break;
                case SnippetName.ConnectionCheck:
                    // A form, not an edit: the host has to open the row list
                    // (rtl/ui/open with kind "snippetForm"), which is what the
                    // message says. Reaching here means a host asked for text.
                    result.Message = "connectionCheck opens a form; it does not insert text";
                    break;
                default:
                    // Unreachable: an unknown name was answered by the host hook
                    // (or reported) before the parse gate above.
                    result.Message = "unknown snippet: " + name;
                    break;
            }
            return result;
        }

        /// <summary>
        /// True when <paramref name="name"/> is one of the snippets this assembly
        /// defines, i.e. a name the host must not be asked about.
        /// </summary>
        private static bool IsBuiltInName(string name)
        {
            switch (name)
            {
                case SnippetName.AlwaysFF:
                case SnippetName.AutoFormat:
                case SnippetName.ModuleInstance:
                case SnippetName.PortConnectionCreate:
                case SnippetName.PortInvert:
                case SnippetName.ModPort:
                case SnippetName.ConnectionCheck:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Asks the host's <see cref="ContributedSnippetFactory"/>, or returns null
        /// when there is no hook or the host does not own <paramref name="name"/>.
        /// </summary>
        /// <remarks>
        /// A hook that throws must not take the whole request down: the caller then
        /// reports the ordinary "unknown snippet" message, which is also what a
        /// client sees when the server binary is older than the extension.
        /// </remarks>
        private static SnippetResult? TryContributed(
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index,
            string name,
            string? argument,
            int selectionStart,
            int selectionEnd)
        {
            Func<IVerilogSourceFile, ParsedDocument, int, string, string?, int, int, SnippetResult?>? hook =
                ContributedSnippetFactory;
            if (hook == null) return null;

            try
            {
                return hook(file, parsedDocument, index, name, argument, selectionStart, selectionEnd);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The snippet names the core defines, plus whatever a host contributed.
        /// Used by hosts that have to list them (a command palette, a settings
        /// validator) without hard-coding the list.
        /// </summary>
        public static IReadOnlyList<string> BuiltInSnippetNames { get; } = new[]
        {
            SnippetName.AlwaysFF,
            SnippetName.AutoFormat,
            SnippetName.ModuleInstance,
            SnippetName.PortConnectionCreate,
            SnippetName.PortInvert,
            SnippetName.ModPort,
            SnippetName.ConnectionCheck,
        };

        /// <summary>
        /// True when the caret sits on a module instantiation, i.e. the tools
        /// that rewrite an instantiation (autoFormat / portConnectionCreate /
        /// autoConnect) can run here. Used by <see cref="ToolMenuCatalog"/>'s
        /// adapter to decide whether a menu row is enabled; the lookup itself is
        /// the same one the snippets use, so the menu and the tools never
        /// disagree.
        /// </summary>
        public static bool HasModuleInstantiationAt(
            ParsedDocument parsedDocument,
            int index)
        {
            return SnippetBuilder.HasModuleInstantiationAt(parsedDocument, index);
        }

        /// <summary>
        /// True when the caret sits on a signal (a data object), i.e. the tools
        /// that trace a signal (connectionCheck) can run here.
        /// </summary>
        /// <remarks>
        /// Same rule as the tool itself: the probe asks the builder that produces
        /// the result, so the menu row and the tool can never disagree about
        /// whether the caret is on a signal.
        /// </remarks>
        public static bool HasDataObjectAt(ParsedDocument parsedDocument, int index)
        {
            if (parsedDocument?.Root == null) return false;
            ConnectionCheck.ConnectionCheckModel model =
                ConnectionCheck.ConnectionCheckBuilder.Build(parsedDocument, index);
            return model.SignalName.Length > 0;
        }
    }
}
