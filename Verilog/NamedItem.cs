using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SystemVerilogCore.Verilog
{
    public class NamedItem
    {
        public required string Name { get; init; }
        public Attribute? Attribute { get; set; }
        public required WordReference? DefinitionReference { get; init; }

        /// <summary>
        /// The project this item belongs to.
        ///
        /// <para>
        /// Typed as the UI-free <see cref="SystemVerilogCore.Projects.IVerilogProject"/>
        /// so the parser does not depend on the editor's project type. The
        /// editor's <c>CodeEditor2.Data.Project</c> and the language server's
        /// per-workspace project both implement it.
        /// </para>
        /// </summary>
        [JsonIgnore]
        public required SystemVerilogCore.Projects.IVerilogProject Project { get; init; }

        public Dictionary<string, string> Properties = new Dictionary<string, string>();

        /// <summary>
        /// The settings of this item's project.
        ///
        /// <para>
        /// Named as the concrete <see cref="VerilogProjectSettings"/>. It used to
        /// be an interface plus a cast that threw when it failed; since that class
        /// is the only settings type, the cast could never succeed on one host
        /// and fail on the other, so it was removed.
        /// </para>
        /// </summary>
        [JsonIgnore]
        public VerilogProjectSettings ProjectProperty
        {
            get
            {
                VerilogProjectSettings? projectProperty = Project.Settings;
                if (projectProperty == null) throw new Exception();
                return projectProperty;
            }
        }
    }
}
