using System;
using System.Collections.Generic;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects.Variables;
using SystemVerilogCore.Verilog.Items;
using SystemVerilogCore.Verilog.Statements.SystemTask;

namespace SystemVerilogCore.Verilog
{
    /// <summary>
    /// The per-project settings the parser reads.
    ///
    /// <para>
    /// <b>This is the only settings type.</b> It used to implement two
    /// contracts: <c>Projects.IVerilogProjectSettings</c> (a view that could
    /// only carry values the UI-free assembly knew about) and
    /// <c>IVerilogParserSettings</c> (the parser-facing view, which added the
    /// members typed with parser types). Both existed because the parser lived
    /// in another assembly and the UI-free one could not name its types. The
    /// parser has since moved here, so a contract whose only implementor is
    /// this class buys nothing: it adds a cast at every read site and hides the
    /// type the reader needs. Both were removed and the members are named
    /// directly.
    /// </para>
    ///
    /// <para>
    /// Hosts still differ, but not by implementing a settings interface. The
    /// host-specific behaviour is a set of delegates
    /// (<see cref="RootPathProvider"/> / <see cref="RelativePathProvider"/> /
    /// <see cref="ModuleInstanceCandidateFactory"/> /
    /// <see cref="KeywordCandidateAppender"/> /
    /// <see cref="AutoCompleteTargetResolver"/>), each with a working default,
    /// so a host with no editor supplies none of them. The language server
    /// constructs this class as-is.
    /// </para>
    /// </summary>
    public class VerilogProjectSettings
    {
        // ---- identity -----------------------------------------------------

        /// <summary>
        /// Identifier used when the settings are serialised into the project
        /// file. The editor passes its plugin id; a host with no project file
        /// passes anything stable. It is also this settings' <c>.setup.yaml</c>
        /// section key.
        /// </summary>
        public string ID { get; set; } = "Verilog";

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
        /// <remarks>
        /// A mutable <see cref="Dictionary{TKey,TValue}"/> rather than an
        /// <c>IReadOnlyDictionary</c>: it used to be both, the read-only view
        /// being an explicit interface implementation. With the settings
        /// contracts gone there is one member, and the host that adds entries
        /// is the one that owns the table.
        /// </remarks>
        public Dictionary<string, Macro> Macros { get; } = new Dictionary<string, Macro>();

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
        // Host hooks, not settings: the insertion text (a whole instantiation, a
        // begin/end skeleton) and the identifier-chain walk are presentation
        // choices. Each hook has a default, so a host with no editor (the
        // language server) supplies none of them and still gets the same
        // expansion the editor does.

        /// <summary>
        /// The candidate that inserts a whole module instantiation when accepted,
        /// or null when this host has no such expansion.
        /// </summary>
        public Func<string, Documents.VerilogAutocompleteCandidate?>? ModuleInstanceCandidateFactory { get; set; }

        /// <summary>
        /// The candidate for a block-opening keyword whose insertion text is a
        /// skeleton, or null when this host does not expand keywords.
        /// </summary>
        public Func<string, Documents.VerilogAutocompleteCandidate?>? KeywordCandidateFactory { get; set; }

        /// <summary>
        /// Appends every keyword candidate matching the caret's candidate word.
        /// The default is the parser's own keyword list.
        /// </summary>
        public Action<
            List<Documents.VerilogAutocompleteCandidate>,
            string,
            int,
            int,
            bool,
            Func<Documents.VerilogAutocompleteCandidate, bool>>? KeywordCandidateAppender { get; set; }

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

        /// <summary>
        /// A candidate that inserts a whole module instantiation when accepted,
        /// or null when this host has no such expansion.
        /// </summary>
        /// <remarks>
        /// The text generation is UI-free (<see cref="Snippets.SnippetBuilder"/>),
        /// so a host gets the same expansion whether or not it supplies
        /// <see cref="ModuleInstanceCandidateFactory"/>.
        /// </remarks>
        public Documents.VerilogAutocompleteCandidate? CreateModuleInstanceCandidate(
            string moduleName) =>
            ModuleInstanceCandidateFactory?.Invoke(moduleName)
            // Default: a snippet candidate that inserts a whole instantiation.
            // A host that wants a different presentation supplies the factory.
            ?? Snippets.SnippetBuilder.CreateModuleInstanceCandidate(
                this, moduleName);

