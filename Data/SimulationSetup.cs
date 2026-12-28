using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Projects;
using SystemVerilogCore.Parsing;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;
using SystemVerilogCore.Verilog.DataObjects.DataTypes;
using SystemVerilogCore.Verilog.DataObjects.Variables;
using SystemVerilogCore.Verilog.Items;

namespace SystemVerilogCore.Data
{
    /// <summary>
    /// The files a simulator would compile for one design, collected by walking
    /// the instance hierarchy.
    ///
    /// <para>
    /// <b>Why this lives here.</b> Collecting the file list is a question about
    /// the parse results - which module instantiates which, which package a file
    /// imports, which class it references - so it belongs with the parser, not
    /// with a host. It used to sit in the editor plugin and walk the editor's
    /// item tree, which is why the language server could not collect a setup
    /// without borrowing the editor's items.
    /// </para>
    ///
    /// <para>
    /// <b>Two jobs.</b> A design can instantiate two different modules of the
    /// same name (one per parameter override), and one workspace can reference
    /// another project's modules (<c>// @project</c>) that must be compiled
    /// separately and linked as a library. So the collected information is
    /// per-project: <see cref="RootSetup"/> owns one <see cref="SimulationSetup"/>
    /// per project in <see cref="ProjectSetups"/>, and
    /// <see cref="ExternalProjectReferences"/> records which setup references
    /// which (the edges a split compile needs).
    /// </para>
    ///
    /// <para>
    /// <b>How a referenced project is entered is on the project, not on the
    /// edge.</b> Project A may instantiate several modules of project B, each in
    /// a different file of B:
    /// <code>
    /// B0 // @project B
    /// u_b0();
    /// B1 // @project B
    /// u_b1();
    /// </code>
    /// B is ONE compile unit (one setup, shared by both edges), and it is entered
    /// twice - <see cref="EntryPoints"/> holds both, with the instance path each
    /// was reached at. An edge therefore records only "A references B"; it does
    /// not duplicate the tops, which is what used to collapse two entries into
    /// one.
    /// </para>
    ///
    /// <para>
    /// <b>Files, not nodes.</b> Every list holds <see cref="IVerilogSourceFile"/>:
    /// a simulator compiles source files, and an instance wrapper has no path of
    /// its own. <see cref="GetSourceFile"/> unwraps an instance to the file it was
    /// declared in.
    /// </para>
    ///
    /// <para>
    /// <b>Host-independent.</b> Logging goes through
    /// <see cref="IVerilogProject.Log"/>, project resolution through
    /// <see cref="IVerilogProject.ResolveProject"/>, settings through
    /// <see cref="IVerilogProject.Settings"/> and files through
    /// <see cref="IVerilogSourceFile"/>. Nothing here names a host type, which is
    /// what lets the editor and the language server collect the same list.
    /// </para>
    /// </summary>
    public class SimulationSetup
    {
        protected SimulationSetup() { }

        /// <summary>
        /// Every way this setup is entered: the building blocks a simulator
        /// elaborates for this project, and the instance path each was reached
        /// at.
        /// </summary>
        /// <remarks>
        /// A list, not a single top. Project A may instantiate several different
        /// modules of project B - and they need not live in the same file:
        /// <code>
        /// B0 // @project B
        /// u_b0();
        /// B1 // @project B
        /// u_b1();
        /// </code>
        /// Both are tops of B's compile, so B's setup holds two entry points.
        /// Keeping one <c>TopName</c> silently dropped the second, which is what
        /// made a referenced project look like a single-module library.
        /// </remarks>
        public List<EntryPoint> EntryPoints = new();

        /// <summary>
        /// The FIRST entry point's building block name, or "" when this setup has
        /// none (a project reached only through a package / class / include).
        /// </summary>
        /// <remarks>
        /// A convenience for the host that prints "top: ...", not the whole
        /// answer: read <see cref="EntryPoints"/> when every top matters.
        /// </remarks>
        public string TopName => EntryPoints.Count == 0 ? string.Empty : EntryPoints[0].TopName;

        /// <summary>The FIRST entry point's file, or null when there is none.</summary>
        public IVerilogSourceFile? TopFile => EntryPoints.Count == 0 ? null : EntryPoints[0].TopFile;

        /// <summary>
        /// Records that this setup is entered at <paramref name="topName"/>
        /// through <paramref name="file"/>, reached at
        /// <paramref name="instancePath"/>.
        /// </summary>
        /// <remarks>
        /// De-duplicated on (top, path): the same module reached twice by the same
        /// path is one entry point, but the same module reached at two paths is
        /// two - a backend needs every path to place the hierarchy.
        /// </remarks>
        private void AddEntryPoint(
            IVerilogSourceFile? file, string topName, string instancePath)
        {
            if (string.IsNullOrEmpty(topName)) return;
            string path = instancePath ?? string.Empty;

            foreach (EntryPoint existing in EntryPoints)
            {
                if (!string.Equals(existing.TopName, topName, StringComparison.Ordinal)) continue;
                if (!string.Equals(existing.InstancePath, path, StringComparison.Ordinal)) continue;
                return;
            }

            EntryPoints.Add(new EntryPoint
            {
                TopFile = file,
                TopName = topName,
                InstancePath = path,
            });
        }

        /// <summary>One way a setup is entered: a building block to elaborate.</summary>
        public sealed class EntryPoint
        {
            /// <summary>The file that declares the block.</summary>
            public IVerilogSourceFile? TopFile;

            /// <summary>The building block a simulator elaborates.</summary>
            public string TopName = string.Empty;

            /// <summary>
            /// The instance path from the root's top, or the top's own name for
            /// the root's entry point.
            /// </summary>
            public string InstancePath = string.Empty;
        }

        /// <summary>Source files this project contributes to the compile list.</summary>
        public List<IVerilogSourceFile> Files = new();

        /// <summary>Headers this project's files include.</summary>
        public List<IVerilogSourceFile> IncludeFiles = new();

        /// <summary>Directories the simulator needs on its include path.</summary>
        public List<string> IncludePaths = new();

        /// <summary>Files that provide an imported package (a role, not a separate compile).</summary>
        public List<IVerilogSourceFile> ImportFiles = new();

        /// <summary>Files that declare a class this project uses.</summary>
        public List<IVerilogSourceFile> ClassFiles = new();

        /// <summary>True when a reference could not be resolved (the setup is unusable).</summary>
        public bool Failed = false;

        /// <summary>
        /// For each file that needs one, the <c>typedef class X;</c> lines to
        /// prepend so that mutually referencing classes compile.
        /// </summary>
        /// <remarks>
        /// A backend inserts these when it writes the compile list; the collector
        /// only reports what is needed.
        /// </remarks>
        public Dictionary<IVerilogSourceFile, string> RequiredForwardDeclarations = new();

        /// <summary>Directories a backend passes as library search paths.</summary>
        public List<string> ExternalLibraryPathList = new();

        /// <summary>
        /// References that could not be resolved, as
        /// <c>RelativePath:Name</c> so the log shows where they came from.
        /// </summary>
        public List<string> UnfoundModules = new();

        /// <summary>
        /// Why this setup could not be collected completely, or empty when it
        /// describes the whole design.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>An incomplete list is not a successful one.</b> The collector walks
        /// the INSTANCE tree, and an instance is a different design from its
        /// module's plain parse: <c>child #(.W(4)) u_a()</c> and
        /// <c>child #(.W(8)) u_b()</c> select different <c>generate</c> branches,
        /// so they reach different files. Reading the file's plain parse for one
        /// of them silently drops that branch's files from the compile list.
        /// </para>
        /// <para>
        /// When the parameter-applied parse of an instance is not available (and
        /// cannot be produced here), there is no honest answer, so
        /// <see cref="Create(IVerilogSourceFile?, string)"/> refuses to return a
        /// setup at all and these reasons say why. A backend that receives a
        /// short list cannot tell it is short - which is why the alternative
        /// (answer with the un-overridden parse) is the worse choice.
        /// </para>
        /// </remarks>
        public List<string> IncompleteReasons { get; } = new();

