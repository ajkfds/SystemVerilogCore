using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Snippets
{
    /// <summary>
    /// The tool menu (Shift+Space in the desktop editor) as data.
    ///
    /// <para>
    /// The editor lists its tools and the VS Code extension has to list the same
    /// tools in a QuickPick. If each side kept its own copy, adding a tool would
    /// mean editing two places and the two menus would drift. This catalog is the
    /// one list:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item>the editor iterates it to build its <c>ToolItem</c> list,</item>
    /// <item>the LSP host serves it through <c>rtl/toolMenu</c> so the extension
    /// can render the same menu (see <see cref="ToolMenuBuilder"/>).</item>
    /// </list>
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>pluginVerilog.CoreBridge.ToolMenuCatalog</c>), so the language server
    /// had to reference the editor stack to know which tools exist. The list is
    /// plain data, so nothing needs a host type.
    /// </para>
    /// </summary>
    public static class ToolMenuCatalog
    {
        /// <summary>
        /// Stable tool identifiers. They cross the LSP boundary
        /// (<c>rtl/toolMenu</c> answers with these), so they must not change.
        /// </summary>
        public static class ToolId
        {
            /// <summary>An always block with the clock / reset from the ports.</summary>
            public const string AlwaysFF = "alwaysFF";

            /// <summary>Open the port list of the instantiation at the caret.</summary>
            public const string AutoConnect = "autoConnect";

            /// <summary>Reformat the instantiation at the caret.</summary>
            public const string AutoFormat = "autoFormat";

            /// <summary>Insert a module instance.</summary>
            public const string ModuleInstance = "moduleInstance";

            /// <summary>Fill the port connections of the instantiation at the caret.</summary>
            public const string PortConnectionCreate = "portConnectionCreate";

            /// <summary>Invert the direction / suffix of the selected ports.</summary>
            public const string PortInvert = "portInvert";

            /// <summary>Generate a modport from the enclosing interface.</summary>
            public const string ModPort = "modport";

            /// <summary>
            /// Trace where a signal is driven / read, across the hierarchy.
            /// </summary>
            /// <remarks>
            /// It used to be desktop-only because the result was a tree view the
            /// editor owned. The trace is UI-free now
            /// (<see cref="ConnectionCheck.ConnectionCheckBuilder"/>) and the
            /// result is a row form both hosts can render, so every host offers
            /// it.
            /// </remarks>
            public const string ConnectionCheck = "connectionCheck";

            /// <summary>Upper-case the selection.</summary>
            public const string ToUpper = "toUpper";

            /// <summary>Lower-case the selection.</summary>
            public const string ToLower = "toLower";
        }

        /// <summary>One row of the tool menu.</summary>
        public sealed class Entry
        {
            /// <summary>Stable id (one of <see cref="ToolId"/>).</summary>
            public string Id { get; init; } = string.Empty;

            /// <summary>Menu label.</summary>
            public string Label { get; init; } = string.Empty;

            /// <summary>One line explaining what the tool does.</summary>
            public string Detail { get; init; } = string.Empty;

            /// <summary>
            /// <c>true</c> for the tools that work on the current selection
            /// (port inversion, case transforms). Informational: the host uses
            /// it to explain why a row is disabled when nothing is selected.
            /// </summary>
            public bool AppliesToSelection { get; init; }

            /// <summary>
            /// <c>true</c> for the selection transforms the editor appends on
            /// its own, so <see cref="EditorTools"/> must not list them a second
            /// time.
            ///
            /// <para>
            /// Deliberately separate from <see cref="AppliesToSelection"/>:
            /// port inversion also needs a selection but the editor does NOT
            /// append it (it comes from the file's tool list), so filtering on
            /// <see cref="AppliesToSelection"/> would drop it from the editor's
            /// Shift+Space menu.
            /// </para>
            /// </summary>
            public bool AppendedByEditor { get; init; }

            /// <summary>
            /// <c>true</c> when the tool needs a window the desktop editor owns
            /// (a tree view / dialog), so an LSP host can only report it as
            /// unavailable. See <see cref="ToolMenuBuilder"/>.
            /// </summary>
            public bool DesktopOnly { get; init; }

            /// <summary>
            /// Which hosts offer the row. Mirrors
            /// <see cref="Menus.HierarchyMenuCatalog.Hosts"/> so both menus use
            /// one vocabulary: a row contributed by a wrapper can be limited to
            /// VS Code (an action only the extension can perform) or to the
            /// desktop editor, instead of every host showing a row it cannot
            /// run.
            /// </summary>
            public Menus.HierarchyMenuCatalog.Hosts Hosts { get; init; }
                = Menus.HierarchyMenuCatalog.Hosts.Both;

            /// <summary>
            /// <c>true</c> when a host contributed the row (a wrapper's settings
            /// file), so the server does not try to run it itself.
            ///
            /// <para>
            /// <see cref="ToolMenuBuilder"/> still lists it - the row is real and
            /// the client must see it - but availability and execution are asked
            /// from the contributing host through
            /// <c>Server.IMenuContribution</c>.
            /// </para>
            /// </summary>
            public bool ContributedByHost { get; init; }
        }

        private static readonly Entry[] entries =
        {
            new Entry
            {
                Id = ToolId.AlwaysFF,
                Label = "alwaysFF",
                Detail = "always block with the clock / reset taken from the ports",
            },
            new Entry
            {
                Id = ToolId.AutoConnect,
                Label = "Auto Connect Ports",
                Detail = "one row per port with the signal the editor would connect",
            },
            new Entry
            {
                Id = ToolId.AutoFormat,
                Label = "AutoFormat Instance",
                Detail = "reformat the module instantiation at the caret",
            },
            new Entry
            {
                Id = ToolId.ModuleInstance,
                Label = "Insert Module Instance",
                Detail = "instantiate a module with its parameters and port connections",
            },
            new Entry
            {
                Id = ToolId.PortConnectionCreate,
                Label = "Fill Port Connections",
                Detail = "rewrite the instantiation at the caret with named connections",
            },
            new Entry
            {
                Id = ToolId.PortInvert,
                Label = "Invert Ports",
                Detail = "flip input/output and the _I/_O suffix of the selection",
                AppliesToSelection = true,
            },
            new Entry
            {
                Id = ToolId.ModPort,
                Label = "Generate Modport",
                Detail = "modport from the signals of the enclosing interface",
            },
            new Entry
            {
                Id = ToolId.ConnectionCheck,
                Label = "Connection Check",
                Detail = "trace the drivers and receivers of a signal across the hierarchy",
            },
            new Entry
            {
                Id = ToolId.ToUpper,
                Label = "To Upper Case",
                Detail = "transform the selection",
                AppliesToSelection = true,
                AppendedByEditor = true,
            },
            new Entry
            {
                Id = ToolId.ToLower,
                Label = "To Lower Case",
                Detail = "transform the selection",
                AppliesToSelection = true,
                AppendedByEditor = true,
            },
        };

        /// <summary>
        /// Rows contributed by the host (a wrapper's settings file), in
        /// registration order. Kept apart from <see cref="entries"/> so the
        /// built-in menu order never depends on what a host added.
        /// </summary>
        private static readonly List<Entry> contributedEntries = new List<Entry>();

        /// <summary>
        /// Guards <see cref="contributedEntries"/>. Registration happens during
        /// host startup, but the menu is built per request from the LSP message
        /// loop, so the two can overlap.
        /// </summary>
        private static readonly object entriesLock = new object();

        /// <summary>Every tool, in menu order (built-in rows first, then contributed).</summary>
        public static IReadOnlyList<Entry> All
        {
            get
            {
                lock (entriesLock)
                {
                    List<Entry> list = new List<Entry>(entries.Length + contributedEntries.Count);
                    list.AddRange(entries);
                    list.AddRange(contributedEntries);
                    return list;
                }
            }
        }

        /// <summary>
        /// The tools the editor puts in its own list. The case transforms are
        /// excluded because the editor appends them after asking the file for its
        /// tools (listing them here as well would show each of them twice).
        /// </summary>
        /// <remarks>
        /// A contributed row is excluded unless it declares
        /// <see cref="Entry.Hosts"/> Desktop: a wrapper adds rows for the host
        /// that runs it, and the editor cannot run a tool the server does not
        /// know how to execute either.
        /// </remarks>
        public static IReadOnlyList<Entry> EditorTools => BuildEditorTools();

        private static IReadOnlyList<Entry> BuildEditorTools()
        {
            List<Entry> list = new List<Entry>();
            foreach (Entry entry in All)
            {
                if (entry.AppendedByEditor) continue;
                list.Add(entry);
            }
            return list;
        }

        /// <summary>The catalog entry for <paramref name="id"/>, or null.</summary>
        public static Entry? Find(string id)
        {
            foreach (Entry entry in All)
            {
                if (entry.Id == id) return entry;
            }
            return null;
        }

        /// <summary>
        /// Adds a tool row the server does not define itself, or replaces the
        /// row with the same id.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is what lets a wrapper extend the tool menu without touching the
        /// server: the row is served by <c>rtl/toolMenu</c> like any other, and
        /// availability / execution are asked from the contributing host through
        /// <c>IMenuContribution</c> (see <see cref="Entry.ContributedByHost"/>).
        /// </para>
        /// <para>
        /// A built-in row is never replaced: the id is matched against
        /// <see cref="entries"/> first, and a collision is ignored. A host may
        /// add rows, not redefine the ones both hosts already share.
        /// </para>
        /// </remarks>
        public static void Register(Entry entry)
        {
            if (entry == null) return;
            if (string.IsNullOrEmpty(entry.Id)) return;

            foreach (Entry builtIn in entries)
            {
                if (string.Equals(builtIn.Id, entry.Id, StringComparison.Ordinal)) return;
            }

            lock (entriesLock)
            {
                for (int i = 0; i < contributedEntries.Count; i++)
                {
                    if (string.Equals(contributedEntries[i].Id, entry.Id, StringComparison.Ordinal))
                    {
                        contributedEntries[i] = entry;
                        return;
                    }
                }
                contributedEntries.Add(entry);
            }
        }

        /// <summary>
        /// Removes a contributed row. Built-in rows cannot be removed (the
        /// desktop editor and the extension share them, so one host dropping a
        /// row would make the two menus disagree).
        /// </summary>
        public static void Unregister(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            lock (entriesLock)
            {
                for (int i = 0; i < contributedEntries.Count; i++)
                {
                    if (string.Equals(contributedEntries[i].Id, id, StringComparison.Ordinal))
                    {
                        contributedEntries.RemoveAt(i);
                        return;
                    }
                }
            }
        }
    }
}