        /// <summary>
        /// The candidate for a block-opening keyword whose insertion text is a
        /// skeleton (<c>begin</c> -&gt; <c>begin</c> / <c>end</c>), or null when
        /// this host does not expand keywords.
        /// </summary>
        public Documents.VerilogAutocompleteCandidate? CreateKeywordCandidate(
            string keyword) => KeywordCandidateFactory?.Invoke(keyword);

        /// <summary>
        /// Appends every keyword candidate matching the candidate word.
        /// </summary>
        public void AppendKeywordCandidates(
            List<Documents.VerilogAutocompleteCandidate> items,
            string candidate,
            int candidateStartIndex,
            int lineStartIndex,
            bool systemVerilog,
            Func<Documents.VerilogAutocompleteCandidate, bool> itemFilter)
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

        /// <summary>
        /// Resolves the completion target at <paramref name="index"/>: the
        /// enclosing name space, the element the identifier chain ends at, and
        /// the candidate word being typed.
        /// </summary>
        public bool GetAutoCompleteTarget(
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

            return ResolveAutoCompleteTarget(
                item, parsedDocument, index,
                out nameSpace, out element, out candidate, out candidateStartIndex);
        }

        /// <summary>
        /// The default identifier-chain walk: resolves the enclosing name space,
        /// the element the chain before the caret ends at, and the word being
        /// typed.
        /// </summary>
        /// <remarks>
        /// This is the parser's own tokenising logic (it walks the line with
        /// <see cref="WordScanner"/> and resolves the chain with
        /// <see cref="Expressions.NameReference"/>), so it belongs here rather than
        /// in a host. The editor used to implement it in its data layer, which is
        /// what made the completion path reference the editor assembly.
        /// </remarks>
        private static bool ResolveAutoCompleteTarget(
            Documents.IVerilogSourceFile item,
            ParsedDocument parsedDocument,
            int index,
            out NameSpace? nameSpace,
            out INamedElement? element,
            out string candidate,
            out int candidateStartIndex)
        {
            candidate = "";
            candidateStartIndex = 0;
            nameSpace = null;
            element = null;

            Documents.IVerilogTextDocument? codeDocument = item.VerilogTextDocument;
            if (item.VerilogParsedResult == null) return false;
            if (codeDocument == null) return false;
            if (index < 0) index = 0;
            if (index > codeDocument.Length) index = codeDocument.Length;

            int line = codeDocument.GetLineAt(index);
            int lineStartIndex = codeDocument.GetLineStartIndex(line);
            string lineText = codeDocument.CreateString(
                lineStartIndex, codeDocument.GetLineLength(line));
            lineText = lineText.Substring(0, index - lineStartIndex);
            candidateStartIndex = lineStartIndex;

            bool ret = true;
            if (index != 0)
            {
                // The caret right after a space / tab has no dot context: the
                // callers use that to decide whether to fall back to the plain
                // namespace listing.
                char preChar = codeDocument.GetCharAt(index - 1);
                if (preChar == ' ' || preChar == '\t') ret = false;
            }

            // Completion is also offered inside comments, so the comment opener
            // is dropped from the text used for the chain walk.
            int commentIndex = lineText.LastIndexOf("/*", StringComparison.Ordinal);
            if (commentIndex > 0)
            {
                lineText = lineText.Substring(commentIndex + 2);
                candidateStartIndex += commentIndex + 2;
            }
            commentIndex = lineText.LastIndexOf("//", StringComparison.Ordinal);
            if (commentIndex > 0)
            {
                lineText = lineText.Substring(commentIndex + 2);
                candidateStartIndex += commentIndex + 2;
            }

            int blockStartIndex = 0;
            int blockEndIndex = 0;
            {
                Documents.IVerilogTextDocument document =
                    new Documents.PlainTextDocument(lineText);
                WordScanner word = new(document, parsedDocument, parsedDocument.SystemVerilog);

                List<(string, int)> words = new();
                while (!word.Eof)
                {
                    if (General.IsIdentifier(word.Text))
                    {
                        words.Add((word.Text, word.RootIndex));
                        word.MoveNext();
                        if (word.Text == "::" || word.Text == "->" || word.Text == ".")
                        {
                            words.Add((word.Text, word.RootIndex));
                            word.MoveNext();
                        }
                        else
                        {
                            if (word.Eof) break;
                            words.Clear();
                        }
                    }
                    else
                    {
                        words.Add((word.Text, word.RootIndex));
                        word.MoveNext();
                        if (word.Eof) break;
                        words.Clear();
                    }
                }

                (string, int) lastWord;
                if (words.Count == 0)
                {
                    lastWord = ("", 0);
                }
                else if (words[^1].Item1 is "." or "::" or "->")
                {
                    // caret right after a separator: the candidate word is empty
                    lastWord = ("", words[^1].Item2 + words[^1].Item1.Length);
                    blockEndIndex = words[^1].Item2;
                    blockStartIndex = words[0].Item2;
                }
                else
                {
                    lastWord = words[^1];
                    blockStartIndex = words[0].Item2;
                    blockEndIndex = words.Count > 2 ? words[^2].Item2 : blockStartIndex;
                }

                candidate = lastWord.Item1;
                candidateStartIndex += lastWord.Item2;
            }

            {
                // The name space must be resolved from the LINE start, because the
                // caret offset does not match the last parsed document.
                IndexReference iref = IndexReference.Create(parsedDocument.IndexReference, lineStartIndex);
                nameSpace = parsedDocument.GetNameSpace(iref);
            }

            string elementText = lineText.Substring(blockStartIndex, blockEndIndex - blockStartIndex);
            if (nameSpace != null && elementText.Length != 0)
            {
                Documents.IVerilogTextDocument document =
                    new Documents.PlainTextDocument(elementText);
                WordScanner word = new(document, parsedDocument, parsedDocument.SystemVerilog);

                Expressions.NameReference? nameReference =
                    Expressions.NameReference.ParseCreate(word, nameSpace, true);
                if (nameReference != null)
                {
                    (element, _) = nameReference.GetElement(nameSpace);
                }

                // A module / interface instance stands for the block it
                // instantiates, so its members are the block's members.
                if (element is Items.IBuildingBlockInstantiation instantiation)
                {
                    element = instantiation.GetInstancedBuildingBlock();
                }
            }

            if (candidate.Length == 0)
            {
                // Undefined macro: "`name" is a candidate the project may define.
                int wordIndex = index;
                while (wordIndex > 0)
                {
                    char preChar = codeDocument.GetCharAt(wordIndex - 1);
                    if (preChar is ' ' or '\r' or '\n' or '\t') break;
                    wordIndex--;
                }
                if (wordIndex >= codeDocument.Length) return ret;
                if (codeDocument.GetCharAt(wordIndex) != '`') return ret;

                int lastIndex = wordIndex;
                while (lastIndex + 1 < codeDocument.Length)
                {
                    char nextChar = codeDocument.GetCharAt(lastIndex + 1);
                    if (nextChar is ' ' or '\r' or '\n' or '\t') break;
                    lastIndex++;
                }
                candidate = codeDocument.CreateString(wordIndex, lastIndex - wordIndex + 1);
                candidateStartIndex = wordIndex;
            }

            return ret;
        }

