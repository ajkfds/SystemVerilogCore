using SystemVerilogCore.Verilog.BuildingBlocks;
using System.Collections.Generic;

namespace SystemVerilogCore.Verilog.Items
{
    public interface IBuildingBlockInstantiation
    {
        string SourceName { get; }

        /// <summary>
        /// Name of the project that <b>declares</b> the instantiated block: the
        /// <c>// @project &lt;name&gt;</c> target when the instantiation names
        /// one, otherwise the instantiation's own project.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Comparing this with <see cref="Project"/>'s own name is the only
        /// reliable way to tell a cross-project reference from a local one: the
        /// parser resolves both into <see cref="SourceName"/> and both look the
        /// same afterwards, while the hierarchy has to show the cross-project
        /// node differently (its module lives in another workspace folder, so
        /// nothing below it is part of this project's compile set).
        /// </para>
        /// <para>
        /// Every implementation stores it at parse time from the project it
        /// actually resolved the block in, so a local instantiation reports its
        /// own project and the two names compare equal.
        /// </para>
        /// </remarks>
        string SourceProjectName { get; }

        Dictionary<string, Expressions.Expression> ParameterOverrides { get; init; }
        Dictionary<string, Expressions.Expression> PortConnection { get; set; }
        //string OverrideParameterID { get; }
        bool Prototype { get; set; }
        BuildingBlock? GetInstancedBuildingBlock();
        void AppendLabel(IndexReference iref, SystemVerilogCore.Documents.VerilogLabel label);

        IndexReference BeginIndexReference { get; }
        IndexReference? BlockBeginIndexReference { get; }
        IndexReference? LastIndexReference { get; }
        // Item
        string Name { get; init; }
        Attribute? Attribute { get; set; }
        WordReference? DefinitionReference { get; init; }

        SystemVerilogCore.Projects.IVerilogProject Project { get; }


    }
}