        /// <summary>True when <see cref="IncompleteReasons"/> has an entry.</summary>
        public bool Incomplete => IncompleteReasons.Count > 0;

        /// <summary>
        /// Records that this collection could not be completed, and why.
        /// </summary>
        /// <remarks>
        /// Stored on the ROOT setup: a reason found while walking a referenced
        /// project makes the whole compile list untrustworthy, and
        /// <see cref="Create(IVerilogSourceFile?, string)"/> only looks at the
        /// setup it returns.
        /// </remarks>
        private static void AddIncomplete(SimulationSetup setup, string reason)
        {
            SimulationSetup root = setup.RootSetup ?? setup;
            if (root.IncompleteReasons.Contains(reason)) return;
            root.IncompleteReasons.Add(reason);
            root.Log("incomplete: " + reason);
        }

        /// <summary>The project this setup collects for.</summary>
        public IVerilogProject? Project;

        /// <summary>
        /// The setups of the projects this setup references (the edges of a split
        /// compile). The setups themselves live in <see cref="ProjectSetups"/>, so
        /// one project has exactly one setup however many places reference it.
        /// </summary>
        public List<ExternalProjectReference> ExternalProjectReferences = new();

        /// <summary>This setup's root: the one that owns <see cref="ProjectSetups"/>.</summary>
        public SimulationSetup? RootSetup;

        /// <summary>One setup per project, shared by every reference to it.</summary>
        public Dictionary<IVerilogProject, SimulationSetup> ProjectSetups = new();

        /// <summary>
        /// A reference from one setup to another project's setup: the edge of a
        /// split compile.
        /// </summary>
        /// <remarks>
        /// <b>The edge holds no tops of its own.</b> Which blocks are elaborated
        /// in the referenced project, and at which instance paths, is a fact about
        /// that project's compile - it is <see cref="SimulationSetup.EntryPoints"/>
        /// on <see cref="Setup"/>. Keeping a copy here (the old single
        /// <c>TopName</c> / <c>InstancePath</c> pair) meant the edge and the setup
        /// could disagree, and the one-top shape silently dropped a second
        /// instantiation of a different module of the same project.
        /// </remarks>
        public class ExternalProjectReference
        {
            /// <summary>The referenced project.</summary>
            public IVerilogProject? Project;

            /// <summary>
            /// Its setup (the shared instance from <see cref="ProjectSetups"/>).
            /// </summary>
            /// <remarks>
            /// One setup per project, shared by every edge to it: a project is one
            /// compile unit, so two instantiations of two of its modules do not
            /// split its file list. Their two entry points are recorded on the
            /// setup, not on the edge.
            /// </remarks>
            public SimulationSetup? Setup;
        }

