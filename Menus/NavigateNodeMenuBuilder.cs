using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Menus
{
    /// <summary>
    /// UI-free builder / runner for the navigate-node menu (the desktop editor's
    /// NavigatePanel right-click menu and the VS Code "RTL Hierarchy" node menu).
    ///
    /// <para>
    /// The rows come from <see cref="HierarchyMenuCatalog"/>, so the list lives on
    /// the C# side. This adds the two things a static <c>package.json</c> menu
    /// cannot express: <b>which rows apply to the selected node</b> and <b>what
    /// each row produces</b>. Both hosts call the same two methods and only differ
    /// in how they render a row and how they perform the resulting file-system /
    /// clipboard operation.
    /// </para>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.NavigateNodeMenuAdapter</c>), so the language
    /// server had to reference the editor stack to build a node menu. Nothing here
    /// needs a UI: the results are plain data (text to display, text to copy, a
    /// path to reveal, a client operation).
    /// </para>
    ///
    /// <para>
    /// One row needs a host: the simulation file list walks the item tree, which
    /// only the host that owns it can do. It is produced through
    /// <see cref="NavigateNodeMenuContext.SimulationSetupText"/> and the row
    /// reports itself as unavailable when no host supplied it.
    /// </para>
    /// </summary>
    public static class NavigateNodeMenuBuilder
    {
        /// <summary>
        /// Asked whether a row the host contributed applies to a node (see
        /// <see cref="HierarchyMenuCatalog.Entry.ContributedByHost"/>), or null
        /// when the row is available.
        ///
        /// <para>
        /// <b>Why a hook and not an interface.</b> The host that contributed the
        /// row is the only one that can judge it, but this assembly is the
        /// UI-free core and must not know the language server's types. The host
        /// installs one delegate at startup - the same shape as
        /// <see cref="Snippets.ToolMenuBuilder.ContributedToolReason"/> and
        /// <see cref="Documents.HoverContent.RegisterProvider"/>.
        /// </para>
        ///
        /// <para>
        /// A null hook means no host can run contributed rows, so they are
        /// reported as unavailable rather than offered and failing on click.
        /// </para>
        /// </summary>
        public static Func<string, NavigateNodeMenuContext, string?>? ContributedRowReason { get; set; }

        /// <summary>
        /// Runs a row the host contributed, or null when the id is not the
        /// host's.
        /// </summary>
        /// <remarks>
        /// The hook returns the host's result; <see cref="Invoke"/> falls back to
        /// its own logic when it returns null, so a host can only ever add
        /// behaviour.
        /// </remarks>
        public static Func<string, NavigateNodeMenuContext, string?, InvokeResult?>? ContributedRowInvoker
        {
            get;
            set;
        }

        /// <summary>
        /// Runs the whole-design hierarchy walk for a host, or null when no host
        /// asked for one.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why this is here and not on the context.</b> A context describes ONE
        /// node; the analysis is a session-wide operation that the host may want
        /// from several rows (a simulator run, a file-list writer, a lint pass).
        /// Installing it once at startup is the same shape as
        /// <see cref="ContributedRowInvoker"/>, and it means the row's own code
        /// stays a plain call.
        /// </para>
        /// <para>
        /// <b>The host does not walk.</b> The hook is implemented by the language
        /// server over its own walk, so a host's row and the built-in Simulation
        /// Setup row run one traversal. Both types live in this assembly
        /// (<see cref="Data.HierarchyAnalysisRequest"/> /
        /// <see cref="Data.HierarchyAnalysisResult"/>) because they are plain
        /// data: the request describes a node, the result describes a pass.
        /// </para>
        /// </remarks>
        public static Func<
            Data.HierarchyAnalysisRequest,
            Data.HierarchyAnalysisResult?>? HierarchyAnalysisRequested { get; set; }

        /// <summary>One row of the menu, with its availability.</summary>
        public sealed class MenuEntry
        {
            /// <summary>Stable id (one of <see cref="HierarchyMenuCatalog.MenuId"/>).</summary>
            public string Id { get; init; } = string.Empty;

            /// <summary>
            /// Menu label, exactly as the catalog declares it ("Folder",
            /// "Copy Path"). A host that renders nesting itself (the editor nests
            /// MenuItems, VS Code renders a flyout from package.json) must use this
            /// one: prefixing the parent here made the desktop menu read
            /// "Add › Folder" even though it already shows the row inside an "Add"
            /// submenu.
            /// </summary>
            public string Label { get; init; } = string.Empty;

            /// <summary>
            /// Label for a <b>flat</b> list, where nesting cannot be drawn: a
            /// nested row is prefixed with its parent's label ("Add › Folder").
            /// Only the QuickPick fallback uses this.
            /// </summary>
            public string FlatLabel { get; init; } = string.Empty;

            /// <summary>One line explaining what the entry does.</summary>
            public string Detail { get; init; } = string.Empty;

            /// <summary><c>false</c> when the entry cannot run for this node.</summary>
            public bool Enabled { get; init; }

            /// <summary>Why the entry cannot run (only set when disabled).</summary>
            public string? Reason { get; init; }

            /// <summary>Ordering group (see <see cref="HierarchyMenuCatalog.Entry.Group"/>).</summary>
            public int Group { get; init; }

            /// <summary>Parent submenu id, or null for a top-level row.</summary>
            public string? ParentId { get; init; }

            /// <summary>True when the row only groups its children.</summary>
            public bool IsSubmenu { get; init; }

            /// <summary>Icon asset path (desktop menu); null when the row has none.</summary>
            public string? IconPath { get; init; }

            /// <summary>Icon colour as <c>0xAARRGGBB</c>.</summary>
            public uint IconColor { get; init; }

            /// <summary>
            /// Icon the VS Code client can draw: an icon name under the
            /// extension's <c>icons/</c> folder, or a <c>$(...)</c> codicon.
            /// Null when the row has none.
            /// </summary>
            public string? VsCodeIcon { get; init; }

            /// <summary>
            /// The row needs a window only the desktop editor owns, so an LSP host
            /// can never run it. Declared through
            /// <see cref="HierarchyMenuCatalog.Entry.Hosts"/>, so a VS Code build
            /// does not normally see these rows at all; kept on the wire for
            /// clients that ask for them anyway.
            /// </summary>
            public bool DesktopOnly { get; init; }

            /// <summary>
            /// <c>true</c> when a host contributed the row and therefore runs it
            /// itself. The client must send the id back to that host rather than
            /// to a built-in command.
            /// </summary>
            public bool ContributedByHost { get; init; }
        }

        /// <summary>The menu for one node.</summary>
        public sealed class MenuResult
        {
            /// <summary>Rows, already filtered to the ones that apply to the node.</summary>
            public List<MenuEntry> Entries { get; } = new();

            /// <summary>Why the menu is empty (only set when it is).</summary>
            public string? Message { get; set; }
        }

        /// <summary>
        /// A file-system / clipboard operation the host performs. The catalog
        /// decides <b>what</b> to do and <b>where</b>; the host only executes it,
        /// because VS Code has to go through <c>vscode.workspace.fs</c> (remote and
        /// virtual file systems, watcher integration) while the editor uses
        /// <c>System.IO</c>.
        /// </summary>
        public sealed class ClientOperation
        {
            /// <summary>
            /// <c>"createFolder"</c> / <c>"createFile"</c> / <c>"delete"</c> /
            /// <c>"reveal"</c>.
            /// </summary>
            public string Kind { get; init; } = string.Empty;

            /// <summary>Absolute path the operation acts on.</summary>
            public string? Path { get; init; }

            /// <summary>Initial content for <c>createFile</c>.</summary>
            public string? Content { get; init; }

            /// <summary>Delete directories recursively.</summary>
            public bool Recursive { get; init; }
        }

        /// <summary>What running an entry produced.</summary>
        public sealed class InvokeResult
        {
            /// <summary>Title for the client's dialog.</summary>
            public string Title { get; set; } = string.Empty;

            /// <summary>Body text (may be multi-line; the client only displays it).</summary>
            public string Text { get; set; } = string.Empty;

            /// <summary>
            /// A server-described form the client opens instead of showing
            /// <see cref="Text"/>, or null when the row answers with text.
            /// </summary>
            /// <remarks>
            /// <para>
            /// This is the same mechanism the auto-connect snippet uses
            /// (<see cref="Ui.UiSelectionForm"/> + <c>rtl/ui/open</c>), reused so a
            /// menu row does not need a presentation of its own: the client sends
            /// the kind back to <c>rtl/ui/open</c> and renders whatever rows the
            /// server describes, exactly as it does for auto-connect and the
            /// port-connection form.
            /// </para>
            /// <para>
            /// The row still names <see cref="Title"/> so a host that cannot open
            /// forms has something to show; <see cref="Text"/> stays empty for
            /// these rows, which is what tells the client "open a form" rather than
            /// "show a document".
            /// </para>
            /// </remarks>
            public string? FormKind { get; set; }

            /// <summary>Clipboard text, when the entry copies something.</summary>
            public string? ClipboardText { get; set; }

            /// <summary>Why the entry could not run.</summary>
            public string? Message { get; set; }

            /// <summary>
            /// Set when the entry needs a value from the user (a new folder name,
            /// a new file name, a new module name). The host shows an input box
            /// and calls <see cref="Invoke"/> again with
            /// <see cref="PromptArgument"/> as the <c>argument</c>.
            /// </summary>
            public string? Prompt { get; set; }

            /// <summary>The file-system operation the host should perform.</summary>
            public ClientOperation? Operation { get; set; }
        }

        /// <summary>
        /// Builds the menu for a node.
        /// </summary>
        /// <param name="context">The node (kind + paths + file).</param>
        /// <param name="host">
        /// Which host is asking. Rows declared for the other host are skipped, so
        /// "Run Simulation" never shows up in VS Code and "Reveal in Editor" never
        /// shows up in the editor.
        /// </param>
        public static MenuResult Build(NavigateNodeMenuContext context, HierarchyMenuCatalog.Hosts host)
        {
            MenuResult result = new MenuResult();
            if (context == null)
            {
                result.Message = "no node given";
                return result;
            }

            HierarchyMenuCatalog.AppliesTo target = context.Kind;
            if (target == HierarchyMenuCatalog.AppliesTo.None)
            {
                result.Message = "no menu for this node";
                return result;
            }

            // Rows arrive as a tree, flattened depth-first with ParentId filled
            // in. The editor re-nests them by ParentId (its ContextMenu is
            // rebuilt per node) and the VS Code manifest turns each grouping row
            // into a flyout, so both hosts get the same shape from one walk.
            foreach (HierarchyMenuCatalog.Entry entry in HierarchyMenuCatalog.All)
            {
                if ((entry.Hosts & host) == 0) continue;
                if ((entry.Targets & target) == 0) continue;

                // A row can be unavailable right now (a plugin that owns the
                // action is not loaded). A grouping row inherits that from its
                // children: showing an empty submenu is worse than hiding it.
                if (!IsOffered(entry, host, target)) continue;

                string? reason = entry.IsSubmenu ? null : GetReason(entry, context);
                result.Entries.Add(new MenuEntry
                {
                    Id = entry.Id,
                    Label = entry.Label,
                    FlatLabel = BuildQuickPickLabel(entry),
                    Detail = entry.Detail,
                    Enabled = reason == null,
                    Reason = reason,
                    Group = entry.Group,
                    ParentId = HierarchyMenuCatalog.ParentOf(entry.Id)?.Id,
                    IsSubmenu = entry.IsSubmenu,
                    IconPath = entry.IconPath,
                    IconColor = entry.IconColor,
                    VsCodeIcon = entry.VsCodeIcon,
                    DesktopOnly = (entry.Hosts & HierarchyMenuCatalog.Hosts.VsCode) == 0,
                    ContributedByHost = entry.ContributedByHost,
                });
            }
            return result;
        }

        /// <summary>
        /// Whether the row should be listed at all: its host and node filters
        /// pass, and it is available right now.
        /// </summary>
        /// <remarks>
        /// A grouping row is offered when at least one of its children is, so an
        /// "Add" submenu never opens onto nothing. The host / target filters are
        /// re-applied to the children because a child can be narrower than its
        /// parent (a submenu offered for files and folders with a child that
        /// only makes sense for folders).
        /// </remarks>
        private static bool IsOffered(
            HierarchyMenuCatalog.Entry entry,
            HierarchyMenuCatalog.Hosts host,
            HierarchyMenuCatalog.AppliesTo target)
        {
            if ((entry.Hosts & host) == 0) return false;
            if ((entry.Targets & target) == 0) return false;
            if (!entry.IsAvailable()) return false;

            if (!entry.IsSubmenu) return true;

            foreach (HierarchyMenuCatalog.Entry child in HierarchyMenuCatalog.Children(entry))
            {
                if (IsOffered(child, host, target)) return true;
            }
            return false;
        }

        /// <summary>
        /// Label shown in a flat list (<see cref="MenuEntry.FlatLabel"/>). A
        /// nested row is prefixed with its parent's label, because a QuickPick
        /// has no other way to show the hierarchy the native menu renders as a
        /// submenu. <see cref="MenuEntry.Label"/> stays unprefixed for hosts
        /// that nest for real.
        /// </summary>
        private static string BuildQuickPickLabel(HierarchyMenuCatalog.Entry entry)
        {
            HierarchyMenuCatalog.Entry? parent = HierarchyMenuCatalog.ParentOf(entry.Id);
            return parent == null ? entry.Label : parent.Label + " › " + entry.Label;
        }

        /// <summary>
        /// Returns why <paramref name="entry"/> cannot run for the node, or null
        /// when it can.
        /// </summary>
        /// <remarks>
        /// A row the host contributed is not ours to judge - the host knows what
        /// its own row needs - so it is asked first. Everything else falls
        /// through to <see cref="GetDisabledReason"/>.
        /// </remarks>
        private static string? GetReason(
            HierarchyMenuCatalog.Entry entry,
            NavigateNodeMenuContext context)
        {
            if (entry.ContributedByHost)
            {
                Func<string, NavigateNodeMenuContext, string?>? hook = ContributedRowReason;
                if (hook == null) return "no host can run this entry";
                try
                {
                    return hook(entry.Id, context);
                }
                catch (Exception)
                {
                    // A host hook that throws must not take the whole menu down.
                    return "the entry could not be checked";
                }
            }
            return GetDisabledReason(entry, context);
        }

        /// <summary>
        /// Returns why <paramref name="entry"/> cannot run for the node, or null
        /// when it can. Only the entries that need a parse result or a path are
        /// checked here; rows that are always meaningful return null.
        /// </summary>
        private static string? GetDisabledReason(
            HierarchyMenuCatalog.Entry entry,
            NavigateNodeMenuContext context)
        {
            switch (entry.Action)
            {
                case HierarchyMenuCatalog.ActionKind.ShowText:
                    if (context.File == null) return "the file could not be resolved";
                    if (context.SimulationSetupText == null) return "this host cannot collect the simulation setup";
                    if ((context.File.VerilogParsedResult as SystemVerilogCore.Verilog.ParsedDocument)?.Root == null)
                    {
                        return "the file has not been parsed yet";
                    }
                    return null;

                case HierarchyMenuCatalog.ActionKind.ParseAllItems:
                    // The whole hierarchy is re-parsed, so nothing about THIS node
                    // has to be resolvable - only the host's ability to parse.
                    return context.ParseAllItemsText == null
                        ? "this host cannot re-parse the hierarchy"
                        : null;

                case HierarchyMenuCatalog.ActionKind.CopyInstancePath:
                    return string.IsNullOrEmpty(context.InstancePath)
                        ? "this node has no instance path"
                        : null;

                case HierarchyMenuCatalog.ActionKind.RevealInOS:
                case HierarchyMenuCatalog.ActionKind.CopyPath:
                case HierarchyMenuCatalog.ActionKind.CreateFolder:
                case HierarchyMenuCatalog.ActionKind.CreateFile:
                case HierarchyMenuCatalog.ActionKind.CreateSourceFile:
                    if (string.IsNullOrEmpty(context.FsPath) && string.IsNullOrEmpty(context.DirPath))
                    {
                        return "this node has no file";
                    }
                    return null;

                case HierarchyMenuCatalog.ActionKind.DeleteNode:
                    if (string.IsNullOrEmpty(context.FsPath)) return "this node has no file";
                    if (context.Kind == HierarchyMenuCatalog.AppliesTo.Project) return "the project root cannot be deleted";
                    return null;

                case HierarchyMenuCatalog.ActionKind.RemoveFromWorkspace:
                    // Only a workspace root can be taken out of the window, and
                    // the host needs its path to name the folder to remove.
                    if (context.Kind != HierarchyMenuCatalog.AppliesTo.Project)
                    {
                        return "only a project node is a workspace folder";
                    }
                    return string.IsNullOrEmpty(context.FsPath)
                        ? "this node has no folder path"
                        : null;

                case HierarchyMenuCatalog.ActionKind.ShowProperty:
                    // Every node kind has properties: the editor's form reads the
                    // node's Item (so it works for a project or folder, which has
                    // no parse result), and the text rendering below falls back to
                    // the paths. Only a node with no path and no file has nothing
                    // to show.
                    if (context.File == null
                        && string.IsNullOrEmpty(context.FsPath)
                        && string.IsNullOrEmpty(context.WorkspaceRelativePath))
                    {
                        return "this node has no file";
                    }
                    return null;

                case HierarchyMenuCatalog.ActionKind.DesktopHandler:
                    return entry.Handler == null ? "this entry has no handler" : null;

                default:
                    return null;
            }
        }

        /// <summary>
        /// Runs the entry for a node and returns what the host should do.
        /// </summary>
        /// <param name="id">The entry id (from <see cref="MenuResult.Entries"/>).</param>
        /// <param name="context">The node the menu was built for.</param>
        /// <param name="argument">
        /// The value the user typed after a <see cref="InvokeResult.Prompt"/>, or
        /// the entry's own <see cref="HierarchyMenuCatalog.Entry.Argument"/> when
        /// the host passes nothing.
        /// </param>
        /// <param name="runContributed">
        /// <c>false</c> to skip the host hook and run the built-in action of a
        /// contributed row.
        ///
        /// <para>
        /// A contributed row normally names one of the built-in actions (a
        /// settings file can only declare those), so the host that owns the row
        /// calls back in here to perform it. Without this flag that call would
        /// route straight back to the host and recurse; passing
        /// <c>false</c> is the documented way to say "perform the action, do not
        /// ask me again". It is not a way to run somebody else's row - the caller
        /// still has to be the host that registered it.
        /// </para>
        /// </param>
        public static InvokeResult Invoke(
            string id,
            NavigateNodeMenuContext context,
            string? argument = null,
            bool runContributed = true)
        {
            InvokeResult result = new InvokeResult();

            HierarchyMenuCatalog.Entry? entry = HierarchyMenuCatalog.Find(id);
            if (entry == null)
            {
                result.Message = "unknown menu entry: " + id;
                return result;
            }
            result.Title = entry.Label;

            // A contributed row is run by the host that added it: the server has
            // no idea what it should do. Returning null means "not mine", so the
            // built-in handling below still applies - a host can add rows, never
            // redefine them.
            if (entry.ContributedByHost && runContributed)
            {
                Func<string, NavigateNodeMenuContext, string?, InvokeResult?>? invoker =
                    ContributedRowInvoker;
                if (invoker == null)
                {
                    result.Message = "no host can run this entry";
                    return result;
                }
                try
                {
                    InvokeResult? contributed = invoker(id, context, argument);
                    if (contributed != null) return contributed;
                }
                catch (Exception ex)
                {
                    result.Message = ex.Message;
                    return result;
                }
            }

            if (entry.IsSubmenu)
            {
                result.Message = entry.Label + " is a submenu; pick one of its entries";
                return result;
            }

            switch (entry.Action)
            {
                case HierarchyMenuCatalog.ActionKind.ShowText:
                    // The only ShowText row today is the simulation file list,
                    // which the host collects (it walks the item tree).
                    result.Text = context.SimulationSetupText?.Invoke(context) ?? string.Empty;
                    if (result.Text.Length == 0)
                    {
                        result.Message = "the simulation setup could not be collected";
                    }
                    break;

                case HierarchyMenuCatalog.ActionKind.ParseAllItems:
                    // The HOST re-parses (only it can drive the parser), so this
                    // row is a hook like SimulationSetupText: the builder decides
                    // that the row applies, the host does the work.
                    // <b>No text is set on purpose.</b> The host reports the
                    // outcome itself (it appends a summary to the parse log), and
                    // the client opens a document for any text it is handed - which
                    // for this row meant a tab appearing with a one-line summary
                    // instead of the file the user was working on.
                    //
                    // The hook is still called, because calling it IS the work.
                    // `null` from the hook means "this host cannot re-parse", which
                    // is the only case that becomes a message.
                    if (context.ParseAllItemsText == null)
                    {
                        result.Message = "this host cannot re-parse the hierarchy";
                    }
                    else
                    {
                        context.ParseAllItemsText.Invoke(context);
                    }
                    break;

                case HierarchyMenuCatalog.ActionKind.CopyPath:
                    result.ClipboardText = context.WorkspaceRelativePath ?? context.FsPath;
                    if (string.IsNullOrEmpty(result.ClipboardText)) result.Message = "the node has no path";
                    break;

                case HierarchyMenuCatalog.ActionKind.CopyInstancePath:
                    result.ClipboardText = context.InstancePath;
                    if (string.IsNullOrEmpty(result.ClipboardText)) result.Message = "the node has no instance path";
                    break;

                case HierarchyMenuCatalog.ActionKind.RevealInOS:
                    if (string.IsNullOrEmpty(context.FsPath))
                    {
                        result.Message = "the node has no file";
                        break;
                    }
                    result.Operation = new ClientOperation { Kind = "reveal", Path = context.FsPath };
                    break;

                case HierarchyMenuCatalog.ActionKind.ShowProperty:
                    // The properties are a FORM now, not a text dump: the client
                    // opens rtl/ui/open with this kind and the server describes the
                    // rows (see NodePropertyFormBuilder). Same mechanism as the
                    // auto-connect snippet, so there is no second presentation to
                    // keep in step.
                    result.FormKind = NodePropertyFormBuilder.FormKind;
                    break;

                case HierarchyMenuCatalog.ActionKind.CreateFolder:
                    // the argument is the folder name the user typed
                    BuildCreateFolder(context, argument, result);
                    break;

                case HierarchyMenuCatalog.ActionKind.CreateFile:
                    // the argument is the file name the user typed
                    BuildCreateFile(context, argument, null, result);
                    break;

                case HierarchyMenuCatalog.ActionKind.CreateSourceFile:
                    // the entry's own Argument is the template ("verilog" /
                    // "systemverilog" / "interface"); the caller's argument is
                    // the module name the user typed. Passing the template as the
                    // name would create "verilog.sv".
                    BuildCreateFile(context, argument, entry.Argument, result);
                    break;

                case HierarchyMenuCatalog.ActionKind.DeleteNode:
                    if (string.IsNullOrEmpty(context.FsPath))
                    {
                        result.Message = "the node has no file";
                        break;
                    }
                    result.Operation = new ClientOperation
                    {
                        Kind = "delete",
                        Path = context.FsPath,
                        Recursive = context.Kind == HierarchyMenuCatalog.AppliesTo.Folder,
                    };
                    break;

                case HierarchyMenuCatalog.ActionKind.RemoveFromWorkspace:
                    if (string.IsNullOrEmpty(context.FsPath))
                    {
                        result.Message = "the node has no folder path";
                        break;
                    }
                    // The HOST owns the folder list (only it knows what it
                    // opened), so the server answers with an operation instead of
                    // doing anything. `removeWorkspaceFolder` is deliberately a
                    // different kind from `delete`: nothing on disk is touched.
                    result.Operation = new ClientOperation
                    {
                        Kind = "removeWorkspaceFolder",
                        Path = context.FsPath,
                    };
                    break;

                case HierarchyMenuCatalog.ActionKind.DesktopHandler:
                    if (entry.Handler == null)
                    {
                        result.Message = "this entry has no handler";
                        break;
                    }
                    try
                    {
                        entry.Handler(context);
                    }
                    catch (Exception ex)
                    {
                        result.Message = ex.Message;
                    }
                    break;

                default:
                    result.Message = "no handler for menu entry: " + id;
                    break;
            }
            return result;
        }

        /// <summary>
        /// Asks the host for a name (the first step of CreateFolder /
        /// CreateFile / CreateSourceFile) or performs the operation when
        /// <paramref name="name"/> is already known.
        /// </summary>
        private static void BuildCreateFolder(
            NavigateNodeMenuContext context,
            string? name,
            InvokeResult result)
        {
            string? directory = context.DirPath;
            if (string.IsNullOrEmpty(directory))
            {
                result.Message = "the node has no directory";
                return;
            }
            if (string.IsNullOrEmpty(name))
            {
                result.Prompt = "New folder name";
                return;
            }
            result.Operation = new ClientOperation
            {
                Kind = "createFolder",
                Path = Path.Combine(directory, name),
            };
        }

        /// <summary>
        /// Asks the host for a name, then creates the file. The content is built
        /// here so the editor and VS Code write byte-identical skeletons.
        /// </summary>
        private static void BuildCreateFile(
            NavigateNodeMenuContext context,
            string? name,
            string? template,
            InvokeResult result)
        {
            string? directory = context.DirPath;
            if (string.IsNullOrEmpty(directory))
            {
                result.Message = "the node has no directory";
                return;
            }
            if (string.IsNullOrEmpty(name))
            {
                result.Prompt = template == null
                    ? "New file name"
                    : "New " + TemplateDisplayName(template) + " name";
                return;
            }

            string extension = template == null ? string.Empty : TemplateExtension(template);
            string fileName = extension.Length == 0 || name.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase)
                ? name
                : name + "." + extension;

            result.Operation = new ClientOperation
            {
                Kind = "createFile",
                Path = Path.Combine(directory, fileName),
                Content = template == null ? string.Empty : BuildSourceSkeleton(template, name),
            };
        }

        /// <summary>Human readable name for the input prompt.</summary>
        private static string TemplateDisplayName(string template)
        {
            switch (template)
            {
                case "verilog": return "verilog module";
                case "systemverilog": return "system verilog module";
                case "interface": return "system verilog interface";
                default: return template;
            }
        }

        /// <summary>File extension of a source template.</summary>
        private static string TemplateExtension(string template)
            => template == "verilog" ? "v" : "sv";

        /// <summary>
        /// The skeleton written into a new file. Matches what the editor's
        /// NavigatePanelMenu used to write, so a file created from VS Code is
        /// indistinguishable from one created in the editor.
        /// </summary>
        private static string BuildSourceSkeleton(string template, string name)
        {
            StringBuilder sb = new StringBuilder();
            switch (template)
            {
                case "interface":
                    sb.Append("interface ").Append(name).Append(";\n");
                    sb.Append('\n');
                    sb.Append("endinterface\n");
                    break;
                default:
                    sb.Append("`timescale 1ns / 1ps\n");
                    sb.Append('\n');
                    sb.Append("module ").Append(name).Append(";\n");
                    sb.Append('\n');
                    sb.Append("endmodule\n");
                    break;
            }
            return sb.ToString();
        }

        // NOTE: BuildPropertyText / DescribeKind were removed here. The Property
        // row answers with a form kind now (NodePropertyFormBuilder), so the text
        // rendering it used had no callers left - and keeping it would have been a
        // second presentation of the same facts to keep in step with the form.
    }
}
