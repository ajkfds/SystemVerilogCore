using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;
using SystemVerilogCore.Verilog.DataObjects.Variables;
using SystemVerilogCore.Verilog.Expressions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Verilog.Items
{
    /// <summary>
    /// SystemVerilog/Verilog UDP (User Defined Primitive) instantiation
    /// IEEE 1800-2017 A.5.4 / IEEE 1364-2005
    ///
    /// udp_instantiation ::= udp_identifier [ drive_strength ] [ delay2 ] udp_instance { , udp_instance } ;
    /// udp_instance      ::= [ name_of_instance ] ( output_terminal , input_terminal { , input_terminal } )
    /// </summary>
    public class UdpInstantiation : NamedItem, IBuildingBlockInstantiation, INamedElement, IDocumentRegeion
    {
        public NamedElements NamedElements { get; } = new NamedElements();


        public virtual VerilogColorType ColorType { get { return VerilogColorType.Identifier; } }

        /*
        A.5.4 UDP instantiation
        udp_instantiation ::= udp_identifier [ drive_strength ] [ delay2 ] udp_instance { , udp_instance } ;
        udp_instance ::= [ name_of_instance ] ( output_terminal , input_terminal { , input_terminal } )
        */

        public required string SourceName { get; init; }
        public required string SourceProjectName { get; init; }

        public DriveStrength? DriveStrength = null;

        // UDPs do not have parameter ports; keep an empty dictionary for IBuildingBlockInstantiation.
        public required Dictionary<string, Expressions.Expression> ParameterOverrides { get; init; }

        public Dictionary<string, Expressions.Expression> PortConnection { get; set; } = new Dictionary<string, Expressions.Expression>();

        public Delay2? Delay2 = null;

        public List<PortReference> PortReferences = new List<PortReference>();
        public class PortReference
        {
            public PortReference(string name, IndexReference beginIndexReference, IndexReference lastIndexReference)
            {
                BeginIndexReference = beginIndexReference;
                LastIndexReference = lastIndexReference;
                Name = name;
            }
            public readonly IndexReference BeginIndexReference;
            public readonly IndexReference LastIndexReference;
            public readonly string Name;
        }

        /// <summary>
        /// The named-port reference this instance writes at
        /// <paramref name="index"/> (the <c>AAA</c> of <c>.AAA (BBB)</c>), or null.
        /// </summary>
        public PortReference? GetPortReferenceAt(IndexReference iref)
        {
            foreach (PortReference pRef in PortReferences)
            {
                if (iref.IsSmallerThan(pRef.BeginIndexReference)) continue;
                if (iref.IsGreaterThan(pRef.LastIndexReference)) continue;
                return pRef;
            }
            return null;
        }

        /// <summary>
        /// The <see cref="Port"/> that <paramref name="portName"/> names on the
        /// instantiated primitive, or null.
        /// </summary>
        public Port? ResolvePort(string portName)
        {
            if (string.IsNullOrEmpty(portName)) return null;

            Primitive? originalPrimitive =
                ProjectProperty.DefinitionNameSpace.Get(SourceName) as Primitive;
            if (originalPrimitive == null) return null;

            return originalPrimitive.Ports.TryGetValue(portName, out Port? port) ? port : null;
        }

        /// <summary>
        /// What a mouse-over popup at <paramref name="index"/> should describe:
        /// the connected PORT when the position is on a named-port identifier.
        /// </summary>
        public Port? GetPopupElementAt(IndexReference iref)
        {
            PortReference? portRef = GetPortReferenceAt(iref);
            if (portRef == null) return null;
            return ResolvePort(portRef.Name);
        }

        public void AppendLabel(IndexReference iref, SystemVerilogCore.Documents.VerilogLabel label)
        {
            Port? port = GetPopupElementAt(iref);
            if (port == null) return;
            label.AppendLabel(port.GetLabel());
        }

        public SystemVerilogCore.Projects.IVerilogProject GetInstancedBuildingBlockProject()
        {
            SystemVerilogCore.Projects.IVerilogProject sourceProject = Project;
            SystemVerilogCore.Projects.IVerilogProject? resolved = Project.ResolveProject(SourceProjectName);
            if (resolved != null) sourceProject = resolved;
            return sourceProject;
        }

        public BuildingBlock? GetInstancedBuildingBlock()
        {
            VerilogProjectSettings projectProperty = ProjectProperty;
            SystemVerilogCore.Projects.IVerilogProject sourceProject = Project;
            SystemVerilogCore.Projects.IVerilogProject? resolved = Project.ResolveProject(SourceProjectName);
            if (resolved != null)
            {
                sourceProject = resolved;
                if (resolved.Settings is VerilogProjectSettings resolvedProperty) projectProperty = resolvedProperty;
            }

            SystemVerilogCore.Documents.IVerilogSourceFile? file =
                projectProperty.DefinitionNameSpace.GetFile(SourceName) as SystemVerilogCore.Documents.IVerilogSourceFile;
            if (file == null) return null;

            // The instance lookup is part of the UI-free source file contract,
            // so no cast to the editor's concrete file type is needed.
            string instanceKey = Verilog.ParsedDocument.KeyGenerator(file, SourceName, ParameterOverrides);

            ParsedDocument? parsedDocument = file.GetInstancedParsedDocument(instanceKey) as ParsedDocument;
            // UDPs do not have parameter ports, so the base parse result suffices.
            if (parsedDocument == null)
            {
                parsedDocument = file.VerilogParsedResult as ParsedDocument;
            }
            if (parsedDocument == null) return null;
            if (parsedDocument.Root == null) return null;

            if (parsedDocument.Root.BuildingBlocks.TryGetValue(SourceName, out BuildingBlock? buildingBlock))
            {
                return buildingBlock;
            }
            else
            {
                return null;
            }
        }

        public bool Prototype { get; set; } = false;

        public required IndexReference BeginIndexReference { get; init; }
        public IndexReference? LastIndexReference { get; set; } = null;

        public IndexReference? BlockBeginIndexReference { get; set; } = null;

        /*
        A.5.4 UDP instantiation
        udp_instantiation ::= udp_identifier [ drive_strength ] [ delay2 ] udp_instance { , udp_instance } ;
        udp_instance ::= [ name_of_instance ] ( output_terminal , input_terminal { , input_terminal } )
        */
        public static async Task<Func<SystemVerilogCore.Documents.VerilogAutocompleteCandidate, bool>> ParseAsync(WordScanner word, NameSpace nameSpace)
        {
            // The filter is typed with the UI-free candidate contract: it only
            // reads the candidate's kind, and the concrete editor candidate type
            // lives in the data layer. Both call sites ignore the return value,
            // so nothing else has to change.
            Func<SystemVerilogCore.Documents.VerilogAutocompleteCandidate, bool> itemFilter =
                (SystemVerilogCore.Documents.VerilogAutocompleteCandidate ac) =>
            {
                SystemVerilogCore.Documents.SystemVerilogAutocompleteItemKind kind = ac.Kind;
                if (kind == SystemVerilogCore.Documents.SystemVerilogAutocompleteItemKind.Keyword) return false;
                if (kind == SystemVerilogCore.Documents.SystemVerilogAutocompleteItemKind.Task) return false;
                return true;
            };

            // udp_instantiation can be placed only in module / interface
            BuildingBlock buildingBlock = nameSpace.BuildingBlock as BuildingBlock;
            if (buildingBlock == null) return itemFilter;

            if (!General.IsSimpleIdentifier(word.Text)) return itemFilter;
            if (General.ListOfKeywords.Contains(word.Text)) return itemFilter;

            SystemVerilogCore.Projects.IVerilogProject sourceProject = word.Project;

            var udpIdentifier = word.CrateWordReference();
            string udpName = word.Text;
            IndexReference beginIndexReference = word.CreateIndexReference();

            // instance target udp
            Primitive? instancedUdp = word.ProjectProperty.DefinitionNameSpace.Get(udpName) as Primitive;
            if (instancedUdp != null && instancedUdp.File != null && !word.RootParsedDocument.DefinitionNameSpaceRefs.ContainsKey(instancedUdp.File.Id))
            {
                word.RootParsedDocument.DefinitionNameSpaceRefs.Add(
                    instancedUdp.File.Id,
                    new SystemVerilogCore.Verilog.VerilogRelatedFileReference(
                        (SystemVerilogCore.Verilog.IVerilogNameSpaceFile)instancedUdp.File));
            }

            if (instancedUdp == null)
            {
                if (word.ProjectProperty.ExtenralPrimitiveLibraryPath.ContainsKey(udpName))
                {
                    word.AddHint("external library");
                    if (!word.RootParsedDocument.ExternalRefrenceModules.Contains(udpName)) word.RootParsedDocument.ExternalRefrenceModules.Add(udpName);
                }
                else
                {
                    word.AddError("unfound udp");
                    word.RootParsedDocument.ReparseRequested = true;
                    if (!word.RootParsedDocument.UnfoundModules.Contains(udpName)) word.RootParsedDocument.UnfoundModules.Add(udpName);
                }
            }
            // else: already registered
            
            word.Color(VerilogColorType.Keyword);
            word.MoveNext();
            IndexReference blockBeginIndexReference = word.CreateIndexReference();

            string next = word.NextText;

            // [ drive_strength ]
            DriveStrength? driveStrength = null;
            if (word.Text == "(")
            {
                driveStrength = DriveStrength.ParseCreate(word, nameSpace);
            }

            // [ delay2 ]
            Delay2? delay2 = null;
            if (word.Text == "#")
            {
                delay2 = Delay2.ParseCreate(word, nameSpace);
            }

            // [ name_of_instance ] ( output_terminal , input_terminal { , input_terminal } ) { , udp_instance }
            while (!word.Eof)
            {
                string instanceName = "";

                if (General.IsIdentifier(word.Text))
                {
                    instanceName = word.Text;
                    word.Color(VerilogColorType.Identifier);
                    word.MoveNext();
                }
                else if (word.Text == "(")
                {
                    // implicit name_of_instance
                }else
                {
                    if (word.Prototype) word.AddError("illegal instance name");
                    word.SkipToKeyword(";");
                    return null;
                }

                if (word.RootParsedDocument.Project == null) throw new Exception();

                UdpInstantiation udpInstantiation = new UdpInstantiation()
                {
                    BeginIndexReference = beginIndexReference,
                    DefinitionReference = word.CrateWordReference(),
                    Name = instanceName,
                    Project = word.RootParsedDocument.Project,
                    SourceName = udpName,
                    ParameterOverrides = new Dictionary<string, Expressions.Expression>(),
                    SourceProjectName = sourceProject.Name,
                    DriveStrength = driveStrength,
                    Delay2 = delay2
                };
                udpInstantiation.BlockBeginIndexReference = blockBeginIndexReference;

                if (word.CompletionContext != null)
                {
                    // do not update building block tree @ code completion partial parse
                }
                else if (word.Prototype)
                {
                    udpInstantiation.Prototype = true;

                    if (udpInstantiation.Name == null)
                    {
                        //
                    }
                    else if (nameSpace.NamedElements.ContainsIBuldingBlockInstantiation(udpInstantiation.Name))
                    {
                        word.AddPrototypeError("instance name duplicated");
                    }
                    else
                    {
                        nameSpace.NamedElements.Add(udpInstantiation.Name, udpInstantiation);
                    }
                }
                else
                {
                    if (udpInstantiation.Name == null)
                    {
                        //
                    }
                    else if (nameSpace.NamedElements.ContainsIBuldingBlockInstantiation(udpInstantiation.Name))
                    {
                        // duplicated; just replace so that prototype flag is cleared
                        nameSpace.NamedElements.Replace(udpInstantiation.Name, udpInstantiation);
                    }
                    else
                    {
                        nameSpace.NamedElements.Add(udpInstantiation.Name, udpInstantiation);
                    }
                }


                if (word.Text != "(")
                {
                    word.AddError("( expected");
                    word.SkipToKeyword(";");
                    if (word.Text == ";") word.MoveNext();
                    return itemFilter;
                }
                word.MoveNext();

                parseListOfPortConnections(word, nameSpace, instancedUdp, udpInstantiation, udpIdentifier);

                if (word.Text != ")")
                {
                    word.AddError(") expected");
                    return itemFilter;
                }
                word.MoveNext();
                udpInstantiation.LastIndexReference = word.CreateIndexReference();
                if (!word.Prototype && word.CompletionContext == null) nameSpace.DocumentRegions.Add(udpInstantiation);

                if (!word.Prototype && word.Active && udpInstantiation.BlockBeginIndexReference != null)
                {
                    word.AppendBlock(udpInstantiation.BlockBeginIndexReference, udpInstantiation.LastIndexReference);
                }

                if (word.Text != ",") break;
                word.MoveNext();
            }

            if (word.Text != ";")
            {
                word.AddError("; expected");
                return itemFilter;
            }
            word.MoveNext();
            return itemFilter;
        }

        private static void parseListOfPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Primitive? instancedUdp,
            UdpInstantiation udpInstantiation,
            WordReference udpIdentifier)
        {
            /*
            udp_instance ::= [ name_of_instance ] ( output_terminal , input_terminal { , input_terminal } )

            All UDP port connections must be positional (ordered_port_connection), so we
            do not implement named connections / wildcard here.  The order is:
            output_terminal, input_terminal, input_terminal, ...
            */

            // (EOF just after "(" ): hint for the output terminal (PortsList[0])
            if (word.CompletionContext != null && word.Eof)
            {
                Port? port = null;
                if (instancedUdp != null && instancedUdp.PortsList.Count > 0)
                {
                    port = instancedUdp.PortsList[0];
                }
                if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                return;
            }

            // First: output_terminal (net_lvalue). Use ParseCreateVariableLValue for assignment semantics.
            Expressions.Expression? output = Expressions.Expression.ParseCreateVariableLValue(word, nameSpace, true);
            if (output == null)
            {
                if (!word.Prototype) word.AddError("udp output terminal expected");
            }
            else
            {
                if (!word.Prototype && output.Reference != null) output.AssertAssigned();
            }

            // Then: input_terminal { , input_terminal }
            int inputIndex = 0;
            while (!word.Eof && word.Text == ",")
            {
                word.MoveNext();

                // (EOF just after "," e.g. "udp0(out, "): hint for the next input terminal (PortsList[1 + inputIndex])
                if (word.CompletionContext != null && word.Eof)
                {
                    Port? port = null;
                    if (instancedUdp != null && instancedUdp.PortsList.Count > 1 + inputIndex)
                    {
                        port = instancedUdp.PortsList[1 + inputIndex];
                    }
                    if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                    return;
                }

                Expressions.Expression? input = Expressions.Expression.ParseCreateAcceptImplicitNet(word, nameSpace, false);
                if (input == null)
                {
                    word.AddError("illegal udp input terminal");
                }
                else
                {
                    connectUdpPort(udpInstantiation, instancedUdp, inputIndex, output, input, word.Prototype);
                }

                inputIndex++;

                // (EOF just after an expression, e.g. "udp0(out, in1"): hint for the current input terminal
                if (word.CompletionContext != null && word.Eof)
                {
                    Port? port = null;
                    if (instancedUdp != null && instancedUdp.PortsList.Count > 1 + inputIndex)
                    {
                        port = instancedUdp.PortsList[1 + inputIndex];
                    }
                    if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                    return;
                }
            }

            udpInstantiation.LastIndexReference = word.CreateIndexReference();
        }

        private static void connectUdpPort(
            UdpInstantiation udpInstantiation,
            Primitive? instancedUdp,
            int inputIndex,
            Expressions.Expression? output,
            Expressions.Expression input,
            bool prototype)
        {
            // Track the named port in the connection dictionary as a fallback for CreateString.
            // UDP always has exactly one output (PortsList[0]) followed by N inputs (PortsList[1..]).
            if (instancedUdp != null && !prototype)
            {
                if (instancedUdp.PortsList.Count > 1 + inputIndex && inputIndex >= 0)
                {
                    string portName = instancedUdp.PortsList[1 + inputIndex].Name;
                    udpInstantiation.PortConnection[portName] = input;
                }
            }
        }

        public string? CreateString()
        {
            return CreateString("\t");
        }

        public string? CreateString(string indent)
        {
            return CreateString(indent, "\t", "\n");
        }

        /// <summary>
        /// Builds the UDP instantiation with the caller's indent unit and line
        /// ending (see <c>ModuleInstantiation.CreateString</c>). UDP text is a
        /// single line, so only the line ending is observable.
        /// </summary>
        public string? CreateString(string indent, string indentUnit, string newLine)
        {
            Primitive? instancedUdp = GetInstancedBuildingBlock() as Primitive;
            if (instancedUdp == null) return null;

            if (string.IsNullOrEmpty(newLine)) newLine = "\n";

            StringBuilder sb = new StringBuilder();
            sb.Append(SourceName);
            sb.Append(" ");

            // DriveStrength.CreateString() is intentionally not used here to avoid
            // ambiguous resolution between the legacy and modern DriveStrength
            // implementations; users can recover the textual form via a separate
            // helper or a code generator when needed.
            if (DriveStrength != null)
            {
                sb.Append("(strength) ");
            }

            if (Delay2 != null)
            {
                sb.Append("#(");
                if (Delay2.DelayValue0 != null) sb.Append(Delay2.DelayValue0.CreateString());
                if (Delay2.DelayValue1 != null)
                {
                    sb.Append(", ");
                    sb.Append(Delay2.DelayValue1.CreateString());
                }
                sb.Append(") ");
            }

            sb.Append(Name);
            sb.Append(" (");
            if (instancedUdp.PortsList.Count > 0)
            {
                // Output terminal
                sb.Append(" ");
                if (PortConnection.ContainsKey(instancedUdp.PortsList[0].Name))
                {
                    sb.Append(PortConnection[instancedUdp.PortsList[0].Name].CreateString());
                }
                // Input terminals
                for (int i = 1; i < instancedUdp.PortsList.Count; i++)
                {
                    sb.Append(", ");
                    if (PortConnection.ContainsKey(instancedUdp.PortsList[i].Name))
                    {
                        sb.Append(PortConnection[instancedUdp.PortsList[i].Name].CreateString());
                    }
                }
                sb.Append(" ");
            }
            sb.Append(");");
            string text = sb.ToString();
            return newLine == "\n" ? text : text.Replace("\n", newLine);
        }

        // UDP instantiation has no parameter id concept (UDPs do not accept parameter overrides).
        public string ParameterId
        {
            get { return SourceName + ":"; }
        }
    }
}