        /// <summary>
        /// Where <paramref name="file"/> lives on disk, or null.
        /// </summary>
        /// <remarks>
        /// The list spans projects, so the top project's root cannot resolve a
        /// file that belongs to a referenced project; each file is asked of the
        /// project that owns it.
        /// </remarks>
        public static string? GetAbsolutePath(IVerilogSourceFile? file)
        {
            if (file == null) return null;
            IVerilogProject? owner = null;
            try { owner = file.VerilogProject; } catch { owner = null; }
            if (owner == null) return null;
            try
            {
                return owner.GetAbsolutePath(file.FileRelativePath);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Every file a simulator must compile, in dependency order: referenced
        /// projects first (their modules are what this project instantiates), then
        /// this project's own.
        /// </summary>
        public List<IVerilogSourceFile> GetAllFiles()
        {
            List<IVerilogSourceFile> results = new();
            CollectAllFiles(this, results, new List<SimulationSetup>());
            return results;
        }

        private static void CollectAllFiles(
            SimulationSetup setup, List<IVerilogSourceFile> results, List<SimulationSetup> visited)
        {
            if (visited.Contains(setup)) return;
            visited.Add(setup);

            foreach (ExternalProjectReference reference in setup.ExternalProjectReferences)
            {
                if (reference.Setup == null) continue;
                CollectAllFiles(reference.Setup, results, visited);
            }
            foreach (IVerilogSourceFile file in setup.Files)
            {
                if (!results.Contains(file)) results.Add(file);
            }
        }

        /// <summary>
        /// Every include directory the compile needs (this project's, then the
        /// referenced projects').
        /// </summary>
        public List<string> GetAllIncludePaths()
        {
            List<string> results = new();
            CollectIncludePaths(this, results, new List<SimulationSetup>());
            return results;
        }

        private static void CollectIncludePaths(
            SimulationSetup setup, List<string> results, List<SimulationSetup> visited)
        {
            if (visited.Contains(setup)) return;
            visited.Add(setup);

            foreach (string path in setup.IncludePaths)
            {
                if (!results.Contains(path)) results.Add(path);
            }
            foreach (ExternalProjectReference reference in setup.ExternalProjectReferences)
            {
                if (reference.Setup == null) continue;
                CollectIncludePaths(reference.Setup, results, visited);
            }
        }

        // ---- collection ------------------------------------------------------

        /// <summary>
        /// Collects the compile list for <paramref name="buildingBlockName"/>
        /// declared in <paramref name="file"/>, or null when the file has no parse
        /// result or does not declare that block.
        /// </summary>
        /// <param name="file">
        /// The file to start from. It may be an instance (an on-demand parse of
        /// one instantiated block, with that instance's parameter overrides
        /// applied), which is what the hierarchy has when the target module was
        /// reached through an instantiation.
        /// </param>
        /// <param name="buildingBlockName">
        /// Which block to walk. Required because a file can declare several, and
        /// the first non-class block of a base parse is not necessarily the
        /// instantiated one.
        /// </param>
        public static SimulationSetup? Create(IVerilogSourceFile? file, string buildingBlockName)
            => Create(file, buildingBlockName, out _);

        /// <summary>
        /// Collects the compile list, and hands back the partial setup when it
        /// could not be completed.
        /// </summary>
        /// <param name="incomplete">
        /// The partial setup when the answer is known to be short, or null when
        /// the setup was returned complete. <b>Never a setup to use</b> - it is
        /// only there so the caller can say WHY there is no answer
        /// (<see cref="IncompleteReasons"/> / <see cref="Messages"/>), instead of
        /// reporting a bare "could not be collected".
        /// </param>
        /// <remarks>
        /// <b>A short list must not be shown as the list.</b> The collector walks
        /// the instance tree, so a node whose parameter-applied parse is missing,
        /// a depth cap that cut the walk and an index-only parse all produce a
        /// list that is missing files - and a backend reading it cannot tell. So
        /// the answer is still "no setup"; what this overload adds is the reason,
        /// which the row shows instead of silently returning nothing.
        /// </remarks>
        public static SimulationSetup? Create(
            IVerilogSourceFile? file, string buildingBlockName, out SimulationSetup? incomplete)
        {
            incomplete = null;
            if (file == null || string.IsNullOrEmpty(buildingBlockName)) return null;

            ParsedDocument? topParsedDocument = file.VerilogParsedResult as ParsedDocument;
            if (topParsedDocument?.Root == null) return null;
            if (!topParsedDocument.Root.BuildingBlocks.ContainsKey(buildingBlockName)) return null;

            SimulationSetup setup = new();
            setup.Project = file.VerilogProject;
            if (setup.Project != null) setup.ProjectSetups[setup.Project] = setup;

            // The entry file must be in Files: the simulator compiles SOURCE files
            // and nothing else adds the top file (the walk below only adds what it
            // reaches through references).
            IVerilogSourceFile topSourceFile = GetSourceFile(file);
            if (!setup.Files.Contains(topSourceFile)) setup.Files.Add(topSourceFile);

            // The root's entry point is the requested block, at the block's own
            // name (the caller walks it as the top).
            setup.AddEntryPoint(file, buildingBlockName, buildingBlockName);

            SearchTraversal traversal = new();
            // The root is the requested block of the file as parsed for THIS
            // request: a plain file parse has no overrides, an instance wrapper
            // carries its own (the menu passes the instance's file when the node
            // is an instance), so the identity comes from the parse result.
            SearchHier(
                file, buildingBlockName, traversal, setup, buildingBlockName,
                (topParsedDocument.ParameterOverrides is { Count: > 0 } rootOverrides)
                    ? rootOverrides
                    : null);

            // The depth cap stops a pathological chain, and a stopped walk is a
            // short file list. Reported like any other incomplete reason (see
            // IncompleteReasons) instead of being returned as if it were the
            // whole design.
            if (traversal.Truncated)
            {
                AddIncomplete(setup,
                    "the hierarchy walk hit its depth cap of " + MaxSearchDepth
                    + " levels, so the levels below it were not collected");
            }

            // Classes referenced by the collected class files pull in more class
            // files. Bounded because a circular reference (A -> B -> A) would
            // otherwise alternate batches forever.
            List<IVerilogSourceFile> targetClassFiles = setup.ClassFiles.ToList();
            int loopCount = 0;
            while (true)
            {
                if (++loopCount > 1000) break;

                List<IVerilogSourceFile> newClassFiles = new();
                foreach (IVerilogSourceFile classFile in targetClassFiles)
                {
                    ParsedDocument? parsed = classFile.VerilogParsedResult as ParsedDocument;
                    VerilogProjectSettings? settings = classFile.ProjectSettings;
                    if (parsed == null || settings == null) continue;

                    foreach (string className in parsed.ReferencedUnitNameSpace)
                    {
                        IVerilogSourceFile? found = settings.UnitNameSpace.GetFile(className) as IVerilogSourceFile;
                        if (found != null
                            && !newClassFiles.Contains(found)
                            && !setup.ClassFiles.Contains(found))
                        {
                            newClassFiles.Add(found);
                        }
                    }
                }
                if (newClassFiles.Count == 0) break;
                foreach (IVerilogSourceFile found in newClassFiles)
                {
                    if (!setup.ClassFiles.Contains(found)) setup.ClassFiles.Add(found);
                }
                targetClassFiles = newClassFiles;
            }

            ReorderFilesByClassDependencies(setup);

            if (setup.Failed)
            {
                incomplete = setup;
                return null;
            }

            // <b>Do not answer with a list that is known to be short.</b>
            //
            // The reasons were recorded while walking (an instance whose
            // parameter-applied parse could not be obtained, a referenced project
            // that does not resolve). Returning the partial setup anyway would put
            // a plausible-looking file list in front of the user with nothing in it
            // saying a branch is missing - the failure mode this collector exists
            // to avoid. The reasons are in the log (see AddIncomplete) and in
            // Messages, so "why is there no answer" is answerable.
            if (setup.Incomplete)
            {
                incomplete = setup;
                return null;
            }

            foreach (string module in CollectUnfoundModules(setup, new List<SimulationSetup>()))
            {
                setup.Log(module + " unfound");
            }
            return setup;
        }

        /// <summary>
        /// Collects the compile list for <paramref name="file"/>'s first non-class
        /// block, or null when it declares none.
        /// </summary>
        public static SimulationSetup? Create(IVerilogSourceFile? file)
        {
            ParsedDocument? parsed = file?.VerilogParsedResult as ParsedDocument;
            BuildingBlock? block = FirstNonClassBlock(parsed);
            if (block == null) return null;
            return Create(file, block.Name);
        }

        /// <summary>
        /// Informational parser lines this setup collected.
        ///
        /// <para>
        /// These used to be written to <c>IVerilogProject.Log</c>, a sink that
        /// had no implementation: the language server returned null and every
        /// line was dropped. The lines are still worth having (they explain why
        /// a module ended up missing), so they are collected here and a host can
        /// read them. Nothing is load-bearing: an unread list costs one string.
        /// </para>
        /// </summary>
        public List<string> Messages { get; } = new();

        /// <summary>Records one informational line (see <see cref="Messages"/>).</summary>
        private void Log(string message) => Messages.Add(message);

        /// <summary>
        /// The first block a setup would walk for a whole file: the first one that
        /// is not a class / interface class / package.
        /// </summary>
        /// <remarks>
        /// A class or package is not something a simulator elaborates, so a file
        /// that declares one first still has a module to use as the top.
        /// </remarks>
        public static BuildingBlock? FirstNonClassBlock(ParsedDocument? parsedDocument)
        {
            if (parsedDocument?.Root == null) return null;
            foreach (BuildingBlock block in parsedDocument.Root.BuildingBlocks.Values)
            {
                if (block is Class) continue;
                if (block is InterfaceClass) continue;
                if (block is Package) continue;
                return block;
            }
            return null;
        }

        /// <summary>
        /// The unresolved references of this setup and of every referenced
        /// project's setup, each prefixed with the owning project's name.
        /// </summary>
        private static List<string> CollectUnfoundModules(
            SimulationSetup setup, List<SimulationSetup> visited)
        {
            List<string> results = new();
            if (visited.Contains(setup)) return results;
            visited.Add(setup);

            foreach (string module in setup.UnfoundModules)
            {
                string entry = setup.Project != null ? setup.Project.Name + ":" + module : module;
                if (!results.Contains(entry)) results.Add(entry);
            }
            foreach (ExternalProjectReference reference in setup.ExternalProjectReferences)
            {
                if (reference.Setup == null) continue;
                foreach (string entry in CollectUnfoundModules(reference.Setup, visited))
                {
                    if (!results.Contains(entry)) results.Add(entry);
                }
            }
            return results;
        }

        /// <summary>
        /// Orders each setup's files so that a referenced class is compiled before
        /// the files that reference it, absorbing circular references with
        /// <c>typedef class</c> forward declarations.
        /// </summary>
        private static void ReorderFilesByClassDependencies(SimulationSetup setup)
        {
            ReorderFilesByClassDependencies(setup, new List<SimulationSetup>());
        }

        private static void ReorderFilesByClassDependencies(
            SimulationSetup setup, List<SimulationSetup> visited)
        {
            if (visited.Contains(setup)) return;
            visited.Add(setup);

            // Align the referenced projects first, so the ordering below already
            // sees their final file lists.
            foreach (ExternalProjectReference reference in setup.ExternalProjectReferences)
            {
                if (reference.Setup == null) continue;
                ReorderFilesByClassDependencies(reference.Setup, visited);
            }

            try
            {
                ClassFileOrderResolver.Result result =
                    ClassFileOrderResolver.ResolveOrder(setup.Files, setup);
                if (result.OrderedFiles != null && result.OrderedFiles.Count > 0)
                {
                    setup.Files.Clear();
                    setup.Files.AddRange(result.OrderedFiles);
                }
                if (result.CyclicGroups != null)
                {
                    foreach (HashSet<IVerilogSourceFile> group in result.CyclicGroups)
                    {
                        List<string> names = new();
                        foreach (IVerilogSourceFile file in group)
                        {
                            try { names.Add(file.FileRelativePath); } catch { names.Add(file.Id); }
                        }
                        setup.Log(
                            "class circular reference detected (typedef class will be inserted): "
                            + string.Join(", ", names));
                    }
                }
                if (result.ForwardDeclarations != null && result.ForwardDeclarations.Count > 0)
                {
                    setup.RequiredForwardDeclarations = result.ForwardDeclarations;
                }
            }
            catch (Exception ex)
            {
                setup.Log("class file order resolver failed: " + ex.Message);
            }
        }

        /// <summary>
        /// The keys already walked. Two guards, and they are different:
        /// <see cref="Path"/> stops a cycle (the same building block reached again
        /// along the current chain), <see cref="Clean"/> memoises a subtree that
        /// turned out to be instance-path independent.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A permanent "visited" set (which this used to be) made a second instance
        /// path to the same module skip its whole subtree, so the files that only
        /// that path reached were missing. A path-local guard walks it again while
        /// still stopping real cycles.
        /// </para>
        /// <para>
        /// <b>The key carries the parameter overrides.</b> Two instantiations of
        /// the same module with different overrides are two different designs: a
        /// <c>generate if</c> branch selected by the parameter instantiates
        /// different modules, so the files they reach differ. Keying on the file
        /// alone made the second one a memoisation hit and its whole branch was
        /// silently dropped from the compile list.
        /// </remarks>
        private sealed class SearchTraversal
        {
            public List<string> Path = new();
            public HashSet<string> Clean = new(StringComparer.Ordinal);
            public bool Truncated;
        }

        /// <summary>Depth cap: a pathological self-reference cannot be stopped by key alone.</summary>
        /// <remarks>
        /// <b>This cap matters more than it used to.</b> The cycle guard keys on
        /// the instance identity (module plus parameter overrides), so a recursion
        /// whose parameters change at every level is no longer treated as a cycle -
        /// which is correct (it terminates) but means a pathological chain is
        /// stopped by this limit rather than by the cycle guard.
        /// </remarks>
        private const int MaxSearchDepth = 512;

        /// <summary>
        /// Walks one file's references and instantiations, collecting the files
        /// they reach.
        /// </summary>
        /// <param name="parameterOverrides">
        /// The parameter overrides this file is being walked AS, or null for a
        /// plain file parse. <b>Part of the identity</b>: two instantiations of
        /// the same module with different overrides are two different designs
        /// (a <c>generate if</c> branch selected by the parameter instantiates
        /// different modules), so their subtrees must both be walked.
        /// </param>
        private static void SearchHier(
            IVerilogSourceFile file,
            string buildingBlockName,
            SearchTraversal traversal,
            SimulationSetup setup,
            string path,
            Dictionary<string, Verilog.Expressions.Expression>? parameterOverrides = null)
        {
            // <b>The identity is the parse-cache key</b> (project + path + module
            // + parameter overrides), i.e. exactly what makes two parse results
            // interchangeable. The same function is used by the parse cache
            // (`ParsedDocument.KeyGenerator`), by the item tree's instance
            // identity (`VerilogInstanceItem.InstanceKey`) and by the hierarchy
            // walk's cycle guard, so this walk cannot disagree with them about
            // "is this the same node".
            //
            // It used to be `project:file.Id:block`, which ignores the overrides:
            // `child #(.W(4)) u_a()` and `child #(.W(8)) u_b()` produced the SAME
            // key, so the second branch was a memoisation hit and every file only
            // that branch reached was silently missing from the compile list.
            string visitedKey = ParsedDocument.KeyGenerator(
                file, buildingBlockName, parameterOverrides);

            // A subtree already walked from another instance path contributed
            // nothing new, so it can be skipped; anything still on the current
            // path is a cycle.
            if (traversal.Clean.Contains(visitedKey)) return;
            if (traversal.Path.Contains(visitedKey)) return;

            bool truncated = traversal.Path.Count >= MaxSearchDepth;
            if (truncated)
            {
                // Not memoised below: the walk was cut short, so it is not known
                // to be complete.
                traversal.Truncated = true;
                return;
            }

            traversal.Path.Add(visitedKey);
            bool outerTruncated = traversal.Truncated;
            traversal.Truncated = false;
            int externalEntriesBefore = CountExternalEntryInstances(setup);

            try
            {
                // <b>Read the parse of THIS instance, not of the file.</b>
                //
                // A file's plain parse uses the declared default parameters. A
                // module instantiated as `child #(.W(4))` is a different design:
                // a `generate if` selected by W instantiates different modules,
                // so its dependencies are not the file parse's dependencies.
                // Reading `file.VerilogParsedResult` here is what dropped the
                // files under a parameter-selected generate branch from the
                // compile list (and, worse, reported that short list as
                // complete).
                ParsedDocument? parsedDocument = ResolveParseFor(
                    setup, file, buildingBlockName, parameterOverrides);
                if (parsedDocument?.Root == null) return;

                IVerilogProject? project = file.VerilogProject;
                if (project == null) return;

                // A file that belongs to another project is compiled as part of
                // THAT project, so it goes into that project's setup; the walk
                // continues there.
                if (setup.Project != null && !ReferenceEquals(project, setup.Project))
                {
                    SimulationSetup ownerSetup = GetExternalProjectSetup(setup, project);
                    if (ownerSetup != setup)
                    {
                        // The referenced project is entered HERE, at this path.
                        // Recorded per entry point: two different modules of the
                        // same project (in two of its files) are two tops.
                        ownerSetup.AddEntryPoint(file, buildingBlockName, path);
                        // Same node, same identity: the overrides travel with it
                        // into the owning project's setup.
                        SearchHier(
                            file, buildingBlockName, traversal, ownerSetup, path,
                            parameterOverrides);
                        return;
                    }
                }

                VerilogProjectSettings? settings = file.ProjectSettings;

                // Unresolved instantiations of this file. Reported, but the walk
                // continues: UnfoundModules is de-duplicated on Add and never
                // cleared when a module later resolves, so returning here dropped
                // the whole subtree of any file that ever recorded one - which is
                // why modules visible in the hierarchy were missing from the setup.
                foreach (string unfound in parsedDocument.UnfoundModules)
                {
                    if (IsResolvableCrossProjectReference(parsedDocument, unfound)) continue;
                    setup.Log("unfound " + unfound);
                    AddUnfoundModule(setup, file, unfound);
                }

                // Modules a backend links from a prebuilt library: their source is
                // not compiled here, the library path is.
                if (settings != null)
                {
                    foreach (string external in parsedDocument.ExternalRefrenceModules)
                    {
                        if (settings.ExtenralModuleLibraryPath.TryGetValue(external, out string? moduleLib)
                            && !setup.ExternalLibraryPathList.Contains(moduleLib))
                        {
                            setup.ExternalLibraryPathList.Add(moduleLib);
                        }
                        if (settings.ExtenralPrimitiveLibraryPath.TryGetValue(external, out string? primitiveLib)
                            && !setup.ExternalLibraryPathList.Contains(primitiveLib))
                        {
                            setup.ExternalLibraryPathList.Add(primitiveLib);
                        }
                    }
                }

                // Compilation-unit-scope types (classes) referenced by this file.
                foreach (string className in parsedDocument.ReferencedUnitNameSpace)
                {
                    IVerilogSourceFile? classFile =
                        settings?.UnitNameSpace.GetFile(className) as IVerilogSourceFile;
                    if (classFile == null)
                    {
                        setup.Log("unfound " + className);
                        AddUnfoundModule(setup, file, className);
                        continue;
                    }
                    AppendClass(file, className, traversal, setup, new List<string>());
                }

                // Headers this file includes: they are not compiled, but their
                // directories go on the include path.
                foreach (VerilogIncludeFile include in parsedDocument.IncludeFiles.Values)
                {
                    AppendIncludeFile(include, setup);
                }

                // Definition files this file refers to (module / interface /
                // program / udp), recorded by the parse with the project that owns
                // them so a cross-project reference lands in the right setup.
                foreach (VerilogRelatedFileReference reference in parsedDocument.DefinitionNameSpaceRefs.Values)
                {
                    IVerilogProject? ownerProject = project.ResolveProject(reference.ProjectName);
                    if (ownerProject == null)
                    {
                        setup.Log("referenced project not found: " + reference.ProjectName);
                        setup.Failed = true;
                        continue;
                    }

                    SimulationSetup ownerSetup = ReferenceEquals(ownerProject, setup.Project)
                        ? setup
                        : GetExternalProjectSetup(setup, ownerProject);

                    // The reference records the file, not the definition name, so
                    // resolve the file itself; the parse registered it by path.
                    IVerilogSourceFile? definitionSource = ResolveReferencedFile(ownerProject, reference);
                    if (definitionSource == null)
                    {
                        AddUnfoundModule(ownerSetup, file, reference.RelativeFilePath);
                        continue;
                    }

                    if (!ownerSetup.Files.Contains(definitionSource)) ownerSetup.Files.Add(definitionSource);
                }

                foreach (string packageName in parsedDocument.ImportedPackages)
                {
                    AppendImportedPackage(packageName, traversal, setup);
                }

                if (!parsedDocument.Root.BuildingBlocks.TryGetValue(buildingBlockName, out BuildingBlock? block))
                {
                    return;
                }
                SearchNameSpace(file, traversal, block, setup, path);
            }
            finally
            {
                traversal.Path.RemoveAt(traversal.Path.Count - 1);

                bool truncatedInside = traversal.Truncated;
                traversal.Truncated = outerTruncated || truncatedInside;

                // Memoise only when the subtree is complete AND contributed no
                // instance-path dependent information. Everything else the walk
                // collects (files, includes, imports, classes, library paths,
                // reference edges, unfound names) is de-duplicated and
                // instance-path independent.
                if (!truncatedInside
                    && CountExternalEntryInstances(setup) == externalEntriesBefore)
                {
                    traversal.Clean.Add(visitedKey);
                }
            }
        }

        /// <summary>
        /// The parse result this walk must read for
        /// <paramref name="buildingBlockName"/> as it was reached with
        /// <paramref name="parameterOverrides"/>, or null when it is not
        /// available (in which case the collection is marked incomplete).
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why the file's plain parse is not the answer.</b> The walk used to
        /// read <c>file.VerilogParsedResult</c> regardless of the overrides it
        /// had just used as the node identity. That parse carries the DECLARED
        /// default parameters, so a module instantiated as
        /// <c>child #(.W(4))</c> was walked as <c>W = default</c>: the
        /// <c>generate if</c> branch that <c>W = 4</c> selects was not the branch
        /// that was read, and the files under it were missing from the compile
        /// list. The identity already distinguished the two instances; the
        /// parse it read did not, which is what made the answer silently short.
        /// </para>
        /// <para>
        /// <b>Two ways the right parse can already be at hand.</b> The file
        /// handed in may BE the instance (a host passes the instance's own
        /// parse view, whose key already matches), or the instance cache may
        /// hold it under the same key (<c>ParsedDocument.KeyGenerator</c>, i.e.
        /// project + path + module + overrides - the identity this walk uses).
        /// The cache is the normal case: the hierarchy walk parsed the instance
        /// before the collector ran.
        /// </para>
        /// <para>
        /// <b>No answer is better than a wrong one.</b> If neither holds, the
        /// walk cannot know what this instance instantiates. Reporting that as
        /// <see cref="IncompleteReasons"/> makes
        /// <see cref="Create(IVerilogSourceFile?, string)"/> refuse to return the
        /// partial list, because a backend that receives a short file list
        /// cannot tell it is short.
        /// </para>
        /// </remarks>
        private static ParsedDocument? ResolveParseFor(
            SimulationSetup setup,
            IVerilogSourceFile file,
            string buildingBlockName,
            Dictionary<string, Verilog.Expressions.Expression>? parameterOverrides)
        {
            ParsedDocument? plain = file.VerilogParsedResult as ParsedDocument;

            // No overrides: the file's own parse IS this design (the declared
            // defaults). This is the class / package / interface path too.
            if (parameterOverrides == null || parameterOverrides.Count == 0)
            {
                if (plain?.Root == null)
                {
                    AddIncomplete(setup, MissingParseReason(file, buildingBlockName, null));
                    return null;
                }
                if (plain.ParseMode == SystemVerilogCore.Parsing.VerilogParseMode.LoadParse)
                {
                    // An index parse stops at the building-block header, so its
                    // bodies hold no instantiations. Walking it would report the
                    // module as having no dependencies at all.
                    AddIncomplete(setup,
                        "the parse of " + Describe(file) + " is an index parse, so its bodies"
                        + " (and the instances in them) were never read");
                    return null;
                }
                return plain;
            }

            string key = ParsedDocument.KeyGenerator(file, buildingBlockName, parameterOverrides);

            // The file handed in may already BE this instance's parse: the key
            // matches, so there is nothing to look up.
            if (plain?.Root != null && string.Equals(plain.Key, key, StringComparison.Ordinal))
            {
                return plain;
            }

            // The instance cache: the parameter-applied parse of exactly this
            // (file, module, overrides) triple. It is the same table the
            // hierarchy listing reads, so the collector cannot disagree with
            // what the tree showed.
            if (file.GetInstancedParsedDocument(key) is ParsedDocument applied
                && applied.Root != null
                && applied.Root.BuildingBlocks.ContainsKey(buildingBlockName))
            {
                return applied;
            }

            // Not cached: produce it now.
            //
            // <b>Producing it is part of the answer, not an optimisation.</b> The
            // host contract exposes a parser factory for exactly this parse
            // (`CreateVerilogInstanceDocumentParser`), so the collector can walk
            // the instance the parameter selection actually produces instead of
            // the declared defaults. A host that cannot parse returns null, and
            // only then is there no honest answer.
            ParsedDocument? produced = ParseInstanceOnDemand(
                file, buildingBlockName, parameterOverrides, key, out string? failure);
            if (produced != null) return produced;

            AddIncomplete(
                setup,
                MissingParseReason(file, buildingBlockName, parameterOverrides)
                + (failure == null ? string.Empty : " (" + failure + ")"));
            return null;
        }

        /// <summary>
        /// Parses one parameter-overridden instance through the host's parser
        /// factory and records the result under its cache key.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why the collector drives a parse at all.</b> It has to read what
        /// this instance instantiates, and that is only knowable from a parse with
        /// the overrides applied. The alternative - reading the file's plain parse
        /// - is what produced a compile list that silently omitted a
        /// <c>generate</c> branch.
        /// </para>
        /// <para>
        /// <b>Recorded under the key the rest of the system reads.</b>
        /// <c>ParsedDocument.KeyGenerator</c> is the identity used by the parse
        /// cache, the item tree and this walk, so registering here means the
        /// hierarchy listing and a later collection reuse this result instead of
        /// parsing again.
        /// </para>
        /// <para>
        /// It is synchronous on purpose: the caller is already a blocking menu row
        /// (see <see cref="Create(IVerilogSourceFile?, string)"/>), and a
        /// fire-and-forget parse would let the walk read a result that is not
        /// there yet.
        /// </para>
        /// </remarks>
        private static ParsedDocument? ParseInstanceOnDemand(
            IVerilogSourceFile file,
            string buildingBlockName,
            Dictionary<string, Verilog.Expressions.Expression> parameterOverrides,
            string key,
            out string? failure)
        {
            failure = null;
            try
            {
                Parsing.IVerilogDocumentParser? parser = file.CreateVerilogInstanceDocumentParser(
                    buildingBlockName,
                    parameterOverrides,
                    Parsing.VerilogParseMode.HierarchyParse,
                    null);
                if (parser == null)
                {
                    failure = "this host cannot parse an instance";
                    return null;
                }

                parser.ParseAsync().GetAwaiter().GetResult();

                if (parser.ParsedDocument is not ParsedDocument parsed || parsed.Root == null)
                {
                    failure = "the parse produced no result";
                    return null;
                }
                if (!parsed.Root.BuildingBlocks.ContainsKey(buildingBlockName))
                {
                    failure = "the parse did not produce the block " + buildingBlockName;
                    return null;
                }

                file.RegisterInstanceParsedDocument(key, parsed);
                return parsed;
            }
            catch (Exception ex)
            {
                failure = ex.Message;
                return null;
            }
        }

        /// <summary>
        /// Why the parameter-applied parse of one instance is missing, in a form
        /// a log line can carry.
        /// </summary>
        private static string MissingParseReason(
            IVerilogSourceFile file,
            string buildingBlockName,
            Dictionary<string, Verilog.Expressions.Expression>? parameterOverrides)
        {
            if (parameterOverrides == null || parameterOverrides.Count == 0)
            {
                return "no parse result for " + Describe(file) + ":" + buildingBlockName;
            }

            List<string> overrides = new();
            foreach (KeyValuePair<string, Verilog.Expressions.Expression> pair in parameterOverrides)
            {
                string value;
                try { value = pair.Value.ConstantValueString(); }
                catch { value = "?"; }
                overrides.Add(pair.Key + "=" + value);
            }

            return "the parse of " + Describe(file) + ":" + buildingBlockName
                + " with #(" + string.Join(", ", overrides) + ") is not available, so the"
                + " instances that this parameter selection produces cannot be collected";
        }

        /// <summary>The file as a log line names it.</summary>
        private static string Describe(IVerilogSourceFile file)
        {
            try { return file.FileRelativePath; }
            catch { return file.Id; }
        }

        /// <summary>
        /// How many entry points the whole setup tree holds (which block is
        /// elaborated where).
        /// </summary>
        /// <remarks>
        /// Instance-path dependent, so it is the memoisation guard: a walk that
        /// only added an entry point must not be memoised as "contributed
        /// nothing", or the second path into the same referenced project would be
        /// skipped and one of its tops would be missing from the compile list.
        /// </remarks>
        private static int CountExternalEntryInstances(SimulationSetup setup)
        {
            SimulationSetup root = setup.RootSetup ?? setup;
            int total = 0;
            foreach (SimulationSetup entry in root.ProjectSetups.Values)
            {
                total += entry.EntryPoints.Count;
            }
            return total;
        }

        /// <summary>
        /// Walks the named elements of a name space, following nested name spaces
        /// (generate blocks), instantiations and typed declarations.
        /// </summary>
        private static void SearchNameSpace(
            IVerilogSourceFile file,
            SearchTraversal traversal,
            NameSpace nameSpace,
            SimulationSetup setup,
            string path)
        {
            foreach (INamedElement element in nameSpace.NamedElements.Values)
            {
                // `@scope` annotations are comment references, not instances: their
                // target is already collected through its own instantiation chain.
                if (element is NameSpace scoped && scoped.IsVirtualScope) continue;

                if (element is NameSpace nested)
                {
                    SearchNameSpace(file, traversal, nested, setup, path + "." + nested.Name);
                    continue;
                }

                if (element is ModuleInstantiation moduleInstantiation)
                {
                    AppendModuleInstantiation(file, moduleInstantiation, traversal, setup, path);
                    continue;
                }

                if (element is InterfaceInstance interfaceInstantiation)
                {
                    AppendInterfaceInstantiation(file, interfaceInstantiation, traversal, setup, path);
                    continue;
                }

                // Program / udp instantiations are collected through
                // ReferencedDefinitionNameSpace above, so there is nothing to do.
                if (element is ProgramInstantiation || element is UdpInstantiation) continue;

                if (element is DataObject dataObject)
                {
                    // A declaration is the only place a class / interface class /
                    // virtual interface dependency appears without an instantiation.
                    if (dataObject.DataType is ClassType
                        || dataObject.DataType is Class
                        || dataObject.DataType is UserDefinedType)
                    {
                        AppendClassInstance(file, dataObject, traversal, setup);
                    }
                    else if (dataObject.DataType is InterfaceClass)
                    {
                        AppendClassInstance(file, dataObject, traversal, setup);
                    }
                    else if (dataObject is VirtualInterface virtualInterface)
                    {
                        AppendVirtualInterfaceInstance(file, virtualInterface, traversal, setup);
                    }
                }
            }
        }

        /// <summary>Walks one module instantiation's target and its dependencies.</summary>
        private static void AppendModuleInstantiation(
            IVerilogSourceFile file,
            ModuleInstantiation instantiation,
            SearchTraversal traversal,
            SimulationSetup setup,
            string path)
        {
            string newPath = string.IsNullOrEmpty(path) ? instantiation.Name : path + "." + instantiation.Name;

            IVerilogProject? ownProject = file.VerilogProject;
            IVerilogProject? targetProject = ownProject?.ResolveProject(instantiation.SourceProjectName);
            bool crossProject = targetProject != null && !ReferenceEquals(targetProject, ownProject);

            // The INSTANCE holds the parameter-overridden parse, so its subtree is
            // what has to be walked: a definition file's base parse may carry the
            // declared defaults, so modules selected by an overridden
            // `generate if` would be missed.
            IVerilogSourceFile? instance = FindInstanceItem(file, instantiation.Name, instantiation);

            if (crossProject)
            {
                SimulationSetup subSetup = GetExternalProjectSetup(setup, targetProject!);
                IVerilogSourceFile? target = instance
                    ?? ResolveDefinitionFile(targetProject!, instantiation.SourceName);
                if (target == null) return;

                // This instantiation is an entry point of the referenced project:
                // the module it names is a top of that project's compile. Two
                // different modules of the same project are two entry points, and
                // they may live in different files of it.
                subSetup.AddEntryPoint(target, instantiation.SourceName, newPath);

                IVerilogSourceFile sourceFile = GetSourceFile(target);
                if (!subSetup.Files.Contains(sourceFile)) subSetup.Files.Add(sourceFile);

                SearchHier(
                    target, instantiation.SourceName, traversal, subSetup, newPath,
                    instantiation.ParameterOverrides);
                return;
            }

            IVerilogSourceFile? source = instance
                ?? ResolveDefinitionFile(ownProject, instantiation.SourceName);
            if (source == null) return;

            // The definition FILE is what the simulator compiles.
            IVerilogSourceFile sourceFileOfDefinition = GetSourceFile(source);
            if (!setup.Files.Contains(sourceFileOfDefinition)) setup.Files.Add(sourceFileOfDefinition);

            // The overrides are part of the identity: the instance this
            // instantiation resolves to is parsed AS ITSELF, so its
            // `generate if` branches (and the files they reach) depend on them.
            SearchHier(
                source, instantiation.SourceName, traversal, setup, newPath,
                instantiation.ParameterOverrides);
        }

        /// <summary>Walks one interface instantiation's target and its dependencies.</summary>
        private static void AppendInterfaceInstantiation(
            IVerilogSourceFile file,
            InterfaceInstance instantiation,
            SearchTraversal traversal,
            SimulationSetup setup,
            string path)
        {
            string newPath = string.IsNullOrEmpty(path) ? instantiation.Name : path + "." + instantiation.Name;

            IVerilogSourceFile? instance = FindInstanceItem(file, instantiation.Name, null);
            IVerilogSourceFile? source = instance
                ?? ResolveDefinitionFile(file.VerilogProject, instantiation.SourceName);
            if (source == null) return;

            IVerilogSourceFile sourceFileOfDefinition = GetSourceFile(source);
            if (!setup.Files.Contains(sourceFileOfDefinition)) setup.Files.Add(sourceFileOfDefinition);

            SearchHier(
                source, instantiation.SourceName, traversal, setup, newPath,
                instantiation.ParameterOverrides);
        }

        /// <summary>
        /// The file that declares <paramref name="name"/> in
        /// <paramref name="project"/>'s definition name space, or null.
        /// </summary>
        private static IVerilogSourceFile? ResolveDefinitionFile(IVerilogProject? project, string? name)
        {
            if (project == null || string.IsNullOrEmpty(name)) return null;
            VerilogProjectSettings? settings = project.Settings;
            return settings?.DefinitionNameSpace.GetFile(name) as IVerilogSourceFile;
        }

        /// <summary>
        /// The file a recorded reference points at, resolved through the project
        /// that owns it.
        /// </summary>
        /// <remarks>
        /// A reference records the file's path (and optionally the definition
        /// name). The path is the reliable half: it is what the parse registered,
        /// and it identifies the file even when the name was not recorded.
        /// </remarks>
        private static IVerilogSourceFile? ResolveReferencedFile(
            IVerilogProject project, VerilogRelatedFileReference reference)
        {
            if (!string.IsNullOrEmpty(reference.DefinitionName))
            {
                IVerilogSourceFile? byName = ResolveDefinitionFile(project, reference.DefinitionName);
                if (byName != null) return byName;
            }

            // Fall back to the project's item tree, which is keyed by the same
            // project-relative path the reference recorded.
            VerilogItem? item = project.Items?.FindByRelativePath(reference.RelativeFilePath);
            if (item is IVerilogSourceFile source) return source;

            string? fileName = System.IO.Path.GetFileName(reference.RelativeFilePath);
            item = project.Items.FindByName(fileName);
            return item as IVerilogSourceFile;
        }

        /// <summary>
        /// The instance item the host registered for <paramref name="name"/>, or
        /// null when the host has none (then the caller falls back to the
        /// definition file).
        /// </summary>
        private static IVerilogSourceFile? FindInstanceItem(
            IVerilogSourceFile file, string name, ModuleInstantiation? instantiation)
        {
            try
            {
                IVerilogSourceFile? found = file.FindInstanceItem(name) as IVerilogSourceFile;
                if (found != null) return found;

                // An instance array registers "name[i]" per element while the
                // instantiation itself is keyed by the plain name. Every element
                // resolves the same module with the same overrides, so one is
                // representative.
                if (instantiation?.InstanceRange != null)
                {
                    int count = instantiation.InstanceCount;
                    for (int i = 0; i < count; i++)
                    {
                        found = file.FindInstanceItem(name + "[" + i + "]") as IVerilogSourceFile;
                        if (found != null) return found;
                    }
                }
            }
            catch
            {
                // An unresolved instance must not fail the collection pass.
            }
            return null;
        }

        /// <summary>Collects the file that declares the type a declaration uses.</summary>
        /// <remarks>
        /// <para>
        /// <b>A typedef is an ALIAS, not a compilation unit.</b> It used to be
        /// treated exactly like a class reference - its name was looked up in
        /// <c>UnitNameSpace</c> and a failed lookup was reported as an unresolved
        /// module. That is wrong twice over:
        /// </para>
        /// <list type="bullet">
        /// <item>a typedef declared inside a module / interface / class is not in
        /// <c>UnitNameSpace</c> at all (that table holds compilation-unit-scope
        /// declarations only), so every such alias was reported as missing - the
        /// reported "typedef'd types show up under unresolved";</item>
        /// <item>a typedef of a plain data type (<c>struct</c>, <c>enum</c>, a
        /// vector) never names another compilation unit, so there is nothing to
        /// collect and nothing to report either.</item>
        /// </list>
        /// <para>
        /// So the alias is resolved to the type BEHIND it: a typedef of a class
        /// still collects that class's file (the reason this walk exists), and a
        /// typedef of a data type collects nothing.
        /// </para>
        /// </remarks>
        private static void AppendClassInstance(
            IVerilogSourceFile file,
            DataObject dataObject,
            SearchTraversal traversal,
            SimulationSetup setup)
        {
            if (dataObject is Verilog.DataObjects.Variables.Object objectInstance)
            {
                string? sourceClassName = objectInstance.GetSourceClass()?.Name;
                if (string.IsNullOrEmpty(sourceClassName)) return;
                AppendClass(file, sourceClassName, traversal, setup, new List<string>());
                return;
            }

            if (dataObject is UserDefinedVariable userDefined
                && userDefined.DataType is UserDefinedType userDefinedType)
            {
                AppendTypedefTarget(file, userDefinedType.Typedef, traversal, setup);
            }
        }

        /// <summary>
        /// Follows a typedef to the type it aliases, collecting that type's file
        /// when the alias names a class.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Nothing is reported here.</b> A typedef always resolves (the parser
        /// built it from a declaration it saw), so an alias is never an unresolved
        /// name. Only the class behind it is a dependency, and a missing one is
        /// reported by <see cref="AppendClass"/>.
        /// </para>
        /// <para>
        /// The chain is followed because a typedef may alias another typedef
        /// (<c>typedef byte_t word_t;</c>). <paramref name="visited"/> bounds it:
        /// a forward-declared / self-referential typedef would otherwise loop.
        /// </para>
        /// </remarks>
        private static void AppendTypedefTarget(
            IVerilogSourceFile file,
            Typedef? typedef,
            SearchTraversal traversal,
            SimulationSetup setup,
            List<Typedef>? visited = null)
        {
            visited ??= new List<Typedef>();
            if (typedef == null || visited.Contains(typedef)) return;
            visited.Add(typedef);

            IDataType? target = typedef.VariableType;
            if (target == null) return;

            // The alias names a class (or an interface class): that class is a
            // real dependency, and its file has to be compiled.
            //
            // The CLASS's own name is what gets resolved, not the alias's: the
            // alias is not registered anywhere (`c_alias_t` is not a
            // compilation-unit name), while `c` is. Passing the alias here is
            // what kept reporting `top.sv:c_alias_t`.
            if (target is Class targetClass)
            {
                AppendClass(file, targetClass.Name, traversal, setup, new List<string>());
                return;
            }
            if (target is InterfaceClass targetInterfaceClass)
            {
                AppendClass(file, targetInterfaceClass.Name, traversal, setup, new List<string>());
                return;
            }

            // The alias names another alias: keep following.
            if (target is UserDefinedType nested)
            {
                AppendTypedefTarget(file, nested.Typedef, traversal, setup, visited);
            }

            // Anything else is a plain data type (struct / enum / a vector /
            // an event ...). It is declared in the file being compiled, so there
            // is no file to add and no name to report.
        }

        /// <summary>
        /// Collects the file that declares a compilation-unit-scope type
        /// (class / interface class / typedef) used by a declaration.
        /// </summary>
        private static void AppendClass(
            IVerilogSourceFile referrer,
            string typeName,
            SearchTraversal traversal,
            SimulationSetup setup,
            List<string> ids)
        {
            VerilogProjectSettings? settings = referrer.ProjectSettings;
            IVerilogSourceFile? classFile = settings?.UnitNameSpace.GetFile(typeName) as IVerilogSourceFile;
            if (classFile == null)
            {
                AddUnfoundModule(setup, referrer, typeName);
                return;
            }

            IVerilogProject? ownerProject = classFile.VerilogProject;
            SimulationSetup ownerSetup = ownerProject != null && !ReferenceEquals(ownerProject, setup.Project)
                ? GetExternalProjectSetup(setup, ownerProject)
                : setup;

            IVerilogSourceFile source = GetSourceFile(classFile);
            if (!ownerSetup.Files.Contains(source)) ownerSetup.Files.Add(source);
            if (!ownerSetup.ClassFiles.Contains(source)) ownerSetup.ClassFiles.Add(source);

            // The class file may itself reference other classes / packages.
            SearchHier(source, typeName, traversal, ownerSetup, string.Empty);
        }

        /// <summary>Collects the interface definition a virtual interface refers to.</summary>
        private static void AppendVirtualInterfaceInstance(
            IVerilogSourceFile file,
            VirtualInterface virtualInterface,
            SearchTraversal traversal,
            SimulationSetup setup)
        {
            Interface? sourceInterface = virtualInterface.GetSourceInterface();
            if (sourceInterface == null)
            {
                if (virtualInterface.DataType is VirtualInterfaceType dataType
                    && !string.IsNullOrEmpty(dataType.InterfaceIdentifier))
                {
                    AddUnfoundModule(setup, file, dataType.InterfaceIdentifier!);
                }
                return;
            }

            VerilogProjectSettings? settings = file.ProjectSettings;
            IVerilogSourceFile? interfaceFile =
                settings?.DefinitionNameSpace.GetFile(sourceInterface.Name) as IVerilogSourceFile;
            if (interfaceFile == null)
            {
                AddUnfoundModule(setup, file, sourceInterface.Name);
                return;
            }

            IVerilogProject? ownerProject = interfaceFile.VerilogProject;
            SimulationSetup ownerSetup = ownerProject != null && !ReferenceEquals(ownerProject, setup.Project)
                ? GetExternalProjectSetup(setup, ownerProject)
                : setup;

            IVerilogSourceFile source = GetSourceFile(interfaceFile);
            if (!ownerSetup.Files.Contains(source)) ownerSetup.Files.Add(source);
        }

        /// <summary>Collects one include header and the directory it lives in.</summary>
        private static void AppendIncludeFile(VerilogIncludeFile include, SimulationSetup setup)
        {
            IVerilogSourceFile? source = include.SourceFile;
            if (source == null) return;

            IVerilogProject? ownerProject = source.VerilogProject;
            SimulationSetup ownerSetup = ownerProject != null && !ReferenceEquals(ownerProject, setup.Project)
                ? GetExternalProjectSetup(setup, ownerProject)
                : setup;

            IVerilogSourceFile header = GetSourceFile(source);
            if (ownerSetup.IncludeFiles.Contains(header)) return;
            ownerSetup.IncludeFiles.Add(header);

            string? absolute = ownerProject?.GetAbsolutePath(source.FileRelativePath);
            if (string.IsNullOrEmpty(absolute)) return;
            string? directory = System.IO.Path.GetDirectoryName(absolute);
            if (directory == null) return;
            if (!ownerSetup.IncludePaths.Contains(directory)) ownerSetup.IncludePaths.Add(directory);
        }

        /// <summary>
        /// Collects the file that declares an imported package, and traces that
        /// file's own references.
        /// </summary>
        private static void AppendImportedPackage(
            string packageName, SearchTraversal traversal, SimulationSetup setup)
        {
            IVerilogProject? project = setup.Project;
            VerilogProjectSettings? settings = project?.Settings;
            IVerilogSourceFile? packageFile = settings?.PackageNameSpace.GetFile(packageName) as IVerilogSourceFile;
            if (packageFile == null) return;

            IVerilogProject? ownerProject = packageFile.VerilogProject;
            SimulationSetup ownerSetup = ownerProject != null && !ReferenceEquals(ownerProject, setup.Project)
                ? GetExternalProjectSetup(setup, ownerProject)
                : setup;

            if (ownerSetup.ImportFiles.Contains(packageFile)) return;
            ownerSetup.ImportFiles.Add(packageFile);

            // A package is a compile unit too: ImportFiles only records the role.
            IVerilogSourceFile source = GetSourceFile(packageFile);
            if (!ownerSetup.Files.Contains(source)) ownerSetup.Files.Add(source);

            SearchHier(source, packageName, traversal, ownerSetup, string.Empty);
        }

        /// <summary>
        /// The setup that collects <paramref name="project"/>'s files, and the
        /// reference edge from <paramref name="setup"/> to it.
        /// </summary>
        /// <remarks>
        /// One setup per project, cached on the root, so two instance paths that
        /// reference the same project share one compile unit instead of splitting
        /// its file list. The edge is recorded on the setup that contains the
        /// reference, because a backend uses it to place the library boundary.
        /// </remarks>
        private static SimulationSetup GetExternalProjectSetup(
            SimulationSetup setup, IVerilogProject project)
        {
            SimulationSetup root = setup.RootSetup ?? setup;

            if (!root.ProjectSetups.TryGetValue(project, out SimulationSetup? subSetup))
            {
                subSetup = new SimulationSetup
                {
                    Project = project,
                    RootSetup = root,
                    ProjectSetups = root.ProjectSetups,
                };
                root.ProjectSetups.Add(project, subSetup);
            }

            if (!ReferenceEquals(setup, subSetup)
                && !setup.ExternalProjectReferences.Exists(r => ReferenceEquals(r.Setup, subSetup)))
            {
                setup.ExternalProjectReferences.Add(new ExternalProjectReference
                {
                    Project = project,
                    Setup = subSetup,
                });
            }
            return subSetup;
        }

        /// <summary>
        /// Records <paramref name="name"/> as unresolved, as
        /// <c>RelativePath:Name</c> so the log shows where it was referenced from.
        /// </summary>
        private static void AddUnfoundModule(
            SimulationSetup setup, IVerilogSourceFile file, string name)
        {
            string entry;
            try { entry = file.FileRelativePath + ":" + name; }
            catch { entry = file.Id + ":" + name; }
            if (!setup.UnfoundModules.Contains(entry)) setup.UnfoundModules.Add(entry);
        }

        /// <summary>
        /// True when <paramref name="definitionName"/> - recorded as unfound by
        /// some parse pass - is a cross-project reference whose definition file
        /// resolves in the project that owns it.
        /// </summary>
        /// <remarks>
        /// Such an entry is written by a pass that ran before the target project
        /// was parsed, and UnfoundModules is de-duplicated on Add but never
        /// cleared on a later successful pass. It is not a missing module.
        /// </remarks>
        private static bool IsResolvableCrossProjectReference(
            ParsedDocument parsedDocument, string definitionName)
        {
            IVerilogProject? ownProject = parsedDocument.Project;
            if (ownProject == null) return false;

            foreach (VerilogRelatedFileReference reference in parsedDocument.DefinitionNameSpaceRefs.Values)
            {
                if (!string.Equals(reference.RelativeFilePath, definitionName, StringComparison.Ordinal))
                {
                    continue;
                }
                IVerilogProject? owner = ownProject.ResolveProject(reference.ProjectName);
                if (owner == null) continue;
                if (ResolveDefinitionFile(owner, definitionName) != null) return true;
            }
            return false;
        }

        /// <summary>
        /// The source file behind <paramref name="file"/>.
        /// </summary>
        /// <remarks>
        /// A simulator compiles SOURCE files, and an instance wrapper has no path
        /// of its own, so everything that goes into <see cref="Files"/> or
        /// <see cref="IncludeFiles"/> passes through here.
        ///
        /// <para>
        /// This used to unwrap an <c>IVerilogSourceFileInstanceView</c> first.
        /// Nothing ever implemented that contract, so the branch could not run -
        /// the call is the identity it always was. Removed with the contract.
        /// </para>
        /// </remarks>
        private static IVerilogSourceFile GetSourceFile(IVerilogSourceFile file) => file;
    }
}
