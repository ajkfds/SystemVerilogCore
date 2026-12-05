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

namespace SystemVerilogCore.Simulation
{
    // simulation setup to correct infomation to use simulator entry
    public class SimulationProject
    {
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
//        public List<ExternalProjectReference> ExternalProjectReferences = new();

        /// <summary>This setup's root: the one that owns <see cref="ProjectSetups"/>.</summary>
//        public SimulationSetup? RootSetup;

        /// <summary>One setup per project, shared by every reference to it.</summary>
//        public Dictionary<IVerilogProject, SimulationSetup> ProjectSetups = new();
    }
}