        /// <summary>
        /// The plain keyword candidates: every keyword of the language whose name
        /// starts with <paramref name="candidate"/>.
        /// </summary>
        private static void AppendDefaultKeywordCandidates(
            List<Documents.VerilogAutocompleteCandidate> items,
            string candidate,
            Func<Documents.VerilogAutocompleteCandidate, bool> itemFilter)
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
        /// saved.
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

        // ---- .setup.yaml ---------------------------------------------------

        /// <summary>
        /// Name of the settings file placed at a workspace root.
        /// </summary>
        /// <remarks>
        /// The leading dot keeps it out of the way in a file listing, and the
        /// double extension says what the file is (project settings) and what it
        /// contains (YAML), so an editor highlights it as YAML.
        /// </remarks>
        public const string SetupFileName = ".setup.yaml";

        /// <summary>
        /// Reads <c>.setup.yaml</c> from <paramref name="rootPath"/> and applies
        /// every section it contains.
        /// </summary>
        /// <param name="rootPath">The workspace root to look in.</param>
        /// <param name="errorMessage">
        /// Null on success (or when there is no file), otherwise why a section
        /// could not be used. A section that fails leaves its own settings
        /// unchanged; the other sections are still applied.
        /// </param>
        /// <returns>True when a file was found and applied.</returns>
        public bool LoadSetupFile(string? rootPath, out string? errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrEmpty(rootPath)) return false;

