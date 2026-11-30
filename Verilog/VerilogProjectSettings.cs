using System;
using System.Collections.Generic;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects.Variables;
using SystemVerilogCore.Verilog.Items;
using SystemVerilogCore.Verilog.Statements.SystemTask;

namespace SystemVerilogCore.Verilog
{
    /// <summary>
    /// The per-project settings the parser reads, held by the UI-free assembly.
    /// </summary>
    public class VerilogProjectSettings :
        Projects.IVerilogProjectSettings,
        IVerilogParserSettings
    {
        // ---- IVerilogProjectSettings -------------------------------------

        /// <summary>
        /// Identifier used when the settings are serialised into the project
        /// file. The editor passes its plugin id; a host with no project file
        /// passes anything stable.
        /// </summary>
        public string ID { get; set; } = "Verilog";

        IVerilogNameSpace Projects.IVerilogProjectSettings.DefinitionNameSpace => DefinitionNameSpace;

        IVerilogNameSpace Projects.IVerilogProjectSettings.PackageNameSpace => PackageNameSpace;

        IVerilogNameSpace Projects.IVerilogProjectSettings.UnitNameSpace => UnitNameSpace;

        IReadOnlyDictionary<string, Macro> Projects.IVerilogProjectSettings.Macros => Macros;

        AnnotationCommands Projects.IVerilogProjectSettings.AnnotationCommands => AnnotationCommands;

        RuleSet Projects.IVerilogProjectSettings.RuleSet => RuleSet;

        IReadOnlyDictionary<string, string> Projects.IVerilogProjectSettings.ExtenralModuleLibraryPath =>
            ExtenralModuleLibraryPath;

        IReadOnlyDictionary<string, string> Projects.IVerilogProjectSettings.ExtenralPrimitiveLibraryPath =>
            ExtenralPrimitiveLibraryPath;

        // ---- name spaces -------------------------------------------------
        // The three tables the parser registers declarations into. They are
        // mutable and live for as long as the project does: a file parsed later
        // resolves against what an earlier file registered.

        /// <summary>
        /// Top-level module / interface / program / primitive declarations.
        /// </summary>
        public RegisterNameSpace<BuildingBlock> DefinitionNameSpace { get; } =
            new RegisterNameSpace<BuildingBlock>();

        /// <summary>Package declarations.</summary>
        public RegisterNameSpace<Package> PackageNameSpace { get; } =
            new RegisterNameSpace<Package>();

        /// <summary>
        /// Compilation-unit-scope declarations (root-level classes, functions,
        /// tasks, typedefs).
        /// </summary>
        public RegisterNameSpace<INamedElement> UnitNameSpace { get; } =
            new RegisterNameSpace<INamedElement>();

        // ---- parser tables -----------------------------------------------

        /// <summary>The `` `define `` macros of this project, by name.</summary>
        public Dictionary<string, Macro> Macros { get; } = new Dictionary<string, Macro>();

        // The parser-facing contract carries the tables as IReadOnlyDictionary so
        // a host that cannot offer mutation can still implement it. These members
        // stay mutable Dictionaries (a host adds its own entries), so the
        // read-only view is an explicit implementation: C# requires the exact
        // declared type for implicit interface implementation.
        IReadOnlyDictionary<string, Macro> IVerilogParserSettings.Macros => Macros;

        IReadOnlyDictionary<string, Func<WordScanner, NameSpace, SystemTask>?>
            IVerilogParserSettings.SystemTaskParsers => SystemTaskParsers;

        IReadOnlyDictionary<string, Func<Variable, WordScanner>?>
            IVerilogParserSettings.SystemFunctions => SystemFunctions;

        IReadOnlyDictionary<string, string>
            IVerilogParserSettings.ExtenralModuleLibraryPath => ExtenralModuleLibraryPath;

        IReadOnlyDictionary<string, string>
            IVerilogParserSettings.ExtenralPrimitiveLibraryPath => ExtenralPrimitiveLibraryPath;

        /// <summary>
        /// Statement parsers for the system tasks this project accepts, by name
        /// (including the <c>$</c>). A null value means "known, nothing extra to
        /// parse".
        /// </summary>
        public Dictionary<string, Func<WordScanner, NameSpace, SystemTask>?> SystemTaskParsers { get; } =
            SystemTaskCatalog.CreateSystemTaskParsers();

        /// <summary>
        /// Expression parsers for the system functions this project accepts, by
        /// name (including the <c>$</c>).
        /// </summary>
        public Dictionary<string, Func<Variable, WordScanner>?> SystemFunctions { get; } =
            SystemTaskCatalog.CreateSystemFunctions();

        // ---- annotations and rules ---------------------------------------

        /// <summary>
        /// The comment annotation command words (<c>@sync</c>, <c>@clock</c>, ...).
        /// </summary>
        public AnnotationCommands AnnotationCommands { get; set; } = new AnnotationCommands();

        /// <summary>
        /// Separator between an annotation key and its value
        /// (<c>@sync:CLK_I</c> -&gt; <c>":"</c>).
        /// </summary>
        public string AnnotationKeyValueDelimiter { get; set; } = ":";

        /// <summary>
        /// Separator between annotation entries (<c>@sync:a,b</c> -&gt; <c>","</c>).
        /// </summary>
        public string AnnotationSeparator { get; set; } = ",";

        /// <summary>
        /// The project-wide default rule set (severity settings).
        /// </summary>
        public RuleSet RuleSet { get; set; } = new RuleSet();

        /// <summary>
        /// Guards <see cref="ruleSets"/> / <see cref="scannedRootPath"/>.
        /// Parsing runs on background threads, so a lookup may happen while the
        /// workspace scan or a <c>.rule.yaml</c> file accept replaces the table.
        /// </summary>
        private readonly object ruleSetLock = new object();

        /// <summary>
        /// Rule sets keyed by the directory they apply to (project relative,
        /// '/' separated, "" = project root). A <c>.rule.yaml</c> file applies to
        /// every source file below the directory that contains it.
        /// </summary>
        private Dictionary<string, RuleSet> ruleSets =
            new Dictionary<string, RuleSet>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Root path the workspace scan already ran for (null = not scanned).</summary>
        private string? scannedRootPath = null;

        /// <summary>
        /// Snapshot of the rule sets currently registered per directory.
        /// </summary>
        public IReadOnlyDictionary<string, RuleSet> RuleSets
        {
            get
            {
                lock (ruleSetLock)
                {
                    return new Dictionary<string, RuleSet>(ruleSets, StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        /// <summary>
        /// Serializes the workspace scan. Parsing runs on background threads and
        /// the first rule lookup can happen on several of them at once: without
        /// this, one thread would see <see cref="scannedRootPath"/> already set
        /// while the scan is still running and parse with the built-in defaults.
        /// </summary>
        private readonly object ruleScanLock = new object();

        /// <summary>
        /// The rule set that applies to <paramref name="relativePath"/>: the
        /// deepest directory with a <c>.rule.yaml</c> file wins, falling back to
        /// <see cref="RuleSet"/>.
        /// </summary>
        public RuleSet GetRuleSet(string? relativePath)
        {
            EnsureRuleSetsLoaded();

            string path = NormalizeRuleSetPath(relativePath);
            lock (ruleSetLock)
            {
                while (true)
                {
                    if (ruleSets.TryGetValue(path, out RuleSet? found)) return found;
                    if (path.Length == 0) break;

                    int slash = path.LastIndexOf('/');
                    path = slash < 0 ? "" : path.Substring(0, slash);
                }
            }
            return RuleSet;
        }

        /// <summary>
        /// Registers the rule set of a <c>.rule.yaml</c> file. The rule set
        /// applies to every source file below the directory that contains it.
        /// </summary>
        /// <param name="ruleFilePath">project relative path of the rule file</param>
        /// <param name="ruleSet">the loaded rule set (null removes the entry)</param>
        public void SetRuleSet(string ruleFilePath, RuleSet? ruleSet)
        {
            string key = GetDirectoryKey(ruleFilePath);
            lock (ruleSetLock)
            {
                if (ruleSet == null)
                {
                    ruleSets.Remove(key);
                }
                else
                {
                    ruleSets[key] = ruleSet;
                }
            }
        }

        /// <summary>
        /// Scans the workspace for <c>.rule.yaml</c> files the first time a rule
        /// set is requested (and again when the project root changes), so the
        /// rules are available during parsing no matter in which order the files
        /// are parsed.
        /// </summary>
        public void EnsureRuleSetsLoaded()
        {
            string rootPath = RootPathProvider?.Invoke() ?? string.Empty;
            if (string.IsNullOrEmpty(rootPath)) return;

            // Fast path: the scan already ran for this root. Checked without the
            // scan lock so a parse site's lookup (which happens for every
            // diagnostic) never waits on the scan.
            lock (ruleSetLock)
            {
                if (string.Equals(scannedRootPath, rootPath, StringComparison.OrdinalIgnoreCase)) return;
            }

            lock (ruleScanLock)
            {
                // Re-check under the scan lock: another thread may have finished
                // the scan while this one waited.
                lock (ruleSetLock)
                {
                    if (string.Equals(scannedRootPath, rootPath, StringComparison.OrdinalIgnoreCase)) return;

                    // Mark the root as scanned BEFORE walking the tree. The scan is
                    // best-effort (an unreadable directory is ignored), and any
                    // lookup that happens during the walk must not start a second
                    // walk: with a large workspace the nested EnsureRuleSetsLoaded
                    // calls from RefreshRuleSets' own file reads recurse until the
                    // stack is exhausted.
                    scannedRootPath = rootPath;
                }

                RefreshRuleSets();
            }
        }

        /// <summary>
        /// Re-reads every <c>.rule.yaml</c> file of the workspace and replaces the
        /// registered rule sets.
        /// </summary>
        public void RefreshRuleSets()
        {
            Dictionary<string, RuleSet> loaded =
                new Dictionary<string, RuleSet>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string rootPath = RootPathProvider?.Invoke() ?? string.Empty;
                if (rootPath.Length != 0 && System.IO.Directory.Exists(rootPath))
                {
                    // Enumerate once and filter on the extension: two passes would
                    // make a directory that holds both spellings depend on which
                    // pass ran last.
                    foreach (string filePath in System.IO.Directory.EnumerateFiles(
                        rootPath, "*", System.IO.SearchOption.AllDirectories))
                    {
                        if (!IsRuleFilePath(filePath)) continue;

                        string relativePath = RelativePathProvider?.Invoke(filePath) ?? string.Empty;
                        if (IsInSkippedDirectory(relativePath)) continue;

                        RuleSet? ruleSet = RuleSet.LoadFile(filePath);
                        if (ruleSet == null) continue;
                        loaded[GetDirectoryKey(relativePath)] = ruleSet;
                    }
                }
            }
            catch (Exception)
            {
                // an unreadable directory must not break parsing
            }

            lock (ruleSetLock)
            {
                ruleSets = loaded;
            }
        }

        /// <summary>
        /// Where the project root is, or null when the host has none. The rule
        /// scan resolves <c>.rule.yaml</c> paths against it.
        /// </summary>
        public Func<string?>? RootPathProvider { get; set; }

        /// <summary>
        /// Maps an absolute path to a project-relative one, or null when the path
        /// is outside the project. Used to key the rule sets by directory.
        /// </summary>
        public Func<string, string>? RelativePathProvider { get; set; }

        /// <summary>
        /// Extension of the rule files (<c>.rule.yaml</c>).
        /// </summary>
        /// <remarks>
        /// The double extension says what the file is (a rule set) and what it
        /// contains (YAML), so editors highlight it as YAML out of the box. The
        /// older <c>.rule</c> spelling is still recognised by
        /// <see cref="RuleFileExtensions"/> so an existing workspace keeps
        /// working; only new files are created with the long name.
        /// </remarks>
        public const string RuleFileExtension = ".rule.yaml";

        /// <summary>
        /// Every extension a rule file may use, newest first.
        /// </summary>
        public static readonly string[] RuleFileExtensions = { ".rule.yaml", ".rule" };

        /// <summary>
        /// True when <paramref name="path"/> names a rule file, whichever spelling
        /// it uses.
        /// </summary>
        public static bool IsRuleFilePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string lower = path.ToLowerInvariant();
            foreach (string extension in RuleFileExtensions)
            {
                if (lower.EndsWith(extension, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>
        /// Normalizes a project relative path for rule set keys: both separators
        /// are accepted and the result never starts / ends with a separator
        /// ("" is the project root).
        /// </summary>
        public static string NormalizeRuleSetPath(string? relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return "";
            string path = relativePath.Replace('\\', '/').Trim();
            while (path.StartsWith("/", StringComparison.Ordinal)) path = path.Substring(1);
            while (path.EndsWith("/", StringComparison.Ordinal)) path = path.Substring(0, path.Length - 1);
            return path;
        }

        /// <summary>
        /// Directory (project relative, '/' separated) a file belongs to.
        /// </summary>
        private static string GetDirectoryKey(string? relativePath)
        {
            string path = NormalizeRuleSetPath(relativePath);
            int slash = path.LastIndexOf('/');
            if (slash < 0) return "";
            return path.Substring(0, slash);
        }

        /// <summary>
        /// Build directories / VCS metadata never contribute rule files.
        /// </summary>
        private static bool IsInSkippedDirectory(string relativePath)
        {
            string path = NormalizeRuleSetPath(relativePath);
            foreach (string segment in path.Split('/'))
            {
                switch (segment.ToLowerInvariant())
                {
                    case "obj":
                    case "bin":
                    case "publish":
                    case "node_modules":
                    case ".git":
                    case ".svn":
                    case ".hg":
                        return true;
                }
            }
            return false;
        }

        // ---- external libraries ------------------------------------------

        /// <summary>
        /// Modules provided by an external library, mapped to their library path.
        /// </summary>
        public Dictionary<string, string> ExtenralModuleLibraryPath { get; } =
            new Dictionary<string, string>();

        /// <summary>
        /// Primitives (UDPs) provided by an external library, mapped to their
        /// library path.
        /// </summary>
        public Dictionary<string, string> ExtenralPrimitiveLibraryPath { get; } =
            new Dictionary<string, string>();

        // ---- instance resolution -----------------------------------------

        /// <summary>
        /// The building block that <paramref name="instantiation"/> refers to,
        /// with its parameter overrides applied.
        /// </summary>
        public BuildingBlock? GetInstancedBuildingBlock(IBuildingBlockInstantiation instantiation)
        {
            if (instantiation.ParameterOverrides.Count == 0)
            {
                return DefinitionNameSpace.Get(instantiation.SourceName);
            }

            // Through the UI-free source-file contract: the parameter-overridden
            // result is looked up by the same key the contract defines, so a host
            // that registers itself as the declaring file resolves exactly like
            // the editor does.
            Documents.IVerilogSourceFile? file =
                DefinitionNameSpace.GetFile(instantiation.SourceName)
                as Documents.IVerilogSourceFile;
            if (file == null) return null;
            string instanceKey = ParsedDocument.KeyGenerator(
                file, instantiation.SourceName, instantiation.ParameterOverrides);

            ParsedDocument? parsedDocument =
                file.GetInstancedParsedDocument(instanceKey) as ParsedDocument;
            if (parsedDocument?.Root == null) return null;
            if (parsedDocument.Root.BuildingBlocks.TryGetValue(
                instantiation.SourceName, out BuildingBlock? buildingBlock))
            {
                return buildingBlock;
            }
            return null;
        }

        // ---- completion candidates the host expands on insert ------------
        // These four are host hooks, not settings: the insertion text (a whole
        // instantiation, a begin/end skeleton) and the identifier-chain walk are
        // editor concerns. The base implementation answers "nothing special", so
        // a host without an editor (the language server) needs no code, and the
        // editor overrides them.

        /// <summary>
        /// The candidate that inserts a whole module instantiation when accepted,
        /// or null when this host has no such expansion.
        /// </summary>
        public Func<string, Documents.IVerilogAutocompleteItem?>? ModuleInstanceCandidateFactory { get; set; }

        /// <summary>
        /// The candidate for a block-opening keyword whose insertion text is a
        /// skeleton, or null when this host does not expand keywords.
        /// </summary>
        public Func<string, Documents.IVerilogAutocompleteItem?>? KeywordCandidateFactory { get; set; }

        /// <summary>
        /// Appends every keyword candidate matching the caret's candidate word.
        /// The default is the parser's own keyword list.
        /// </summary>
        public Action<
            List<Documents.IVerilogAutocompleteItem>,
            string,
            int,
            int,
            bool,
            Func<Documents.IVerilogAutocompleteItem, bool>>? KeywordCandidateAppender { get; set; }

        /// <summary>
        /// Resolves the completion target at <paramref name="index"/>. The default
        /// walks the identifier chain the same way the parser does.
        /// </summary>
        public Func<
            Documents.IVerilogSourceFile,
            ParsedDocument,
            int,
            (NameSpace? NameSpace, INamedElement? Element, string Candidate, int CandidateStartIndex)>?
            AutoCompleteTargetResolver { get; set; }

        Documents.IVerilogAutocompleteItem? IVerilogParserSettings.CreateModuleInstanceCandidate(
            string moduleName) => ModuleInstanceCandidateFactory?.Invoke(moduleName);

        Documents.IVerilogAutocompleteItem? IVerilogParserSettings.CreateKeywordCandidate(
            string keyword) => KeywordCandidateFactory?.Invoke(keyword);

        void IVerilogParserSettings.AppendKeywordCandidates(
            List<Documents.IVerilogAutocompleteItem> items,
            string candidate,
            int candidateStartIndex,
            int lineStartIndex,
            bool systemVerilog,
            Func<Documents.IVerilogAutocompleteItem, bool> itemFilter)
        {
            if (KeywordCandidateAppender != null)
            {
                KeywordCandidateAppender(
                    items, candidate, candidateStartIndex, lineStartIndex, systemVerilog, itemFilter);
                return;
            }

            // No host appender: offer the plain keyword candidates the parser can
            // build itself. Block keywords expand to a skeleton, which only a host
            // knows, so they are requested through the factory above.
            AppendDefaultKeywordCandidates(items, candidate, itemFilter);
        }

        bool IVerilogParserSettings.GetAutoCompleteTarget(
            Documents.IVerilogSourceFile item,
            ParsedDocument parsedDocument,
            int index,
            out NameSpace? nameSpace,
            out INamedElement? element,
            out string candidate,
            out int candidateStartIndex)
        {
            if (AutoCompleteTargetResolver != null)
            {
                (nameSpace, element, candidate, candidateStartIndex) =
                    AutoCompleteTargetResolver(item, parsedDocument, index);
                return nameSpace != null || element != null;
            }

            nameSpace = null;
            element = null;
            candidate = "";
            candidateStartIndex = index;
            return false;
        }

        /// <summary>
        /// The plain keyword candidates: every keyword of the language whose name
        /// starts with <paramref name="candidate"/>.
        /// </summary>
        private static void AppendDefaultKeywordCandidates(
            List<Documents.IVerilogAutocompleteItem> items,
            string candidate,
            Func<Documents.IVerilogAutocompleteItem, bool> itemFilter)
        {
            foreach (string keyword in General.ListOfKeywords)
            {
                if (!keyword.StartsWith(candidate, StringComparison.Ordinal)) continue;

                Documents.VerilogAutocompleteCandidate item =
                    new Documents.VerilogAutocompleteCandidate(
                        keyword,
                        (byte)Documents.VerilogColorType.Keyword,
                        Documents.SystemVerilogAutocompleteItemKind.Keyword,
                        null);
                if (itemFilter(item)) items.Add(item);
            }
        }

        // ---- serialisation -------------------------------------------------

        /// <summary>
        /// Writes this settings object as JSON. Called when the project file is
        /// saved, through <see cref="Projects.IVerilogSerializableProjectSettings"/>.
        /// </summary>
        public void Write(System.Text.Json.Utf8JsonWriter writer, System.Text.Json.JsonSerializerOptions options)
        {
            System.Text.Json.JsonSerializer.Serialize(writer, ToSetup(), typeof(VerilogProjectSettingsSetup), options);
        }

        /// <summary>
        /// Snapshot of the settings that are worth persisting.
        /// </summary>
        /// <remarks>
        /// The name spaces, macros and system task tables are <b>not</b> saved:
        /// they are rebuilt by parsing the project, and serialising them would
        /// duplicate the sources. What is saved is what the user chooses
        /// (<see cref="CompileOption"/>) and the rule severity overrides, which
        /// have no other source.
        /// </remarks>
        public VerilogProjectSettingsSetup ToSetup()
        {
            return new VerilogProjectSettingsSetup
            {
                ID = ID,
                CompileOption = CompileOption,
            };
        }

        /// <summary>
        /// Applies a restored <see cref="VerilogProjectSettingsSetup"/>.
        /// </summary>
        public void ApplySetup(VerilogProjectSettingsSetup setup)
        {
            if (setup == null) return;
            CompileOption = setup.CompileOption;
        }

        /// <summary>
        /// The user-editable part of the settings, i.e. what the project file
        /// stores. Kept separate from <see cref="VerilogProjectSettings"/> so a
        /// host with no project file never constructs one.
        /// </summary>
        public string CompileOption { get; set; } = "";
    }

    /// <summary>
    /// The persisted shape of <see cref="VerilogProjectSettings"/>.
    /// </summary>
    public class VerilogProjectSettingsSetup
    {
        /// <summary>
        /// Identifier used to dispatch deserialisation (the editor's plugin id).
        /// </summary>
        public string ID { get; set; } = "Verilog";

        /// <summary>Compile options the user typed in the project property tab.</summary>
        public string CompileOption { get; set; } = "";
    }
}
