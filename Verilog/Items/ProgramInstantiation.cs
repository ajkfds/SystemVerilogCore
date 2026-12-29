using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;
using SystemVerilogCore.Verilog.Expressions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Verilog.Items
{
    public class ProgramInstantiation : NamedItem, IBuildingBlockInstantiation, INamedElement, IDocumentRegeion
    {
        public NamedElements NamedElements { get; } = new NamedElements();


        public virtual VerilogColorType ColorType { get { return VerilogColorType.Identifier; } }

        /*
        program_instantiation ::= program_identifier [ parameter_value_assignment ] hierarchical_instance { , hierarchical_instance } ;
        parameter_value_assignment ::= # ( [ list_of_parameter_assignments ] )
        list_of_parameter_assignments ::= ordered_parameter_assignment { , ordered_parameter_assignment } | named_parameter_assignment { , named_parameter_assignment }
        ordered_parameter_assignment ::= expression
        named_parameter_assignment ::= .parameter_identifier ( [ expression ] )
        hierarchical_instance ::= name_of_instance ( [ list_of_port_connections ] )
        name_of_instance ::= module_instance_identifier [ range ]
        list_of_port_connections ::= ordered_port_connection { , ordered_port_connection } | named_port_connection { , named_port_connection }
        ordered_port_connection ::= { attribute_instance } [ expression ]
        named_port_connection ::= { attribute_instance } .port_identifier ( [ expression ] ) | { attribute_instance } .*
        */

        public required string SourceName { get; init; }
        public required string SourceProjectName { get; init; }
        public required Dictionary<string, Expressions.Expression> ParameterOverrides { get; init; }

        public Dictionary<string, Expressions.Expression> PortConnection { get; set; } = new Dictionary<string, Expressions.Expression>();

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
        /// instantiated program, or null.
        /// </summary>
        public Port? ResolvePort(string portName)
        {
            if (string.IsNullOrEmpty(portName)) return null;

            // Resolve in the project that defines the program (the "@project"
            // target when specified); the local project's DefinitionNameSpace
            // does not contain a cross-project program.
            SystemVerilogCore.Projects.IVerilogProject sourceProject = GetInstancedBuildingBlockProject();
            VerilogProjectSettings? sourceProjectProperty = sourceProject.Settings;
            if (sourceProjectProperty == null) return null;

            Program? originalProgram =
                sourceProjectProperty.DefinitionNameSpace.Get(SourceName) as Program;
            if (originalProgram == null) return null;

            return originalProgram.Ports.TryGetValue(portName, out Port? port) ? port : null;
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
        public IndexReference? BlockBeginIndexReference { get; set; } = null;
        public IndexReference? LastIndexReference { get; set; }


        public static async Task<bool> ParseAsync(WordScanner word, NameSpace nameSpace)
        {
            if (word.CompletionContext != null)
            {
                word.CompletionContext.AppendExpression();
            }

            // program instantiation can be placed only in module, interface, or program
            BuildingBlock buildingBlock = nameSpace.BuildingBlock as BuildingBlock;
            if (buildingBlock == null) return false;

            if (!General.IsSimpleIdentifier(word.Text)) return false;
            if (General.ListOfKeywords.Contains(word.Text)) return false;

            SystemVerilogCore.Projects.IVerilogProject sourceProject = word.Project;

            var programIdentifier = word.CrateWordReference();
            string programName = word.Text;
            IndexReference beginIndexReference = word.CreateIndexReference();


            // Get the instanced program
            Program? instancedProgram = word.ProjectProperty.DefinitionNameSpace.Get(programName) as Program;
            if (instancedProgram == null)
            {
                // module instanceである可能性がある。
                return false;
                //word.AddError("unfound program");
                //word.RootParsedDocument.ReparseRequested = true;
                //if (!word.RootParsedDocument.UnfoundModules.Contains(programName)) word.RootParsedDocument.UnfoundModules.Add(programName);

            }
            // Register the referenced program name so that SimulationSetup can collect
            // the program definition file (missing definition is reported as unfound there).
            if (instancedProgram.File != null && !word.RootParsedDocument.DefinitionNameSpaceRefs.ContainsKey(instancedProgram.File.Id))
            {
                word.RootParsedDocument.DefinitionNameSpaceRefs.Add(
                    instancedProgram.File.Id,
                    new SystemVerilogCore.Verilog.VerilogRelatedFileReference(
                        (SystemVerilogCore.Verilog.IVerilogNameSpaceFile)instancedProgram.File));
            }


            word.MoveNext();
            IndexReference blockBeginIndexReference = word.CreateIndexReference();

            string next = word.NextText;
            // program_instantiation ::= program_identifier [ parameter_value_assignment ] hierarchical_instance ...
            // After the program identifier, the next token must be either "#" (parameter_value_assignment)
            // or an instance name (identifier) followed by "(" / "[" / ";". See ModuleInstantiation for
            // the equivalent check: requiring the *current* token to be an identifier hides errors when
            // the token after the name is not an identifier at all (e.g. "AAAAAA.BBBB").
            bool validInstanceStart = General.IsIdentifier(word.Text) &&
                (next == "(" || next == "[" || next == ";");
            if (word.Text != "#" && !validInstanceStart)
            {
                programIdentifier.AddError("illegal program item");
                word.SkipToKeyword(";");
                if (word.Text == ";") word.MoveNext();
                return true;
            }
            programIdentifier.Color(VerilogColorType.Keyword);

            Dictionary<string, Expressions.Expression> parameterOverrides = new Dictionary<string, Expressions.Expression>();

            if (word.Text == "#") // parameter
            {
                ParameterValueAssignment.ParseCreate(word, nameSpace, parameterOverrides, instancedProgram);
            }

            while (!word.Eof)
            {
                word.Color(VerilogColorType.Identifier);

                if (!General.IsIdentifier(word.Text))
                {
                    if (word.Prototype) word.AddError("illegal instance name");
                    word.SkipToKeyword(";");
                }

                if (word.RootParsedDocument.Project == null) throw new Exception();

                ProgramInstantiation programInstantiation = new ProgramInstantiation()
                {
                    BeginIndexReference = beginIndexReference,
                    DefinitionReference = word.CrateWordReference(),
                    Name = word.Text,
                    Project = word.RootParsedDocument.Project,
                    SourceName = programName,
                    ParameterOverrides = parameterOverrides,
                    SourceProjectName = sourceProject.Name
                };
                programInstantiation.BlockBeginIndexReference = blockBeginIndexReference;

                // Swap to parameter overridden program
                if (instancedProgram != null)
                {
                    if (parameterOverrides.Count != 0)
                    {
                        instancedProgram = word.ProjectProperty.GetInstancedBuildingBlock(programInstantiation) as Program;
                    }

                    if (instancedProgram == null)
                    {
                        // The parameter-overridden parse result is not available yet
                        // (base parse of the instantiated program has not run). This is
                        // a transient state resolved by the hierarchy reparse, so only
                        // trigger a reparse instead of surfacing an error to the user.
                        // Also skip it during the prototype pass / partial (autocomplete)
                        // parse and for non-generated generate branches.
                        if (!word.Prototype && !word.IsPartialParse && word.Active)
                        {
                            word.RootParsedDocument.ReparseRequested = true;
                        }
                    }
                }

                if (word.CompletionContext != null)
                {
                    // do not update building block tree @ code completion partial parse
                }
                else if (word.Prototype)
                {
                    programInstantiation.Prototype = true;

                    if (programInstantiation.Name == null)
                    {
                        // 
                    }
                    else if (nameSpace.NamedElements.ContainsIBuldingBlockInstantiation(programInstantiation.Name))
                    {   // duplicated
                        word.AddPrototypeError("instance name duplicated");
                    }
                    else
                    {
                        nameSpace.NamedElements.Add(programInstantiation.Name, programInstantiation);
                    }
                }
                else
                {
                    if (programInstantiation.Name == null)
                    {
                        // 
                    }
                    else if (nameSpace.NamedElements.ContainsIBuldingBlockInstantiation(programInstantiation.Name))
                    {   // duplicated
                        if (((IBuildingBlockInstantiation)nameSpace.NamedElements[programInstantiation.Name]).Prototype)
                        {
                            ProgramInstantiation? prog = nameSpace.NamedElements[programInstantiation.Name] as ProgramInstantiation;
                            if (prog != null)
                            {
                                programInstantiation = prog;
                                programInstantiation.Prototype = false;
                            }
                        }
                    }
                }

                word.MoveNext();

                if (word.Text != "(")
                {
                    word.AddError("( expected");
                    word.SkipToKeyword(";");
                    if (word.Text == ";") word.MoveNext();
                    return true;
                }
                word.MoveNext();

                parseListOfPortConnections(word, nameSpace, instancedProgram, programInstantiation, programIdentifier);

                if (word.Text != ")")
                {
                    word.AddError(") expected");
                    return true;
                }
                word.MoveNext();
                programInstantiation.LastIndexReference = word.CreateIndexReference();

                if (!word.Prototype && word.CompletionContext == null) nameSpace.DocumentRegions.Add(programInstantiation);

                if (!word.Prototype && word.Active && programInstantiation.BlockBeginIndexReference != null)
                {
                    word.AppendBlock(programInstantiation.BlockBeginIndexReference, programInstantiation.LastIndexReference);
                }

                if (word.Text != ",") break;
                word.MoveNext();
            }

            if (word.Text != ";")
            {
                word.AddError("; expected");
                return true;
            }
            word.MoveNext();
            return true;
        }

        private static void parseListOfPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Program? instancedProgram,
            ProgramInstantiation programInstantiation,
            WordReference programIdentifier)
        {
            /*
            list_of_port_connections ::= 
                  ordered_port_connection { "," ordered_port_connection }
                | named_port_connection { "," named_port_connection }
             */

            if (word.GetCharAt(0) == '.')
            { // named port assignment
                parseNamedPortConnections(word, nameSpace, instancedProgram, programInstantiation, programIdentifier);
            }
            else
            { // ordered port assignment
                parseOrderedPortConnections(word, nameSpace, instancedProgram, programInstantiation, programIdentifier);
            }
        }

        private static void parseOrderedPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Program? instancedProgram,
            ProgramInstantiation programInstantiation,
            WordReference programIdentifier)
        {
            /*
            ordered_port_connection ::= { attribute_instance } [ expression ]
             */
            int i = 0;
            while (!word.Eof && word.Text != ")")
            {
                // (EOF just after "(" or ","): hint for the next ordered port
                if (word.CompletionContext != null && word.Eof)
                {
                    if (instancedProgram != null && i < instancedProgram.PortsList.Count)
                    {
                        Port port = instancedProgram.PortsList[i];
                        word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                    }
                    return;
                }

                string portName = "";
                if (instancedProgram != null && i < instancedProgram.PortsList.Count)
                {
                    portName = instancedProgram.PortsList[i].Name;
                    Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);
                    if (word.Prototype && expression != null && !programInstantiation.PortConnection.ContainsKey(portName)) programInstantiation.PortConnection.Add(portName, expression);
                }
                else
                {
                    if (instancedProgram != null) word.AddError("illegal port connection");
                    Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);
                }

                // EOF just after an expression (e.g. "prog0(clk"): hint for the current port
                if (word.CompletionContext != null && word.Eof)
                {
                    if (instancedProgram != null && i < instancedProgram.PortsList.Count)
                    {
                        Port port = instancedProgram.PortsList[i];
                        word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                    }
                    return;
                }

                if (word.Text != ",")
                {
                    break;
                }
                else
                {
                    word.MoveNext();
                }
            }
        }

        private static void parseNamedPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Program? instancedProgram,
            ProgramInstantiation programInstantiation,
            WordReference programIdentifier)
        {
            /*
            named_port_connection ::= 
                  { attribute_instance } "." port_identifier [ "(" [ expression ] ")" ] 
                | { attribute_instance } ".*"
             */

            bool wildcardConnection = false;

            if (word.Eof) return;

            List<string> notWrittenPortName;
            if (instancedProgram == null)
            {
                notWrittenPortName = new List<string>();
            }
            else
            {
                notWrittenPortName = instancedProgram.Ports.Keys.ToList();
            }

            WordReference? wildcardRef = null;
            while (!word.Eof && word.Text == ".")
            {
                word.MoveNext();    // .
                if (word.Text == "*") // wildcard named port connection (.*)
                {
                    wildcardConnection = true;
                    word.Color(VerilogColorType.Identifier);
                    wildcardRef = word.GetReference();
                    word.MoveNext();
                    if (word.Text != ",")
                    {
                        break;
                    }
                    else
                    {
                        word.MoveNext();
                    }
                    continue;
                }

                string portName = word.Text;
                IndexReference startRef = word.CreateIndexReference();
                if (notWrittenPortName.Contains(portName)) notWrittenPortName.Remove(portName);
                WordReference pinReference = word.GetReference();
                word.Color(VerilogColorType.Identifier);

                if (word.Prototype)
                {
                    if (programInstantiation.PortConnection.ContainsKey(portName))
                    {
                        word.AddPrototypeError("duplicated");
                    }
                    word.MoveNext();
                }
                else
                {
                    if (instancedProgram != null)
                    {
                        if (instancedProgram.Ports.ContainsKey(portName))
                        {

                        }
                        else
                        {
                            word.AddError("illegal port name");
                        }
                    }
                    word.MoveNext();

                    PortReference pRef = new PortReference(portName, startRef, word.CreateIndexReference());
                    programInstantiation.PortReferences.Add(pRef);
                }

                if (word.Text == "(")
                {
                    parseNamedPortConnection(word, nameSpace, instancedProgram, programInstantiation, portName, programIdentifier);
                }
                else
                {
                    // Implicit port connection
                    parseImplicitPortConnection(word, nameSpace, instancedProgram, programInstantiation, portName, pinReference, programIdentifier);
                }

                if (word.Text != ",")
                {
                    break;
                }
                else
                {
                    word.MoveNext();
                }
            }

            if (notWrittenPortName.Count != 0 && !word.Prototype)
            {
                if (wildcardConnection)
                {
                    parseWildcardPortConnection(word, nameSpace, instancedProgram, programInstantiation, notWrittenPortName, wildcardRef);
                }
                else
                {
                    programIdentifier.AddWarning("missing port " + notWrittenPortName[0]);
                }
            }
        }

        private static void parseWildcardPortConnection(
            WordScanner word,
            NameSpace nameSpace,
            Program? instancedProgram,
            ProgramInstantiation programInstantiation,
            List<string> notWrittenPortName,
            WordReference? wildcardRef)
        {
            if (instancedProgram == null) return;
            if (wildcardRef == null) throw new Exception();

            foreach (string portName in notWrittenPortName)
            {
                DataObject? targetObject = nameSpace.NamedElements.GetDataObject(portName);
                if (targetObject == null)
                {
                    wildcardRef.ApplyRule(word.RuleSet.NotAllPortConnectedWithWildcardNamedPortConnections, "\nport :" + portName);
                    continue;
                }
                Port port = instancedProgram.Ports[portName];

                Expressions.Expression? expression = Expressions.DataObjectReference.Create(targetObject, nameSpace);
                if (port.Direction == Port.DirectionEnum.Output)
                {
                    targetObject.AssignedReferences.Add(wildcardRef);
                }
                else
                {
                    targetObject.UsedReferences.Add(wildcardRef);
                }

                connectPort(word, programInstantiation, instancedProgram, portName, expression);
            }
        }

        private static void parseNamedPortConnection(
            WordScanner word,
            NameSpace nameSpace,
            Program? instancedProgram,
            ProgramInstantiation programInstantiation,
            string portName,
            WordReference programIdentifier)
        {
            if (word.Text != "(") throw new Exception();
            var startRef = word.GetReference();
            word.MoveNext();

            // (EOF just after ".name("): hint for this port
            if (word.CompletionContext != null && word.Eof)
            {
                Port? port = instancedProgram != null && instancedProgram.Ports.ContainsKey(portName) ? instancedProgram.Ports[portName] : null;
                if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                return;
            }

            bool outPort = false;
            if (instancedProgram != null && instancedProgram.Ports.ContainsKey(portName))
            {
                if (instancedProgram.Ports[portName].Direction == DataObjects.Port.DirectionEnum.Output
                    || instancedProgram.Ports[portName].Direction == DataObjects.Port.DirectionEnum.Inout)
                {
                    outPort = true;
                }
            }

            if (word.Text == ")")
            {
                if (!outPort)
                {
                    WordReference.CreateReferenceRange(startRef, word.GetReference()).AddWarning("floating input");
                }
                word.MoveNext();
                return;
            }

            Expressions.Expression? expression;
            if (outPort)
            {
                expression = Expressions.Expression.ParseCreateVariableLValue(word, nameSpace, true);
            }
            else
            {
                expression = Expressions.Expression.ParseCreateAcceptImplicitNet(word, nameSpace, false);
            }

            // EOF just after the connection expression (e.g. ".clk(clk_in"): hint for this port
            if (word.CompletionContext != null && word.Eof)
            {
                Port? port = instancedProgram != null && instancedProgram.Ports.ContainsKey(portName) ? instancedProgram.Ports[portName] : null;
                if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                return;
            }

            if (expression != null)
            {
                connectPort(word, programInstantiation, instancedProgram, portName, expression);
                if (word.Text == ")")
                {
                    word.MoveNext();
                }
                else
                {
                    word.AddError(") expected");
                }
            }
            else
            {
                word.AddError("illegal port connection");
                if (word.Text == ")")
                {
                    word.MoveNext();
                    return;
                }
                while (true)
                {
                    if (new List<string> { "endmodule", "endtask", "end", "endinterface", "endfunction", "endprogram" }.Contains(word.Text)) return;
                    if (word.Text == ")")
                    {
                        word.MoveNext();
                        return;
                    }
                    word.MoveNext();
                }
            }
        }

        private static void parseImplicitPortConnection(
            WordScanner word,
            NameSpace nameSpace,
            Program? instancedProgram,
            ProgramInstantiation programInstantiation,
            string portName,
            WordReference pinReference,
            WordReference programIdentifier)
        {
            if (instancedProgram == null) return;
            DataObject? targetObject = nameSpace.NamedElements.GetDataObject(portName);

            if (targetObject == null)
            {
                word.AddError("illegal port connection");
                return;
            }
            if (!instancedProgram.Ports.ContainsKey(portName))
            {
                word.AddError("illegal port connection : " + portName);
                return;
            }
            Port port = instancedProgram.Ports[portName];

            Expressions.Expression? expression = Expressions.DataObjectReference.Create(targetObject, nameSpace);
            if (port.Direction == Port.DirectionEnum.Output)
            {
                targetObject.AssignedReferences.Add(pinReference);
            }
            else
            {
                targetObject.UsedReferences.Add(pinReference);
            }

            connectPort(word, programInstantiation, instancedProgram, portName, expression);
        }

        private static void connectPort(
            WordScanner word,
            ProgramInstantiation programInstantiation,
            Program? instancedProgram,
            string portName,
            Expressions.Expression expression)
        {
            if (word.Prototype)
            {
                if (expression != null && !programInstantiation.PortConnection.ContainsKey(portName))
                {
                    programInstantiation.PortConnection.Add(portName, expression);
                }
            }
            else
            {
                if (expression != null && programInstantiation.PortConnection.ContainsKey(portName))
                {
                    programInstantiation.PortConnection[portName] = expression;
                }
            }
        }

        public string? CreateString()
        {
            return CreateString("\t");
        }

        public string ParameterId
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(SourceName);
                sb.Append(":");
                foreach (var kvp in ParameterOverrides)
                {
                    sb.Append(kvp.Key);
                    sb.Append("=");
                    sb.Append(kvp.Value.Value.ToString());
                    sb.Append(",");
                }
                return sb.ToString();
            }
        }

        public string? CreateString(string indent)
        {
            return CreateString(indent, "\t", "\n");
        }

        /// <summary>
        /// Builds the program instantiation with the caller's indent unit and
        /// line ending (see <c>ModuleInstantiation.CreateString</c>).
        /// </summary>
        public string? CreateString(string indent, string indentUnit, string newLine)
        {
            Program? instancedProgram = GetInstancedBuildingBlock() as Program;
            if (instancedProgram == null) return null;

            if (string.IsNullOrEmpty(indentUnit)) indentUnit = "\t";
            if (string.IsNullOrEmpty(newLine)) newLine = "\n";

            StringBuilder sb = new StringBuilder();
            bool first;

            // Contents of the parentheses sit one level deeper than the statement
            // (see ModuleInstantiation.CreateString for why).
            string memberIndent = indent + indentUnit;

            sb.Append(SourceName);
            sb.Append(" ");

            if (instancedProgram.PortParameterNameList.Count != 0)
            {
                sb.Append("#(\n");

                first = true;
                foreach (var paramName in instancedProgram.PortParameterNameList)
                {
                    if (!first) sb.Append(",\n");
                    sb.Append(memberIndent);
                    sb.Append(".");
                    sb.Append(paramName);
                    sb.Append("\t( ");
                    if (ParameterOverrides.ContainsKey(paramName))
                    {
                        sb.Append(ParameterOverrides[paramName].CreateString());
                    }
                    sb.Append(" )");
                    first = false;
                }
                sb.Append("\n").Append(indent).Append(") ");
            }

            sb.Append(Name);
            sb.Append(" (\n");

            first = true;
            string? portGroupName = null;
            foreach (var port in instancedProgram.Ports.Values)
            {
                if (!first) sb.Append(",\n");

                if (port.PortGroupName != portGroupName)
                {
                    portGroupName = port.PortGroupName;
                    // The STATEMENT's indent, like ModuleInstantiation and the
                    // snippet builder: the group comment annotates the
                    // connection list, not a single member row.
                    sb.Append(indent).Append("// ");
                    sb.Append(portGroupName);
                    sb.Append("\n");
                }
                sb.Append(memberIndent);
                sb.Append(".");
                sb.Append(port.Name);
                sb.Append("\t");
                sb.Append("( ");
                if (PortConnection.ContainsKey(port.Name))
                {
                    sb.Append(PortConnection[port.Name].CreateString());
                }
                sb.Append(" )");
                first = false;
            }
            sb.Append("\n").Append(indent).Append(");");

            // The caller's ending is applied once, at the end (see
            // ModuleInstantiation.CreateString), so no branch emits its own.
            string text = sb.ToString();
            return newLine == "\n" ? text : text.Replace("\n", newLine);
        }
    }
}
