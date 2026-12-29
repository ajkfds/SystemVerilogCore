using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Verilog.Items
{
    public class InterfaceInstance : DataObject, IBuildingBlockInstantiation, INamedElement, IDocumentRegeion
    {
        // Public because the editor builds one to represent an interface instance
        // in its item tree. That was an intra-assembly call before the parser moved
        // into the UI-free assembly, so `internal` no longer reaches it.
        public InterfaceInstance() { }
        public override VerilogColorType ColorType { get { return VerilogColorType.Variable; } }
        public Attribute? Attribute { get; set; }

        public required WordReference DefinitionReference { get; init; }

        [JsonIgnore]
        public required NameSpace InstancedNameSpace { get; init; }

        /// <summary>
        /// The project this instance belongs to, typed as the UI-free
        /// <see cref="SystemVerilogCore.Projects.IVerilogProject"/> so the parser
        /// does not depend on the editor's project type.
        /// </summary>
        [JsonIgnore]
        public required SystemVerilogCore.Projects.IVerilogProject Project { get; init; }

        public Dictionary<string, string> Properties = new Dictionary<string, string>();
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

        public required string SourceName { get; init; }

        /// <summary>
        /// The project that declares the instantiated interface. Interface
        /// instantiations have no <c>// @project</c> form, so this is always the
        /// instance's own project - which is exactly what makes the
        /// cross-project test in the hierarchy answer "local" for them.
        /// </summary>
        public string SourceProjectName => Project.Name;

        //        public string? ModPortName { get; set; }
        public required Dictionary<string, Expressions.Expression> ParameterOverrides { get; init; }
        public Dictionary<string, Expressions.Expression> PortConnection { get; set; } = new Dictionary<string, Expressions.Expression>();

        public required IndexReference BeginIndexReference { get; init; }
        public required IndexReference BlockBeginIndexReference { get; set; }
        public IndexReference? LastIndexReference { get; set; }
        public void AppendLabel(IndexReference iref, SystemVerilogCore.Documents.VerilogLabel label)
        {
        }
        public string OverrideParameterID
        {
            get
            {
                if (ParameterOverrides.Count == 0) return "";
                StringBuilder sb = new StringBuilder();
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


        public bool Prototype { get; set; } = false;

        public static InterfaceInstance CreatePortInstance(WordScanner word, string sourceInterfaceName, NameSpace nameSpace)
        {
            InterfaceInstance interfaceInstantiation = new InterfaceInstance()
            {
                BeginIndexReference = word.CreateIndexReference(),
                DefinitionReference = word.CrateWordReference(),
                Name = word.Text,
                ParameterOverrides = new Dictionary<string, Expressions.Expression>(),
                Project = word.Project,
                SourceName = sourceInterfaceName,
                InstancedNameSpace = nameSpace,
                BlockBeginIndexReference = word.CreateIndexReference()
            };
            Interface? interface_ = interfaceInstantiation.Interface;
            if (interface_ == null) return interfaceInstantiation;
            //foreach (var modPort in interface_.NamedElements.Values.OfType<ModPort>())
            //{
            //    interface_.ModPorts.cl
            //}
            copyItems(interfaceInstantiation, interface_);

            return interfaceInstantiation;
        }

        public Interface? Interface
        {
            get
            {
                Interface? instancedInterface;
                BuildingBlock? buildingBlock = InstancedNameSpace.BuildingBlock.SearchBuildingBlockUpward(SourceName);
                if (buildingBlock is Interface)
                {
                    instancedInterface = (Interface)buildingBlock;
                    return instancedInterface;
                }

                instancedInterface = ProjectProperty.DefinitionNameSpace.Get(SourceName) as Interface;
                return instancedInterface;
            }
        }

        /*
        interface_instantiation  ::= interface_identifier [ parameter_value_assignment ] hierarchical_instance { , hierarchical_instance } ;
        parameter_value_assignment ::= # ( [ list_of_parameter_assignments ] )
        hierarchical_instance ::= name_of_instance ( [ list_of_port_connections ] )
         */
        public static void Parse(WordScanner word, NameSpace nameSpace)
        {

            // interface instantiation can be placed only in module,or interface
            IModuleOrInterface? moduleOrInterface = nameSpace.BuildingBlock as IModuleOrInterface;
            if (moduleOrInterface == null) return;

            // create word reference to add message onto this name
            WordReference interfaceIdentifier = word.CrateWordReference();

            // check interface name
            string interfaceName = word.Text;
            Interface? instancedInterface = word.ProjectProperty.DefinitionNameSpace.Get(interfaceName) as Interface;
            if (instancedInterface == null) return;   // this identifier is not interface name

            if (instancedInterface.File != null && !word.RootParsedDocument.DefinitionNameSpaceRefs.ContainsKey(instancedInterface.File.Id))
            {
                word.RootParsedDocument.DefinitionNameSpaceRefs.Add(
                    instancedInterface.File.Id,
                    new SystemVerilogCore.Verilog.VerilogRelatedFileReference(
                        (SystemVerilogCore.Verilog.IVerilogNameSpaceFile)instancedInterface.File));
            }


            IndexReference beginIndexReference = word.CreateIndexReference();
            word.MoveNext(); // interface name

            IndexReference blockBeginIndexReference = word.CreateIndexReference();

            string next = word.NextText;
            // interface_instantiation ::= interface_identifier [ parameter_value_assignment ] hierarchical_instance ...
            // Same check as ModuleInstantiation / ProgramInstantiation: an instance name
            // must be an identifier followed by "(" / "[" / ";". Requiring the *current*
            // token to be an identifier hides errors when the token after the interface
            // name is not an identifier at all (e.g. "AAAAAA.BBBB").
            bool validInstanceStart = General.IsIdentifier(word.Text) &&
                (next == "(" || next == "[" || next == ";");
            if (word.Text != "#" && !validInstanceStart)
            {
                interfaceIdentifier.AddError("illegal module item");
                word.SkipToKeyword(";");
                return;
            }
            interfaceIdentifier.Color(VerilogColorType.Keyword);

            // get parameters to override interface port parameter
            Dictionary<string, Expressions.Expression> parameterOverrides = new Dictionary<string, Expressions.Expression>();
            if (word.Text == "#") // parse parameter override
            {
                word.Color(VerilogColorType.Keyword);
                word.MoveNext();

                if (word.Text != "(")
                {
                    word.AddError("( expected");
                    word.SkipToKeyword(";");
                    return;
                }
                word.MoveNext();

                if (word.Text == ".")
                { // named parameter assignment
                    while (!word.Eof && word.Text == ".")
                    {
                        bool error = false;
                        word.MoveNext();
                        word.Color(VerilogColorType.Parameter);
                        string paramName = word.Text;
                        if (instancedInterface != null && !instancedInterface.PortParameterNameList.Contains(paramName))
                        {
                            word.AddError("illegal parameter name");
                            error = true;
                        }
                        word.MoveNext();

                        if (word.Text != "(")
                        {
                            word.AddError("( expected");
                        }
                        else
                        {
                            word.MoveNext();
                        }
                        Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);
                        if (expression == null)
                        {
                            error = true;
                        }
                        else if (!expression.Constant)
                        {
                            word.AddError("port parameter should be constant");
                            error = true;
                        }

                        if (!error)//& word.Prototype)
                        {
                            if (parameterOverrides.ContainsKey(paramName))
                            {
                                word.AddPrototypeError("duplicated");
                            }
                            else
                            {
                                if (expression != null) parameterOverrides.Add(paramName, expression);
                            }
                        }

                        if (word.Text != ")")
                        {
                            word.AddError(") expected");
                        }
                        else
                        {
                            word.MoveNext();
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
                else
                { // ordered paramater assignment
                    int i = 0;
                    while (!word.Eof && word.Text != ")")
                    {
                        Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);
                        if (instancedInterface != null)
                        {
                            if (i >= instancedInterface.PortParameterNameList.Count)
                            {
                                word.AddError("too many parameters");
                            }
                            else
                            {
                                string paramName = instancedInterface.PortParameterNameList[i];
                                if (word.Prototype && expression != null)
                                {
                                    if (parameterOverrides.ContainsKey(paramName))
                                    {
                                        word.AddError("duplicated");
                                    }
                                    else
                                    {
                                        parameterOverrides.Add(paramName, expression);
                                    }
                                }
                            }

                        }
                        i++;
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

                if (word.Text != ")")
                {
                    word.AddError("( expected");
                    return;
                }
                word.MoveNext();
            }



            while (!word.Eof)
            {

                word.Color(VerilogColorType.Variable);
                if (!General.IsIdentifier(word.Text))
                {
                    if (word.Prototype) word.AddError("illegal instance name");
                    word.SkipToKeyword("");
                    return;
                }

                InterfaceInstance interfaceInstance = new InterfaceInstance()
                {
                    BeginIndexReference = beginIndexReference,
                    DefinitionReference = word.CrateWordReference(),
                    Name = word.Text,
                    ParameterOverrides = parameterOverrides,
                    Project = word.RootParsedDocument.Project,
                    SourceName = interfaceName,
                    InstancedNameSpace = nameSpace,
                    BlockBeginIndexReference = blockBeginIndexReference
                };

                // swap to parameter overrided module
                if (instancedInterface != null)
                {
                    if (parameterOverrides.Count != 0)
                    {
                        instancedInterface = word.ProjectProperty.GetInstancedBuildingBlock(interfaceInstance) as Interface;
                    }
                    if (instancedInterface == null) word.RootParsedDocument.ReparseRequested = true;
                }

                // register to upper bulding block
                if (word.CompletionContext != null)
                {
                    // do not update building block tree @ code completion partial parse
                }
                else if (word.Prototype)
                {
                    interfaceInstance.Prototype = true;

                    if (interfaceInstance.Name == null)
                    {
                        // 
                    }
                    else if (moduleOrInterface.NamedElements.ContainsIBuldingBlockInstantiation(interfaceInstance.Name))
                    {   // duplicated
                        word.AddPrototypeError("instance name duplicated");
                    }
                    else
                    {
                        moduleOrInterface.NamedElements.Add(interfaceInstance.Name, interfaceInstance);
                    }
                }
                else
                {
                    if (interfaceInstance.Name == null)
                    {
                        // 
                    }
                    else if (moduleOrInterface.NamedElements.ContainsIBuldingBlockInstantiation(interfaceInstance.Name))
                    {   // duplicated
                        if (((IBuildingBlockInstantiation)moduleOrInterface.NamedElements[interfaceInstance.Name]).Prototype)
                        {
                            InterfaceInstance? inst = moduleOrInterface.NamedElements[interfaceInstance.Name] as InterfaceInstance;
                            interfaceInstance = inst ?? interfaceInstance;
                            interfaceInstance.Prototype = false;
                        }
                        else
                        {
                        }
                    }
                    else
                    {
                        //module.ModuleInstantiations.Add(moduleInstantiation.Name, moduleInstantiation);
                    }
                }

                word.MoveNext();

                if (word.Text != "(")
                {
                    word.AddError("( expected");
                    word.SkipToKeyword(";");
                    if (word.Text == ";") word.MoveNext();
                    return;
                }
                word.MoveNext();

                // (EOF just after instance "("): hint for the first port
                if (word.CompletionContext != null && word.Eof)
                {
                    if (instancedInterface != null && instancedInterface.PortsList.Count != 0)
                    {
                        Port port = instancedInterface.PortsList[0];
                        word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                    }
                    return;
                }

                if (word.GetCharAt(0) == '.')
                { // named parameter assignment
                    while (!word.Eof && word.Text == ".")
                    {
                        word.MoveNext();

                        // (EOF just after "."): hint for this port
                        if (word.CompletionContext != null && word.Eof)
                        {
                            if (instancedInterface != null && instancedInterface.PortsList.Count != 0)
                            {
                                Port port = instancedInterface.PortsList[0];
                                word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                            }
                            return;
                        }

                        string pinName = word.Text;
                        bool outPort = false;
                        word.Color(VerilogColorType.Identifier);
                        if (instancedInterface != null && !word.Prototype)
                        {
                            if (instancedInterface.Ports.ContainsKey(pinName))
                            {
                                if (instancedInterface.Ports[pinName].Direction == Port.DirectionEnum.Output
                                    || instancedInterface.Ports[pinName].Direction == Port.DirectionEnum.Inout)
                                {
                                    outPort = true;
                                }
                            }
                            else
                            {
                                word.AddError("illegal port name");
                            }
                        }
                        if (word.Prototype && interfaceInstance.PortConnection.ContainsKey(pinName))
                        {
                            word.AddError("duplicated");
                        }
                        word.MoveNext();
                        if (word.Text != "(")
                        {
                            word.AddError("( expected");
                        }
                        else
                        {
                            word.MoveNext();
                        }

                        // (EOF just after ".pin("): hint for this port
                        if (word.CompletionContext != null && word.Eof)
                        {
                            if (instancedInterface != null && instancedInterface.Ports.ContainsKey(pinName))
                            {
                                Port port = instancedInterface.Ports[pinName];
                                word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                            }
                            return;
                        }

                        if (outPort)
                        {
                            Expressions.Expression? expression = Expressions.Expression.ParseCreateVariableLValue(word, nameSpace, false);
                            if (word.Prototype && expression != null && !interfaceInstance.PortConnection.ContainsKey(pinName)) interfaceInstance.PortConnection.Add(pinName, expression);

                            if (!word.Prototype)
                            {
                                if (instancedInterface != null && expression != null && expression.BitWidth != null && instancedInterface.Ports.ContainsKey(pinName))
                                {
                                    if (instancedInterface.Ports[pinName].PackedDimensions == null)
                                    {
                                        if (expression.BitWidth != null && expression.Reference != null && expression.BitWidth != 1)
                                        {
                                            expression.Reference.AddWarning("bitwidth mismatch 1 vs " + expression.BitWidth);
                                        }

                                    }
                                    else if (instancedInterface.Ports[pinName].BitWidth != expression.BitWidth && expression.Reference != null)
                                    {
                                        expression.Reference.AddWarning("bitwidth mismatch " + instancedInterface.Ports[pinName].BitWidth + " vs " + expression.BitWidth);
                                    }
                                }
                            }
                        }
                        else
                        {
                            Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);

                            // EOF just after the connection expression (e.g. "inst0(.pin(sig"): hint for this port
                            if (word.CompletionContext != null && word.Eof)
                            {
                                if (instancedInterface != null && instancedInterface.Ports.ContainsKey(pinName))
                                {
                                    Port port = instancedInterface.Ports[pinName];
                                    word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                                }
                                return;
                            }

                            if (word.Prototype && expression != null && !interfaceInstance.PortConnection.ContainsKey(pinName)) interfaceInstance.PortConnection.Add(pinName, expression);

                            if (!word.Prototype)
                            {
                                if (instancedInterface != null && expression != null && expression.BitWidth != null && instancedInterface.Ports.ContainsKey(pinName))
                                {
                                    if (instancedInterface.Ports[pinName].BitWidth == null)
                                    {
                                        if (expression.BitWidth != null && expression.Reference != null && expression.BitWidth != 1)
                                        {
                                            expression.Reference.AddWarning("bitwidth mismatch 1 vs " + expression.BitWidth);
                                        }

                                    }
                                    else if (instancedInterface.Ports[pinName].BitWidth != expression.BitWidth && expression.Reference != null)
                                    {
                                        expression.Reference.AddWarning("bitwidth mismatch " + instancedInterface.Ports[pinName].BitWidth + " vs " + expression.BitWidth);
                                    }
                                }
                            }
                        }

                        // EOF just after the out-port connection expression: hint for this port
                        if (word.CompletionContext != null && word.Eof)
                        {
                            if (instancedInterface != null && instancedInterface.Ports.ContainsKey(pinName))
                            {
                                Port port = instancedInterface.Ports[pinName];
                                word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                            }
                            return;
                        }

                        if (word.Text != ")")
                        {
                            word.AddError(") expected");
                        }
                        else
                        {
                            word.MoveNext();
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
                else
                { // ordered paramater assignment
                    int i = 0;
                    while (!word.Eof && word.Text != ")")
                    {
                        // (EOF just after "(" or ","): hint for the next ordered port
                        if (word.CompletionContext != null && word.Eof)
                        {
                            if (instancedInterface != null && i < instancedInterface.PortsList.Count)
                            {
                                Port port = instancedInterface.PortsList[i];
                                word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                            }
                            return;
                        }

                        string pinName = "";
                        if (instancedInterface != null && i < instancedInterface.PortsList.Count)
                        {
                            pinName = instancedInterface.PortsList[i].Name;
                            Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);
                            if (word.Prototype && expression != null && !interfaceInstance.PortConnection.ContainsKey(pinName)) interfaceInstance.PortConnection.Add(pinName, expression);
                        }
                        else
                        {
                            word.AddError("illegal port connection");
                            Expressions.Expression? expression = Expressions.Expression.ParseCreate(word, nameSpace);
                        }

                        // EOF just after an expression (e.g. "inst0(clk"): hint for the current port
                        if (word.CompletionContext != null && word.Eof)
                        {
                            if (instancedInterface != null && i < instancedInterface.PortsList.Count)
                            {
                                Port port = instancedInterface.PortsList[i];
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
                if (word.Text != ")")
                {
                    word.AddError(") expected");
                    return;
                }
                word.MoveNext();
                interfaceInstance.LastIndexReference = word.CreateIndexReference();

                if (!word.Prototype && word.CompletionContext == null) nameSpace.DocumentRegions.Add(interfaceInstance);

                if (!word.Prototype && word.Active && interfaceInstance.BlockBeginIndexReference != null)
                {
                    word.AppendBlock(interfaceInstance.BlockBeginIndexReference, interfaceInstance.LastIndexReference);
                }

                // copy items from interface
                copyItems(interfaceInstance, instancedInterface);

                if (word.Text != ",") break;
                word.MoveNext();
            }

            if (word.Text != ";")
            {
                word.AddError("; expected");
                return;
            }
            word.MoveNext();
            return;
        }

        private static void copyItems(InterfaceInstance interfaceInstance, Interface? instancedInterface)
        {
            // copy items from interface
            if (instancedInterface != null)
            {
                foreach (var dataObject in instancedInterface.NamedElements.Values.OfType<DataObject>())
                {
                    interfaceInstance.NamedElements.Add(dataObject.Name, dataObject.Clone());
                }
                foreach (var modPort in instancedInterface.NamedElements.Values.OfType<ModPort>())
                {
                    interfaceInstance.NamedElements.Add(modPort.Name, ModportInstance.Create(modPort.Name, instancedInterface, modPort));
                }
            }
        }

        public BuildingBlock? GetInstancedBuildingBlock()
        {
            BuildingBlock? instancedModule;
            {
                BuildingBlock? buildingBlock = InstancedNameSpace.BuildingBlock.SearchBuildingBlockUpward(SourceName);
                if (buildingBlock != null)
                {
                    instancedModule = buildingBlock;
                }
                else
                {
                    instancedModule = ProjectProperty.DefinitionNameSpace.Get(SourceName);
                }
            }

            if (ParameterOverrides.Count != 0)
            {
                instancedModule = ProjectProperty.GetInstancedBuildingBlock(this);
            }

            return instancedModule;
        }


        public string CreateString()
        {
            return CreateString("\t");

        }
        public string CreateString(string indent)
        {
            return CreateString(indent, "\t", "\n");
        }

        /// <summary>
        /// Builds the interface instance with the caller's indent unit and line
        /// ending.
        /// </summary>
        /// <remarks>
        /// This method used to write <c>"\r\n"</c> on every line. The hosts apply
        /// the returned text verbatim, so formatting an interface instance in an
        /// LF document mixed endings into the user's file - the same defect that
        /// was fixed on <c>ModuleInstantiation</c> and missed here.
        /// </remarks>
        public string CreateString(string indent, string indentUnit, string newLine)
        {
            Interface? instancedModule = ProjectProperty.DefinitionNameSpace.Get(SourceName) as Interface;
            if (instancedModule == null) return "";

            if (string.IsNullOrEmpty(indentUnit)) indentUnit = "\t";
            if (string.IsNullOrEmpty(newLine)) newLine = "\n";

            StringBuilder sb = new StringBuilder();
            bool first;

            // Contents of the parentheses sit one level deeper than the statement
            // (see ModuleInstantiation.CreateString for why).
            string memberIndent = indent + indentUnit;

            sb.Append(SourceName);
            sb.Append(" ");

            if (instancedModule.PortParameterNameList.Count != 0)
            {
                sb.Append("#(\n");

                first = true;
                foreach (var paramName in instancedModule.PortParameterNameList)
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
                    else
                    {
                        if (
                            instancedModule.NamedElements.ContainsKey(paramName) &&
                            instancedModule.NamedElements[paramName] is DataObjects.Constants.Constants &&
                            ((DataObjects.Constants.Constants)instancedModule.NamedElements[paramName]).Expression != null
                            )
                        {
                            sb.Append(((DataObjects.Constants.Constants)instancedModule.NamedElements[paramName]).Expression.CreateString());
                        }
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
            foreach (var port in instancedModule.Ports.Values)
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
            sb.Append(newLine).Append(indent).Append(");");

            // The caller's ending is applied once, at the end, so no branch can
            // emit its own (see ModuleInstantiation.CreateString).
            string text = sb.ToString();
            return newLine == "\n" ? text : text.Replace("\n", newLine);
        }

        public override DataObject Clone()
        {
            return Clone(Name);
        }
        public override DataObject Clone(string name)
        {
            return new InterfaceInstance()
            {
                BeginIndexReference = BeginIndexReference,
                DefinitionReference = DefinitionReference,
                Name = name,
                ParameterOverrides = ParameterOverrides,
                Project = Project,
                SourceName = SourceName,
                InstancedNameSpace = InstancedNameSpace,
                BlockBeginIndexReference = BlockBeginIndexReference
            };
        }

        /*
        module_instantiation            ::= module_identifier [ parameter_value_assignment ] module_instance { , module_instance } ;
        parameter_value_assignment      ::= # ( list_of_parameter_assignments )  
        list_of_parameter_assignments   ::= ordered_parameter_assignment { , ordered_parameter_assignment } | named_parameter_assignment { , named_parameter_assignment }  
        ordered_parameter_assignment    ::= expression  named_parameter_assignment ::= .parameter_identifier ( [ expression ] ) 
        module_instance                 ::= name_of_instance ( [ list_of_port_connections ] )
        name_of_instance                ::= module_instance_identifier [ range ]  
        list_of_port_connections        ::= ordered_port_connection { , ordered_port_connection }          | named_port_connection { , named_port_connection }  
        ordered_port_connection         ::= { attribute_instance } [ expression ]
        named_port_connection           ::= { attribute_instance } .port_identifier ( [ expression ] )  
         */
    }
}
