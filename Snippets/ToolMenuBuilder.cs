using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Verilog;

namespace SystemVerilogCore.Snippets
{
    /// <summary>
    /// UI-free tool menu builder (the VS Code counterpart of the desktop
    /// editor's Shift+Space tool list).
    ///
    /// <para>
    /// The menu contents come from <see cref="ToolMenuCatalog"/>, so the editor
    /// and the extension share one list. This adds the part the editor cannot
    /// show: <b>whether a tool can run at the caret</b>. The desktop editor lists
    /// every tool unconditionally and the tool itself reports "the caret is not
    /// inside a module instantiation" when it cannot run; in VS Code the user
    /// picks from a QuickPick, so it is friendlier to grey the rows out up front
    /// and show the reason as the row's description.
    /// </para>
    ///
    /// <para>
    /// The enablement check reuses <see cref="SnippetProvider"/> (the same code
    /// that produces the text), so the menu and the tool can never disagree about
    /// whether a tool applies.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.ToolMenuAdapter</c>), so the language server
    /// had to reference the editor stack to answer <c>rtl/toolMenu</c>.
    /// </para>
    /// </summary>
    public static class ToolMenuBuilder
    {
        /// <summary>
        /// Asked for the availability of a row the host contributed (see
        /// <see cref="ToolMenuCatalog.Entry.ContributedByHost"/>).
        ///
        /// <para>
        /// <b>Why a hook and not an interface.</b> The host that contributed the
        /// row is the only one that can say whether it applies (it owns whatever
        /// the tool needs), but this assembly is the UI-free core and must not
        /// know the language server's types. The host installs one delegate at
        /// startup - the same shape as
        /// <see cref="Documents.HoverContent.RegisterProvider"/>.
        /// </para>
        ///
        /// <para>
        /// Returns why the row cannot run, or null when it can. A null hook means
        /// "no host can run contributed rows", so such a row is reported as
        /// unavailable rather than silently offered and failing on click.
        /// </para>
        /// </summary>
        public static Func<string, IVerilogSourceFile, int, int, int, string?>? ContributedToolReason
        {
            get;
            set;
        }

        /// <summary>One row of the menu: the catalog entry plus its availability.</summary>
        public sealed class ToolMenuEntry
        {
            /// <summary>Stable id (one of <see cref="ToolMenuCatalog.ToolId"/>).</summary>
            public string Id { get; init; } = string.Empty;

            /// <summary>Menu label.</summary>
            public string Label { get; init; } = string.Empty;

            /// <summary>One line explaining what the tool does.</summary>
            public string Detail { get; init; } = string.Empty;

            /// <summary><c>false</c> when the tool cannot run at the caret.</summary>
            public bool Enabled { get; init; }

            /// <summary>Why the tool cannot run (only set when disabled).</summary>
            public string? Reason { get; init; }

            /// <summary>
            /// The tool needs a window only the desktop editor owns, so a host
            /// such as VS Code can never run it. The client decides whether to
            /// hide or grey it out.
            /// </summary>
            public bool DesktopOnly { get; init; }

            /// <summary>
            /// <c>true</c> when a host contributed the row and therefore runs it
            /// itself. The client must send the id back to the host rather than
            /// to a built-in command.
            /// </summary>
            public bool ContributedByHost { get; init; }
        }

        /// <summary>Result of a tool menu request.</summary>
        public sealed class ToolMenuResult
        {
            /// <summary>Rows in menu order.</summary>
            public List<ToolMenuEntry> Entries { get; } = new();

            /// <summary>Why the menu is empty (only set when it is).</summary>
            public string? Message { get; set; }
        }

