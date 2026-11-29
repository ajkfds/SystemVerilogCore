using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Projects;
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
    /// <b>Files, not nodes.</b> Every list holds <see cref="IVerilogSourceFile"/>:
    /// a simulator compiles source files, and an instance wrapper has no path of
    /// its own. <see cref="GetSourceFile"/> unwraps an instance to the file it was
    /// declared in.
    /// </para>
    /// </summary>
    public class SimulationSetup
    {
        protected SimulationSetup() { }

        /// <summary>The building block this setup walks as its top.</summary>
        public string TopName = string.Empty;

        /// <summary>The file the top building block was reached through.</summary>
        public IVerilogSourceFile? TopFile;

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

        /// <summary>A reference from one setup to another project's setup.</summary>
        public class ExternalProjectReference
        {
            /// <summary>The referenced project.</summary>
            public IVerilogProject? Project;

            /// <summary>Its setup (the shared instance from <see cref="ProjectSetups"/>).</summary>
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
    }
}