            string path = System.IO.Path.Combine(rootPath, SetupFileName);
            if (!System.IO.File.Exists(path)) return false;

            string text;
            try
            {
                text = System.IO.File.ReadAllText(path);
            }
            catch (Exception ex)
            {
                // An unreadable file must not break the parse.
                errorMessage = ex.Message;
                return false;
            }

            ApplySetupYaml(text, out errorMessage);
            return true;
        }

        /// <summary>
        /// Writes <c>.setup.yaml</c> into <paramref name="rootPath"/>.
        /// </summary>
        /// <remarks>
        /// The file is the primary form of these settings: a workspace carries its
        /// configuration next to its sources, so opening it in the editor or in
        /// VS Code gives the same parse. Written with LF and no BOM, because the
        /// file is meant to be committed and diffed.
        /// </remarks>
        /// <param name="rootPath">The project root to write into.</param>
        /// <param name="errorMessage">Null on success, otherwise why it failed.</param>
        /// <returns>True when the file was written.</returns>
        public bool SaveSetupFile(string? rootPath, out string? errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrEmpty(rootPath)) return false;

            try
            {
                string path = System.IO.Path.Combine(rootPath, SetupFileName);
                string yaml = ToSetupYaml();
                System.IO.File.WriteAllText(path, yaml, new System.Text.UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Applies the YAML body of a <c>.setup.yaml</c> file to this settings
        /// object and to the registered plugin sections.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The file is a map of section id to body. This settings object's own
        /// section is applied to <c>this</c> (so a second project never receives
        /// the first project's values); every other section is handed to the
        /// <see cref="IVerilogSetupSection"/> registered under that id.
        /// </para>
        /// <para>
        /// A section the file does not mention keeps its defaults, and a section id
        /// nobody registered is ignored, so a file written by a build with more
        /// plugins still loads. A section that fails leaves its own settings
        /// unchanged; the other sections are still applied.
        /// </para>
        /// </remarks>
        /// <param name="yamlText">The file content.</param>
        /// <param name="errorMessage">Null on success, otherwise the failures.</param>
        /// <returns>True when the file was understood (even if a section failed).</returns>
        public bool ApplySetupYaml(string? yamlText, out string? errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(yamlText)) return true;

            Dictionary<string, string>? sections;
            try
            {
                sections = ParseSetupSections(yamlText);
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
            if (sections == null) return true;

            List<string> problems = new();

            if (sections.TryGetValue(ID, out string? ownBody))
            {
                string? problem = new VerilogCoreSetupSection(this).Load(ownBody);
                if (problem != null) problems.Add(ID + ": " + problem);
            }

            foreach (IVerilogSetupSection section in VerilogSetupSections.All)
            {
                // The core's own section is applied above; the registry holds the
                // plugins' (and a host that registers the core's id again would
                // otherwise apply it twice).
                if (string.Equals(section.ID, ID, StringComparison.Ordinal)) continue;
                if (!sections.TryGetValue(section.ID, out string? body)) continue;

                string? problem;
                try
                {
                    problem = section.Load(body);
                }
                catch (Exception ex)
                {
                    problem = ex.Message;
                }
                if (problem != null) problems.Add(section.ID + ": " + problem);
            }

            if (problems.Count != 0) errorMessage = string.Join(" / ", problems);
            return true;
        }

        /// <summary>
        /// Splits a <c>.setup.yaml</c> body into section id to YAML body.
        /// </summary>
        /// <remarks>
        /// The sections are read as a map of key to <b>raw YAML</b> rather than
        /// deserialised here: the core does not know the settings' types, and each
        /// section deserialises its own body. A section with no body becomes an
        /// empty string (so a section can be "present but all defaults").
        /// </remarks>
        private static Dictionary<string, string>? ParseSetupSections(string yamlText)
        {
            YamlDotNet.RepresentationModel.YamlStream stream = new();
            using (System.IO.StringReader reader = new(yamlText))
            {
                stream.Load(reader);
            }
            if (stream.Documents.Count == 0) return null;

            if (stream.Documents[0].RootNode is not YamlDotNet.RepresentationModel.YamlMappingNode root)
            {
                throw new FormatException("the file must be a map of section id to settings");
            }

            Dictionary<string, string> sections = new(StringComparer.Ordinal);
            YamlDotNet.Serialization.SerializerBuilder serializer =
                new YamlDotNet.Serialization.SerializerBuilder();

            foreach (KeyValuePair<YamlDotNet.RepresentationModel.YamlNode,
                                  YamlDotNet.RepresentationModel.YamlNode> entry in root.Children)
            {
                if (entry.Key is not YamlDotNet.RepresentationModel.YamlScalarNode key) continue;

                // Re-serialise the body so the section can deserialise it with its
                // own type (the core cannot know that type).
                string body = entry.Value is YamlDotNet.RepresentationModel.YamlScalarNode
                    ? ((YamlDotNet.RepresentationModel.YamlScalarNode)entry.Value).Value ?? ""
                    : serializer.Build().Serialize(entry.Value);
                sections[key.Value ?? ""] = body;
            }
            return sections;
        }

        /// <summary>
        /// Parses the YAML body of the core's own section.
        /// </summary>
        /// <param name="yamlText">The section body.</param>
        /// <param name="errorMessage">Null on success, otherwise the YAML error.</param>
        /// <returns>The parsed setup, or null when the YAML is malformed.</returns>
        public static VerilogProjectSettingsSetup? ParseCoreSetupYaml(
            string? yamlText, out string? errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(yamlText)) return new VerilogProjectSettingsSetup();

            try
            {
                return new YamlDotNet.Serialization.DeserializerBuilder()
                    .WithNamingConvention(
                        YamlDotNet.Serialization.NamingConventions.CamelCaseNamingConvention.Instance)
                    .IgnoreUnmatchedProperties()
                    .Build()
                    .Deserialize<VerilogProjectSettingsSetup>(yamlText);
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return null;
            }
        }

        /// <summary>
        /// The YAML body a <c>.setup.yaml</c> file should contain for these
        /// settings, so a host can write one.
        /// </summary>
        /// <remarks>
        /// One block per section, keyed by its id: this settings' own section plus
        /// every registered plugin section. A section that has nothing to save is
        /// left out, so the file stays short.
        /// </remarks>
        public string ToSetupYaml()
        {
            System.Text.StringBuilder sb = new();

            List<IVerilogSetupSection> all = new() { new VerilogCoreSetupSection(this) };
            all.AddRange(VerilogSetupSections.All);

            foreach (IVerilogSetupSection section in all)
            {
                string? body;
                try
                {
                    body = section.Save();
                }
                catch (Exception)
                {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(body)) continue;

                sb.Append(section.ID).Append(':').Append('\n');
                foreach (string line in body.Replace("\r\n", "\n").Split('\n'))
                {
                    if (line.Length == 0) continue;
                    sb.Append("  ").Append(line).Append('\n');
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// The persisted shape of the core's own section of <c>.setup.yaml</c>.
    /// </summary>
    public class VerilogProjectSettingsSetup
    {
        /// <summary>Compile options the user typed in the project property tab.</summary>
        public string CompileOption { get; set; } = "";
    }

    /// <summary>
    /// The core's own <c>.setup.yaml</c> section: the settings the parser itself
    /// owns.
    /// </summary>
    /// <remarks>
    /// A plugin adds its settings by registering its own
    /// <see cref="IVerilogSetupSection"/>; it never touches this type, so a
    /// plugin's settings stay in the plugin's assembly.
    /// </remarks>
    public sealed class VerilogCoreSetupSection : IVerilogSetupSection
    {
        private readonly VerilogProjectSettings settings;

        public VerilogCoreSetupSection(VerilogProjectSettings settings)
        {
            this.settings = settings;
        }

        /// <summary>
        /// The section key. The editor's plugin id is <c>Verilog</c>, so the file
        /// keeps the same key it used in the project file.
        /// </summary>
        public string ID => settings.ID;

        /// <inheritdoc />
        public string? Load(string yaml)
        {
            VerilogProjectSettingsSetup? setup =
                VerilogProjectSettings.ParseCoreSetupYaml(yaml, out string? errorMessage);
            if (setup == null) return errorMessage;
            settings.ApplySetup(setup);
            return errorMessage;
        }

        /// <inheritdoc />
        public string? Save()
        {
            return new YamlDotNet.Serialization.SerializerBuilder()
                .WithNamingConvention(
                    YamlDotNet.Serialization.NamingConventions.CamelCaseNamingConvention.Instance)
                .Build()
                .Serialize(settings.ToSetup());
        }
    }
}