        /// <summary>
        /// Builds the menu for the caret at <paramref name="index"/>.
        /// <paramref name="selectionStart"/> / <paramref name="selectionEnd"/>
        /// decide whether the selection-based tools are enabled.
        /// </summary>
        public static ToolMenuResult Build(
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index,
            int selectionStart,
            int selectionEnd)
        {
            ToolMenuResult result = new ToolMenuResult();
            if (file == null || parsedDocument?.Root == null)
            {
                result.Message = "the file has not been parsed yet";
                return result;
            }

            bool hasSelection = selectionEnd > selectionStart;

            foreach (ToolMenuCatalog.Entry entry in ToolMenuCatalog.All)
            {
                // A row the host contributed is not ours to judge: the host
                // knows whether its own tool applies. Asking it here keeps the
                // menu and the execution in agreement (the same reason
                // ProbeSnippetReason asks SnippetProvider instead of guessing).
                string? reason = entry.ContributedByHost
                    ? GetContributedReason(
                        entry, file, index, hasSelection, selectionStart, selectionEnd)
                    : GetDisabledReason(
                        entry, file, parsedDocument, index, hasSelection, selectionStart, selectionEnd);

                result.Entries.Add(new ToolMenuEntry
                {
                    Id = entry.Id,
                    Label = entry.Label,
                    Detail = entry.Detail,
                    Enabled = reason == null,
                    Reason = reason,
                    DesktopOnly = entry.DesktopOnly,
                    ContributedByHost = entry.ContributedByHost,
                });
            }
            return result;
        }

        /// <summary>
        /// Asks the contributing host whether its row applies. A missing hook
        /// means no host can run contributed rows at all, so the row is reported
        /// as unavailable instead of being offered and failing when clicked.
        /// </summary>
        private static string? GetContributedReason(
            ToolMenuCatalog.Entry entry,
            IVerilogSourceFile file,
            int index,
            bool hasSelection,
            int selectionStart,
            int selectionEnd)
        {
            Func<string, IVerilogSourceFile, int, int, int, string?>? hook = ContributedToolReason;
            if (hook == null) return "no host can run this tool";

            try
            {
                return hook(entry.Id, file, index, selectionStart, selectionEnd);
            }
            catch (Exception)
            {
                // A host hook that throws must not take the whole menu down.
                return "the tool could not be checked";
            }
        }

        /// <summary>
        /// Returns why <paramref name="entry"/> cannot run at the caret, or null
        /// when it can.
        /// </summary>
        private static string? GetDisabledReason(
            ToolMenuCatalog.Entry entry,
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index,
            bool hasSelection,
            int selectionStart,
            int selectionEnd)
        {
            switch (entry.Id)
            {
                case ToolMenuCatalog.ToolId.AutoConnect:
                    // opens the port list of the instantiation under the caret
                    return SnippetProvider.HasModuleInstantiationAt(parsedDocument, index)
                        ? null
                        : "the caret is not inside a module instantiation";

                case ToolMenuCatalog.ToolId.ConnectionCheck:
                    // It runs on a signal, so it needs the caret to be on one.
                    // The trace itself is UI-free, so the row is available on
                    // every host (it used to be desktop-only).
                    return SnippetProvider.HasDataObjectAt(parsedDocument, index)
                        ? null
                        : "the caret is not on a signal";

                case ToolMenuCatalog.ToolId.ToUpper:
                case ToolMenuCatalog.ToolId.ToLower:
                    return hasSelection ? null : "select the text to transform first";

                case ToolMenuCatalog.ToolId.AlwaysFF:
                case ToolMenuCatalog.ToolId.AutoFormat:
                case ToolMenuCatalog.ToolId.ModuleInstance:
                case ToolMenuCatalog.ToolId.PortConnectionCreate:
                case ToolMenuCatalog.ToolId.PortInvert:
                case ToolMenuCatalog.ToolId.ModPort:
                    // ask the snippet code itself: the menu and the tool can
                    // never disagree about whether a row applies
                    return ProbeSnippetReason(
                        entry.Id, file, parsedDocument, index, selectionStart, selectionEnd);

                default:
                    return null;
            }
        }

        /// <summary>
        /// Asks <see cref="SnippetProvider"/> what it would produce for the tool.
        /// A message means the tool cannot run (the provider's messages are
        /// already user facing), an empty result without a message is treated as
        /// "nothing to do here" so the row is not offered either.
        /// </summary>
        private static string? ProbeSnippetReason(
            string toolId,
            IVerilogSourceFile file,
            ParsedDocument parsedDocument,
            int index,
            int selectionStart,
            int selectionEnd)
        {
            SnippetProvider.SnippetResult probe = SnippetProvider.GetSnippets(
                file, parsedDocument, index, toolId, null, selectionStart, selectionEnd);

            if (!string.IsNullOrEmpty(probe.Message)) return probe.Message;
            if (probe.Snippets.Count == 0 && probe.Candidates.Count == 0)
            {
                return "nothing to do at the caret";
            }
            return null;
        }
    }
}
