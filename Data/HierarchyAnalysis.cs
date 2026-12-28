using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// Which hierarchy a host asked to have analysed.
    ///
    /// <para>
    /// <b>Why this lives in the data layer.</b> It is pure data: a file, a chain
    /// of instance names, a flag. The menu builder (which is UI-free) has to be
    /// able to name it, and so does the host that asks for the analysis - so it
    /// belongs next to <see cref="SimulationSetup"/>, which describes the same
    /// design from the other end.
    /// </para>
    ///
    /// <para>
    /// <b>The node is addressed the way the tree already addresses it</b> - the
    /// file's URI plus the chain of instance names - so the walk resolves exactly
    /// the node the user clicked and cannot end up on a different one.
    /// </para>
    /// </summary>
    public sealed class HierarchyAnalysisRequest
    {
        /// <summary>
        /// URI of the file the instance chain starts at, or null for "every
        /// project of the session".
        /// </summary>
        /// <remarks>
        /// For an instance node this is the file the chain's ROOT lives in (the
        /// same <c>parentUri</c> the tree carries), not the immediate parent.
        /// </remarks>
        public string? Uri { get; init; }

        /// <summary>
        /// Instance names below <see cref="Uri"/>, outermost first. Empty means
        /// "the file's own first level".
        /// </summary>
        public IReadOnlyList<string> InstancePath { get; init; } = Array.Empty<string>();

        /// <summary>The node's display label, or null.</summary>
        public string? NodeLabel { get; init; }

        /// <summary>The hierarchy node kind (<c>"file"</c> / <c>"instance"</c> / ...), or null.</summary>
        public string? NodeKind { get; init; }

        /// <summary>Absolute path of the node's file, or null.</summary>
        public string? FsPath { get; init; }

        /// <summary>
        /// Ignores the per-item re-parse flags for this pass, i.e. re-parses every
        /// item even where an edit did not reach it.
        /// </summary>
        /// <remarks>
        /// The same switch the "Parse All Items" row uses. A host that is about to
        /// produce a build artefact wants this; a host that just wants the current
        /// tree does not.
        /// </remarks>
        public bool ParseAllItems { get; init; }

        /// <summary>
        /// Free-form arguments the host sent, so one hook can serve several entry
        /// points. Values that are not strings are dropped by the caller.
        /// </summary>
        public IReadOnlyDictionary<string, string> Arguments { get; init; } =
            new Dictionary<string, string>();
    }

    /// <summary>
    /// What an analysis pass did.
    /// </summary>
    /// <remarks>
    /// <b>It reports facts, not a verdict.</b> Whether the result is good enough
    /// is the host's decision: <see cref="WasCancelled"/> /
    /// <see cref="WasTruncated"/> say the walk did not cover the whole design, and
    /// <see cref="UnresolvedNames"/> says which names are still unresolved - a
    /// host that is writing a file list should not write a silently short one.
    /// </remarks>
    public sealed class HierarchyAnalysisResult
    {
        /// <summary>How many instance nodes the walk materialised.</summary>
        public int ParsedInstanceCount { get; init; }

        /// <summary>
        /// How many FILES the walk actually visited.
        /// </summary>
        /// <remarks>
        /// <b>This is the observable for "was it cheap?".</b> The re-parse-request
        /// saving is a skipped TRAVERSAL, not a skipped parse, so a second call on
        /// an unchanged design reports 0 here even though the instance cache would
        /// also have made it cheap. Measured this way, a host can tell "nothing to
        /// do" from "walked the design again".
        /// </remarks>
        public int VisitedFileCount { get; init; }

        /// <summary>True when the walk was cancelled (an edit, or a newer request).</summary>
        public bool WasCancelled { get; init; }

        /// <summary>
        /// True when the walk hit the depth cap, so the result may be incomplete.
        /// </summary>
        public bool WasTruncated { get; init; }

        /// <summary>
        /// True when the node the request named did not resolve, so nothing was
        /// analysed.
        /// </summary>
        /// <remarks>
        /// <b>Not the same as "zero instances".</b> A stale tree (the node was
        /// renamed or removed since the menu was opened) and a design with no
        /// instances both report 0, and a host that writes a file list must be
        /// able to tell them apart. The server does not fall back to a
        /// whole-design analysis in this case: the request named a node, and
        /// parsing everything would answer a different question.
        /// </remarks>
        public bool SelectionUnresolved { get; init; }

        /// <summary>
        /// Why nothing was analysed, when <see cref="SelectionUnresolved"/>; null
        /// otherwise.
        /// </summary>
        public string? Message { get; init; }

        /// <summary>
        /// Names that are still unresolved after the pass, as
        /// <c>RelativePath:Name</c>.
        /// </summary>
        /// <remarks>
        /// Emptied by the analysis itself (it re-parses the files that reported an
        /// unresolved name once every file has been registered). What is left is
        /// either genuinely missing or a cross-project reference this pass could
        /// not see - so a host must not treat a non-empty list as "the design is
        /// broken" without checking.
        /// </remarks>
        public IReadOnlyList<string> UnresolvedNames { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// Which project a settings hook is being called for.
    /// </summary>
    /// <remarks>
    /// Public types only, for the same reason as
    /// <see cref="HierarchyAnalysisRequest"/>: a host configures settings without
    /// naming the language server's project type.
    /// </remarks>
    public sealed class ProjectSettingsContext
    {
        /// <summary>
        /// The project's id, which for a workspace folder is its absolute root
        /// path.
        /// </summary>
        public string ProjectId { get; init; } = string.Empty;

        /// <summary>
        /// The project's NAME: the workspace folder's name, i.e. the key a
        /// <c>// @project &lt;name&gt;</c> annotation spells.
        /// </summary>
        public string ProjectName { get; init; } = string.Empty;

        /// <summary>Every root this project owns (a multi-root workspace adds several).</summary>
        public IReadOnlyList<string> WorkspaceRoots { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Absolute path of the project's <c>.setup.yaml</c>, or null when it has
        /// none.
        /// </summary>
        public string? SettingsFilePath { get; init; }
    }
}
