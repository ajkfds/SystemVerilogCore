//using Microsoft.CodeAnalysis.CSharp.Syntax;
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
    public class ModuleInstantiation : NamedItem, IBuildingBlockInstantiation, INamedElement,IDocumentRegeion
    {
        public NamedElements NamedElements { get; } = new NamedElements();


        public virtual VerilogColorType ColorType { get { return VerilogColorType.Identifier; } }
        //protected ModuleInstantiation() { }
        /*
        A.4.1.1 Module instantiation 

        module_instantiation ::= 
            module_identifier [ parameter_value_assignment ] hierarchical_instance { , hierarchical_instance } ;

        parameter_value_assignment ::= "#" "(" [ list_of_parameter_assignments ] ")"

        list_of_parameter_assignments ::=
              ordered_parameter_assignment { "," ordered_parameter_assignment }
            | named_parameter_assignment { , named_parameter_assignment }

        ordered_parameter_assignment ::= param_expression

        named_parameter_assignment ::= . parameter_identifier "(" [ param_expression ] ")"

        hierarchical_instance ::= name_of_instance "(" [ list_of_port_connections ] ")"

        name_of_instance ::= instance_identifier { unpacked_dimension } 

        list_of_port_connections ::= 
              ordered_port_connection { "," ordered_port_connection }
            | named_port_connection { "," named_port_connection }

        ordered_port_connection ::= { attribute_instance } [ expression ]

        named_port_connection ::= 
              { attribute_instance } "." port_identifier [ "(" [ expression ] ")" ] 
            | { attribute_instance } ".*"
        */
        public required string SourceName { get; init; }
        public required string SourceProjectName { get; init; }
        public string? ModuleNameComment { get; set; }
        public required Dictionary<string, Expressions.Expression> ParameterOverrides { get; init; }

        public List<string> InstancedNameSpaceNames { get; } = new List<string>();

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
        public void AppendLabel(IndexReference iref, SystemVerilogCore.Documents.VerilogLabel label)
        {
            PortReference? portRef = null;
            foreach (PortReference pRef in PortReferences)
            {
                if (iref.IsSmallerThan(pRef.BeginIndexReference)) continue;
                if (iref.IsGreaterThan(pRef.LastIndexReference)) continue;
                portRef = pRef;
                break;
            }
            if (portRef == null) return;

            string portName = portRef.Name;
            // Resolve in the project that defines the module (the "@project"
            // target when specified); the local project's DefinitionNameSpace
            // does not contain a cross-project module.
            SystemVerilogCore.Projects.IVerilogProject sourceProject = GetInstancedBuildingBlockProject();
            IVerilogParserSettings? sourceProjectProperty = sourceProject.Settings as IVerilogParserSettings;
            if (sourceProjectProperty == null) return;
            Module? originalModule = sourceProjectProperty.DefinitionNameSpace.Get(SourceName) as Module;
            if (originalModule == null) return;
            if (!originalModule.Ports.ContainsKey(portName)) return;
            Verilog.DataObjects.Port port = originalModule.Ports[portName];
            label.AppendLabel(port.GetLabel());
        }

        /// <summary>
        /// The project that defines the instantiated module: the
        /// <c>// @project &lt;name&gt;</c> target when one is given and loaded,
        /// otherwise this instance's own project.
        ///
        /// <para>
        /// Resolved through <see cref="SystemVerilogCore.Projects.IVerilogProjectResolver"/>
        /// instead of the editor's <c>Global.Projects</c> dictionary, so the
        /// language server (which maps projects to workspace folders) can
        /// resolve cross-project references too.
        /// </para>
        /// </summary>
        public SystemVerilogCore.Projects.IVerilogProject GetInstancedBuildingBlockProject()
        {
            SystemVerilogCore.Projects.IVerilogProject sourceProject = Project;
            SystemVerilogCore.Projects.IVerilogProject? resolved =
                Project.ResolveProject(SourceProjectName);
            if (resolved != null) sourceProject = resolved;
            return sourceProject;
        }
        public BuildingBlock? GetInstancedBuildingBlock()
        {
            IVerilogParserSettings projectProperty = ProjectProperty;
            SystemVerilogCore.Projects.IVerilogProject sourceProject = Project;
            SystemVerilogCore.Projects.IVerilogProject? resolved = Project.ResolveProject(SourceProjectName);
            if (resolved != null)
            {
                sourceProject = resolved;
                if (resolved.Settings is IVerilogParserSettings resolvedProperty) projectProperty = resolvedProperty;
            }

            SystemVerilogCore.Documents.IVerilogSourceFile? file =
                projectProperty.DefinitionNameSpace.GetFile(SourceName) as SystemVerilogCore.Documents.IVerilogSourceFile;
            if (file == null) return null;

            // The instance lookup used to require casting to the editor's
            // concrete VerilogFile. It is now part of the UI-free source file
            // contract, so any host implementation works.
            string instanceKey = Verilog.ParsedDocument.KeyGenerator(file, SourceName, ParameterOverrides);

            ParsedDocument? parsedDocument = file.GetInstancedParsedDocument(instanceKey) as ParsedDocument;
            if (parsedDocument == null) // don't have module parse result
            {
                parsedDocument = file.VerilogParsedResult as ParsedDocument;
            }
            if (parsedDocument == null) return null;
            if (parsedDocument.Root == null) return null;

            if(parsedDocument.Root.BuildingBlocks.TryGetValue(SourceName, out BuildingBlock? buildingBlock))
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

        // Instance array support
        public RangeExpression? InstanceRange { get; set; }

        public int InstanceCount
        {
            get
            {
                if (InstanceRange is AbsoluteRangeExpression are)
                {
                    int msb = are.MsbBitIndex ?? 0;
                    int lsb = are.LsbBitIndex ?? 0;
                    return Math.Abs(msb - lsb) + 1;
                }
                if (InstanceRange is RelativePlusRangeExpression rpre)
                {
                    return rpre.BitWidth;
                }
                if (InstanceRange is RelativeMinusRangeExpression rmre)
                {
                    return rmre.BitWidth;
                }
                return 1;
            }
        }


        public static async Task ParseAsync(WordScanner word, NameSpace nameSpace)
        {
            if(word.CompletionContext != null)
            {
                word.CompletionContext.AppendExpression();
            }

            // interface instantiation can be placed only in module
            BuildingBlock buildingBlock = nameSpace.BuildingBlock as BuildingBlock;
            if (buildingBlock == null) return;

            if (!General.IsSimpleIdentifier(word.Text)) return;
            if (General.ListOfKeywords.Contains(word.Text)) return;

            // Kept as the contract type: the "// @project <name>" branch below
            // swaps it for another project, and that lookup is host-neutral
            // (IVerilogProject.ResolveProject) rather than the editor's
            // Global.Projects dictionary.
            SystemVerilogCore.Projects.IVerilogProject sourceProject = word.Project;
            // ProjectProperty used to resolve the instantiated module.
            // It is swapped to the "@project" target project below, so that all
            // later lookups (parameter-overridden module / its source file) are
            // performed against the project that actually defines the module.
            IVerilogParserSettings sourceProjectProperty = word.ProjectProperty;

            var moduleIdentifier = word.CrateWordReference();
            string moduleName = word.Text;
            IndexReference beginIndexReference = word.CreateIndexReference();

            // instance対象となるmoduleを取得する
            Module? instancedModule = word.ProjectProperty.DefinitionNameSpace.Get(moduleName) as Module;
            // NOTE: the referenced definition name is registered to the parsed
            // document only AFTER the "// @project <name>" comment was scanned
            // (see below). A cross-project instance must be recorded with the
            // referenced project as its ONLY owner: the local project's
            // definition of the same name is a different building block, and
            // hierarchy analysis (SimulationSetup) collects every recorded
            // owner, so registering the local project as well made the wrong
            // file / dependencies show up in the simulation setup.

            // True when a valid "// @project <name>" comment selects the project
            // that owns the module. The module is then defined OUTSIDE this
            // project, so "not registered in the local DefinitionNameSpace yet"
            // is a transient state (the target project has not been parsed) and
            // must not be reported as an unfound module.
            bool crossProjectReference = false;

            string moduleComment = word.GetNextComment();
            {
                if (word.GetNextComment().Contains("@project")) // 他project moduleのinstance取得
                {
                    var comment = word.GetNextCommentScanner();
                    while (!comment.EOC)
                    {
                        if (comment.Text != "@project")
                        {
                            comment.MoveNext();
                            continue;
                        }
                        comment.Color(VerilogColorType.HighLightedComment);
                        comment.MoveNext();
                        comment.Color(VerilogColorType.HighLightedComment);
                        // Resolved through the project contract instead of the
                        // editor's Global.Projects, so the parser works in any
                        // host (the language server maps it to its workspace
                        // folders).
                        SystemVerilogCore.Projects.IVerilogProject? resolvedProject =
                            ((SystemVerilogCore.Projects.IVerilogProject)word.Project)
                                .ResolveProject(comment.Text);
                        if (resolvedProject == null) break;

                        sourceProject = resolvedProject;
                        // Resolve against the target project: the module (and the
                        // parameter-overridden instance below) lives in that project's
                        // DefinitionNameSpace. Keeping the local project property here
                        // made GetInstancedBuildingBlock / GetFile return null, which
                        // reported a bogus "not parsed yet." error even though the
                        // module was definable via "@project".
                        // The target project's settings, reached through the
                        // contract (the editor's ProjectProperty and the
                        // server's per-workspace settings both surface here).
                        IVerilogParserSettings? targetProjectProperty =
                            resolvedProject.Settings as IVerilogParserSettings;
                        if (targetProjectProperty == null) break;
                        sourceProjectProperty = targetProjectProperty;
                        instancedModule = sourceProjectProperty.DefinitionNameSpace.Get(moduleName) as Module;

                        crossProjectReference = true;

                        // A reparse is only required when the target module is not
                        // resolvable yet (its project has not been parsed). When it
                        // resolved right away, requesting a reparse on every pass made
                        // each edit re-run the whole instance hierarchy.
                        if (instancedModule == null) word.RootParsedDocument.ReparseRequested = true;
                        break;
                    }
                }
            }

            if (instancedModule == null)
            {
                if (sourceProjectProperty.ExtenralModuleLibraryPath.ContainsKey(moduleName))
                {
                    word.AddHint("external library");
                    if (!word.RootParsedDocument.ExternalRefrenceModules.Contains(moduleName)) word.RootParsedDocument.ExternalRefrenceModules.Add(moduleName);
                }
                else if (crossProjectReference)
                {
                    // "// @project <name>" was accepted but the module is not
                    // resolvable yet (the target project has not been parsed).
                    // This is a transient state resolved by the hierarchy
                    // reparse, so do not report it as an unfound module.
                    if (!word.Prototype && !word.IsPartialParse && word.Active)
                    {
                        word.RootParsedDocument.ReparseRequested = true;
                    }
                }
                else
                {
                    word.AddError("unfound module");
                    // Record the unfound reference only on a real (non-prototype),
                    // non-partial, active parse pass. During the prototype pass the
                    // sibling (forward-referenced) module definitions are not yet
                    // registered, so every such module would be wrongly recorded as
                    // unfound. In a non-generated generate branch (e.g. a
                    // parameter-driven "generate if" that disables the instance) the
                    // instantiated module is not required at all. In both cases the
                    // stale entry stayed in ParsedDocument.UnfoundModules (the Add is
                    // de-duplicated but never cleared on a later real pass) and
                    // SimulationSetup.searchHier reported the disabled module as a
                    // missing module file.
                    if (!word.Prototype && !word.IsPartialParse && word.Active)
                    {
                        word.RootParsedDocument.ReparseRequested = true;
                        if (!word.RootParsedDocument.UnfoundModules.Contains(moduleName))
                        {
                            word.RootParsedDocument.UnfoundModules.Add(moduleName);
                            // Reported through the project's log sink; the
                            // editor shows it in its log view, a headless host
                            // simply drops it.
                            ((SystemVerilogCore.Projects.IVerilogProject)word.Project)
                                .Log?.WriteWarning(
                                    "## unfound " + moduleName + " at " + buildingBlock.Name);
                        }
                    }
                }
            }

            word.MoveNext();
            IndexReference blockBeginIndexReference = word.CreateIndexReference();


            string next = word.NextText;
            // module_instantiation ::= module_identifier [ parameter_value_assignment ] hierarchical_instance ...
            // After the module identifier, the next token must be either
            //   - "#"  (parameter_value_assignment), or
            //   - an instance name (identifier) followed by "(" / "[" / ";".
            // Any other token is illegal. Previously the check required that the *current*
            // token be an identifier (`General.IsIdentifier(word.Text)`), so when the token
            // after the module name was not an identifier at all (e.g. the "." of a stray
            // "AAAAAA.BBBB" left in the module body) the condition evaluated to false and the
            // stray tokens were silently swallowed by the SkipToKeyword(";") inside the loop
            // below, hiding the error. Require the token to actually start an instance here.
            bool validInstanceStart = General.IsIdentifier(word.Text) &&
                (next == "(" || next == "[" || next == ";");
            if (word.Text != "#" && !validInstanceStart)
            {
                moduleIdentifier.AddError("illegal module item");
                word.SkipToKeyword(";");
                if (word.Text == ";") word.MoveNext();
                return;
            }
            moduleIdentifier.Color(VerilogColorType.Keyword);
            //            word.MoveNext();

            Dictionary<string, Expressions.Expression> parameterOverrides = new Dictionary<string, Expressions.Expression>();

            if (word.Text == "#") // parameter
            {
                ParameterValueAssignment.ParseCreate(word, nameSpace, parameterOverrides, instancedModule);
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

                ModuleInstantiation moduleInstantiation = new ModuleInstantiation()
                {
                    BeginIndexReference = beginIndexReference,
                    DefinitionReference = word.CrateWordReference(),
                    Name = word.Text,
                    Project = word.RootParsedDocument.Project,
                    SourceName = moduleName,
                    ParameterOverrides = parameterOverrides,
                    SourceProjectName = sourceProject.Name,
                    ModuleNameComment = moduleComment
                };
                moduleInstantiation.BlockBeginIndexReference = blockBeginIndexReference;

                // swap to parameter overrided module
                // Note: keep the loop variable intact. Reassigning instancedModule
                // here would make a failed lookup of the first instance prevent the
                // resolution of the remaining instances in the same statement
                // (inst0(...), inst1(...)).
                Module? effectiveModule = instancedModule;
                if (effectiveModule != null)
                {
                    if (parameterOverrides.Count != 0)
                    {
                        // use the project that defines the instantiated module (the
                        // "@project" target when specified), otherwise its
                        // parameter-overridden parsed document cannot be found.
                        effectiveModule = sourceProjectProperty.GetInstancedBuildingBlock(moduleInstantiation) as Module;
                    }

                    // The name space returns the UI-free source-file contract, so
                    // no editor file type is needed here (only its presence is
                    // checked, and the instance is built from the instantiation).
                    SystemVerilogCore.Documents.IVerilogSourceFile? baseFile =
                        sourceProjectProperty.DefinitionNameSpace.GetFile(moduleName) as SystemVerilogCore.Documents.IVerilogSourceFile;

                    // Parse the parameter-overridden instance right away when its
                    // parsed document is not available yet.
                    //
                    // GetInstancedBuildingBlock only LOOKS UP an already parsed
                    // instance (keyed by module + parameter overrides); it never
                    // parses. Previously this instant parse ran only for
                    // ParseModeEnum.EditParse, so in every other mode (in
                    // particular the LSP's BackgroundParse) eftectiveModule stayed
                    // null: the port list of the instantiated module was unknown,
                    // so port connection checks (bit width / data type mismatch)
                    // were skipped entirely and the parameters resolved through the
                    // un-overridden declaration instead of the override. The
                    // instantiated module is still parsed with its overrides, so
                    // "moduleSample" is resolved through the document parsed with
                    // #(.P_WIDTH(5)) rather than its plain declaration.
                    //
                    // Kept out of the prototype pass / partial (autocomplete) parse
                    // and of non-generated generate branches: those must not create
                    // instances (they would be registered and cost a full parse for
                    // a branch that is not elaborated).
                    if (effectiveModule == null && baseFile != null
                        && !word.Prototype && !word.IsPartialParse && word.Active
                        && word.CompletionContext == null)
                    {
                        // The instance is a host item (the editor's
                        // VerilogModuleInstance), so the host builds it. Asking
                        // through the settings contract is what lets this parse
                        // site stop naming the editor assembly; a host without an
                        // item tree returns null and nothing is recorded.
                        SystemVerilogCore.Projects.IVerilogInstanceSource? instance =
                            sourceProjectProperty.CreateInstanceItem(moduleInstantiation);
                        var baseParser = instance?.CreateVerilogDocumentParser(
                            SystemVerilogCore.Parsing.VerilogParseMode.SingleHierParse,
                            word.CancellationToken);
                        if (instance != null && baseParser != null)
                        {
                            await baseParser.ParseAsync();
                            if (baseParser.ParsedDocument != null)
                            {
                                // Record the on-demand parsed instance in the
                                // project's item tree so the editor shows it.
                                // Through the contract: the parser does not name
                                // the editor's ItemList.
                                word.RootParsedDocument.File?.ChildItems?.AddOrUpdate(instance.Name, instance);
                                await instance.AcceptVerilogParsedDocumentAsync(baseParser);
                            }
                        }
                        else
                        {
                            // No item to build (a host without an item tree), but
                            // the instance STILL has to be parsed: the lookup below
                            // only reads an already-parsed result, so skipping the
                            // parse leaves effectiveModule null and the port list /
                            // generate branches of this instance resolve through the
                            // declared defaults instead of the overrides.
                            //
                            // Parsing and "showing the node" are separate concerns:
                            // the parse is the parser's own job (it drives the same
                            // engine the hosts use), while recording an item-tree
                            // node is the host's. Only the recording is optional.
                            // The parse is recorded on the file the CALLER parses
                            // with (word.RootParsedDocument.File), not on baseFile:
                            // baseFile is only the declaration lookup result, and a
                            // host that registered itself there is not the same
                            // object the reader queries. Using the caller's own file
                            // keeps the instance cache entry where every reader -
                            // GetInstancedBuildingBlock below, the hierarchy, the
                            // click path - looks it up.
                            // Recorded on the DECLARING file (baseFile) because
                            // that is the file whose instance cache every reader
                            // queries (GetInstancedBuildingBlock resolves the name
                            // to baseFile and asks it for the key). The text is the
                            // declaring file's own, which is what an instance parse
                            // of that module means.
                            // The TEXT must come from the host's own buffer for the
                            // declaring file: a host that never opened it has no
                            // buffer on the plugin file, and an empty text would
                            // parse nothing (the include inside the module body then
                            // stayed unresolved). Ask the host for the file it knows
                            // and fall back to baseFile's buffer when it has one.
                            string instanceText =
                                (word.RootParsedDocument.Project?.Items
                                    ?.FindByRelativePath(baseFile.FileRelativePath)
                                    as SystemVerilogCore.Documents.IVerilogSourceFile)
                                ?.VerilogTextDocument?.CreateString()
                                ?? baseFile.VerilogTextDocument?.CreateString()
                                ?? string.Empty;
                            SystemVerilogCore.Verilog.ParsedDocument? instanceParsed =
                                await SystemVerilogCore.Parsing.ParseEngine.ParseInstanceAsync(
                                    instanceText,
                                    baseFile,
                                    moduleInstantiation.SourceName,
                                    moduleInstantiation.ParameterOverrides,
                                    word.CancellationToken);
                            // The item-tree registration the editor does above is a
                            // host concern; this host records nothing there. But the
                            // readers that walk the tree by NAME (the simulation
                            // setup's instance lookup, the include resolution inside
                            // the instance body) still need to find this instance, so
                            // ask the host to expose it through the same contract.
                            // Record the instance in the project's item tree.
                            //
                            // The tree is UI-free now, so the PARSER can do this
                            // itself: no host hook, no editor item type. The node
                            // carries the instantiation (hence the overrides) and
                            // the parse result, which is what the readers - the
                            // hierarchy, the click path, the simulation setup -
                            // look up by name. Hosts only learn that the tree
                            // changed and rebuild their own nodes.
                            if (instanceParsed != null)
                            {
                                SystemVerilogCore.Data.VerilogInstanceItem instanceNode = new()
                                {
                                    ID = moduleInstantiation.Name,
                                    Name = moduleInstantiation.Name,
                                    RelativePath = baseFile.FileRelativePath,
                                    InstantiatingItem = moduleInstantiation,
                                    InstancedBuildingBlockName = moduleInstantiation.SourceName,
                                    InstancedBuildingBlock = instanceParsed.Root?.BuildingBlocks
                                        .TryGetValue(moduleInstantiation.SourceName, out BuildingBlock? block) == true
                                        ? block
                                        : null,
                                    ParsedResult = instanceParsed,
                                };

                                // Placed under the file that DECLARES the module
                                // (its instances live there), then announced so
                                // each host rebuilds its own view.
                                word.RootParsedDocument.File?.ChildItems
                                    ?.AddOrUpdate(moduleInstantiation.Name, instanceNode);
                                (word.RootParsedDocument.File
                                    as SystemVerilogCore.Documents.IVerilogPresentationNotifier)
                                    ?.NotifyPresentationChanged();
                            }
                        }

                        effectiveModule = sourceProjectProperty.GetInstancedBuildingBlock(moduleInstantiation) as Module;
                    }


                    if (effectiveModule == null)
                    {
                        // The parameter-overridden parse result is not available yet
                        // (base parse of the instantiated module has not run). This is
                        // a transient state resolved by the hierarchy reparse, so only
                        // trigger a reparse instead of surfacing an error to the user.
                        // Also skip it during the prototype pass / partial (autocomplete)
                        // parse and for non-generated generate branches, where the error
                        // would be meaningless.
                        if (!word.Prototype && !word.IsPartialParse && word.Active)
                        {
                            word.RootParsedDocument.ReparseRequested = true;
                        }
                    }
                }


                // register instance to namespace
                if(word.CompletionContext != null)
                {
                    // do not update module instantiation to namespace @ code completion partial parse
                }
                else
                {
                    if (word.Prototype)
                    {
                        moduleInstantiation.Prototype = true;

                        if (moduleInstantiation.Name == null)
                        {
                            // 
                        }
                        else if (nameSpace.NamedElements.ContainsIBuldingBlockInstantiation(moduleInstantiation.Name))
                        {   // duplicated
                            word.AddPrototypeError("instance name duplicated");
                        }
                        else
                        {
                            nameSpace.NamedElements.Add(moduleInstantiation.Name, moduleInstantiation);
                        }
                    }
                    else
                    {
                        if (moduleInstantiation.Name == null)
                        {
                            // 
                        }
                        else if (nameSpace.NamedElements.ContainsIBuldingBlockInstantiation(moduleInstantiation.Name))
                        {   // duplicated
                            nameSpace.NamedElements.Replace(moduleInstantiation.Name, moduleInstantiation);
                            SetInstancedNamespaceNames(moduleInstantiation, nameSpace);
                        }
                        else
                        {
                            nameSpace.NamedElements.Add(moduleInstantiation.Name, moduleInstantiation);
                        }
                    }
                }

                word.MoveNext();

                // Check for instance array range [left:right] after instance name
                if (word.Text == "[")
                {
                    moduleInstantiation.InstanceRange = RangeExpression.ParseCreate(word, nameSpace);
                }


                if (word.Text != "(")
                {
                    word.AddError("( expected");
                    word.SkipToKeyword(";");
                    if (word.Text == ";") word.MoveNext();
                    return;
                }
                word.MoveNext();

                parseListOfPortConnections(word, nameSpace, effectiveModule, moduleInstantiation, moduleIdentifier);

                if (word.Text != ")")
                {
                    word.AddError(") expected");
                    return;
                }
                word.MoveNext();
                moduleInstantiation.LastIndexReference = word.CreateIndexReference();
                if (!word.Prototype && word.CompletionContext == null) nameSpace.DocumentRegions.Add(moduleInstantiation);

                if (!word.Prototype && word.Active && moduleInstantiation.BlockBeginIndexReference != null)
                {
                    word.AppendBlock(moduleInstantiation.BlockBeginIndexReference, moduleInstantiation.LastIndexReference);
                }
                SyncCheck(word, nameSpace, moduleInstantiation, sourceProjectProperty);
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

        private static void SetInstancedNamespaceNames(ModuleInstantiation moduleInstantiation,NameSpace nameSpace)
        {
            if (nameSpace is BuildingBlock) return;
            moduleInstantiation.InstancedNameSpaceNames.Insert(0, nameSpace.Name);
            SetInstancedNamespaceNames(moduleInstantiation, nameSpace.Parent);
        }



        private static void SyncCheck(WordScanner word, NameSpace nameSpace, ModuleInstantiation moduleInstantiation, IVerilogParserSettings sourceProjectProperty)
        {
            if (word.Prototype) return;

            // Resolve the instantiated module in the project that defines it
            // (the "@project" target when specified). Using the local project
            // property silently skipped the sync check for cross-project instances.
            Module? instancedModule = sourceProjectProperty.GetInstancedBuildingBlock(moduleInstantiation) as Module;
            if (instancedModule == null) return;

            foreach (var kvp in moduleInstantiation.PortConnection)
            {
                Expressions.Expression expression = kvp.Value;
                string portName = kvp.Key;

                if (!instancedModule.Ports.TryGetValue(portName, out Port? targetPort)) continue;
                if (targetPort.DataObject == null) continue;

                foreach (string syncTargetPortName in targetPort.DataObject.SyncContext.Data)
                {
                    if (!moduleInstantiation.PortConnection.TryGetValue(syncTargetPortName, out Expressions.Expression? syncExpression)) continue;
                    if (syncExpression is not DataObjectReference) continue;
                    string clockDomain = syncExpression.CreateString().Trim();

                    //                    if(targetPort.Direction == Port.DirectionEnum.Output || targetPort.Direction== Port.DirectionEnum.Inout)
                    {
                        kvp.Value.SyncContext.AddClockDomain(clockDomain, kvp.Value.Reference,nameSpace.BuildingBlock.SameSync);
                    }
                }
            }


        }

        private static void parseListOfPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Module? instancedModule,
            ModuleInstantiation moduleInstantiation,
            WordReference moduleIdentifier
            )
        {
            /*
            list_of_port_connections ::= 
                  ordered_port_connection { "," ordered_port_connection }
                | named_port_connection { "," named_port_connection }
             */

            if (word.Text ==".")// GetCharAt(0) == '.')
            { // named port assignment
                parseNamedPortConnections(word, nameSpace, instancedModule, moduleInstantiation, moduleIdentifier);
            }
            else
            { // ordered port connection
                parseOrderedPortConnections(word, nameSpace, instancedModule, moduleInstantiation, moduleIdentifier);
            }
        }

        private static void parseOrderedPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Module? instancedModule,
            ModuleInstantiation moduleInstantiation,
            WordReference moduleIdentifier
            )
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
                    Port? port = null;
                    if (instancedModule != null && i < instancedModule.PortsList.Count)
                    {
                        port = instancedModule.PortsList[i];
                    }
                    if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                    return;
                }
                // Check for wildcard port connection .*
                if (word.Text == ".*")
                {
                    // Wildcard connection - all remaining ports are implicitly connected
                    word.Color(VerilogColorType.Identifier);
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

                string pinName = "";
                if (instancedModule != null && i < instancedModule.PortsList.Count)
                {
                    pinName = instancedModule.PortsList[i].Name;
                    Expressions.Expression? expression = Expressions.Expression.ParseCreateAcceptImplicitNet(word, nameSpace, false);
                    if (expression != null)
                    {
                        // Same path as a named connection: connectPort records
                        // the connection, marks the direction (output ports are
                        // driven, inputs are used) and runs the port checks
                        // (bit width / data type). Ordered connections used to
                        // skip all of this, so a width mismatch on `inst(sig)`
                        // was never reported (only `.port(sig)` was checked).
                        connectPort(word, moduleInstantiation, instancedModule, pinName, expression);
                    }
                }
               else
               {
                   if (instancedModule != null) word.AddError("illegal port connection");
                   Expressions.Expression? expression = Expressions.Expression.ParseCreateAcceptImplicitNet(word, nameSpace, false);
               }
                // (EOF just after an expression, e.g. "inst0(clk"): hint for the current port
                if (word.CompletionContext != null && word.Eof)
                {
                    if (instancedModule != null && i < instancedModule.PortsList.Count)
                    {
                        Port port = instancedModule.PortsList[i];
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
                // advance to the next ordered port: without this every
                // connection was checked against PortsList[0], so the width
                // check compared the wrong port (and the hint always named the
                // first port).
                i++;
            }
        }

        private static void parseNamedPortConnections(
            WordScanner word,
            NameSpace nameSpace,
            Module? instancedModule,
            ModuleInstantiation moduleInstantiation,
            WordReference moduleIdentifier
            )
        {
            /*
            named_port_connection ::= 
                  { attribute_instance } "." port_identifier [ "(" [ expression ] ")" ] 
                | { attribute_instance } ".*"
             
             */

            bool wildcardConnection = false;

            if (word.Eof) return;

            List<string> notWrittenPortName;
            if (instancedModule == null)
            {
                notWrittenPortName = new List<string>();
            }
            else
            {
                notWrittenPortName = instancedModule.Ports.Keys.ToList();
            }

            WordReference? wildcardRef = null;
            while (!word.Eof && word.Text == ".")
            {
                word.MoveNext();    // .
                if (word.Text == "*") // 23.3.2.4 Connecting module instances using wildcard named port connections ( .*)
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

                string pinName = word.Text;
                IndexReference startRef = word.CreateIndexReference();
                if (notWrittenPortName.Contains(pinName)) notWrittenPortName.Remove(pinName);
                WordReference pinReference = word.GetReference();
                word.Color(VerilogColorType.Identifier);

                if (word.Prototype)
                {
                    if (moduleInstantiation.PortConnection.ContainsKey(pinName))
                    {
                        word.AddPrototypeError("duplicated");
                    }
                    word.MoveNext();
                }
                else
                {
                    if (instancedModule != null)
                    {
                        if (instancedModule.Ports.ContainsKey(pinName))
                        {

                        }
                        else
                        {
                            word.AddError("illegal port name");
                        }
                    }
                    word.MoveNext();

                    PortReference pRef = new PortReference(pinName, startRef, word.CreateIndexReference());
                    moduleInstantiation.PortReferences.Add(pRef);
                }

                if (word.Text == "(")
                {
                    parseNamedPortConnection(word, nameSpace, instancedModule, moduleInstantiation, pinName, moduleIdentifier);
                }
                else
                {
                    // 23.3.2.3 Connecting module instance using implicit named port connections
                    parseImplicitPortConnection(word, nameSpace, instancedModule, moduleInstantiation, pinName, pinReference, moduleIdentifier);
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

            if (notWrittenPortName.Count != 0)
            {
                if (wildcardConnection)
                {
                    parseWidCardPortConnection(word, nameSpace, instancedModule, moduleInstantiation, moduleIdentifier, notWrittenPortName, wildcardRef);
                }
                else
                {
                    if (!word.Prototype) moduleIdentifier.AddWarning("missing port " + notWrittenPortName[0]);
                }
            }

        }

        private static void parseWidCardPortConnection(
            WordScanner word,
            NameSpace nameSpace,
            Module? instancedModule,
            ModuleInstantiation moduleInstantiation,
            WordReference moduleIdentifier,
            List<string> notWrittenPortName,
            WordReference? wildcardRef
            )
        {
            if (instancedModule == null) return;
            if (wildcardRef == null) throw new Exception();
            if (word.CompletionContext != null) return; // do not update references @ code completion partial parse

            foreach (string pinName in notWrittenPortName)
            {
                DataObject? targetObject = nameSpace.NamedElements.GetDataObject(pinName);
                if (targetObject == null)
                {
                    if (!word.Prototype) wildcardRef.ApplyRule(word.RuleSet.NotAllPortConnectedWithWildcardNamedPortConnections, "\nport :" + pinName);
                    continue;
                }
                Port port = instancedModule.Ports[pinName];

                Expressions.Expression? expression;

                expression = Expressions.DataObjectReference.Create(targetObject, nameSpace);
                if (port.Direction == Port.DirectionEnum.Output)
                {
                    targetObject.AssignedReferences.Add(wildcardRef);
                }
                else
                {
                    targetObject.UsedReferences.Add(wildcardRef);
                }

                if (targetObject.CommentAnnotation_Discarded)
                {
                    if (!word.Prototype) word.AddError("Disarded.");
                }

                connectPort(word, moduleInstantiation, instancedModule, pinName, expression);
            }
        }


        //23.3.2.2 Connecting module instance ports by name
        private static void parseNamedPortConnection(
        WordScanner word,
        NameSpace nameSpace,
        Module? instancedModule,
        ModuleInstantiation moduleInstantiation,
        string pinName,
        WordReference moduleIdentifier
        )
        {
            if (word.Text != "(") throw new Exception();
            var startRef = word.GetReference();
            word.MoveNext();

            bool outPort = false;
            if (instancedModule != null && instancedModule.Ports.ContainsKey(pinName))
            {
                if (instancedModule.Ports[pinName].Direction == DataObjects.Port.DirectionEnum.Output
                    || instancedModule.Ports[pinName].Direction == DataObjects.Port.DirectionEnum.Inout)
                {
                    outPort = true;
                }
            }

            if (word.CompletionContext != null && word.Eof && instancedModule!=null && instancedModule.Ports.ContainsKey(pinName))
            {
                Port? port = instancedModule?.Ports[pinName];
                if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                return;
            }


            if (word.Text == ")")
            {
                if (!outPort & !word.Prototype)
                {
                    WordReference.CreateReferenceRange(startRef, word.GetReference()).AddWarning("floating input");
                    //word.AddWarning("floating input");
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

            if (word.CompletionContext != null && word.Eof && instancedModule != null && instancedModule.Ports.ContainsKey(pinName))
            {
                Port? port = instancedModule?.Ports[pinName];
                if (port != null) word.CompletionContext.CarletPopupItems.Add(port.GetLabel());
                return;
            }

            if (expression != null)
            {
                connectPort(word, moduleInstantiation, instancedModule, pinName, expression);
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
                while (!word.Eof)
                {
                    if (new List<string> { "endmodule", "endtask", "end", "endinterface", "endfunction" }.Contains(word.Text)) return;
                    if (word.Text == ")")
                    {
                        word.MoveNext();
                        return;
                    }
                    word.MoveNext();
                }
            }

        }

        // 23.3.2.3 Connecting module instance using implicit named port connections
        private static void parseImplicitPortConnection(
            WordScanner word,
            NameSpace nameSpace,
            Module? instancedModule,
            ModuleInstantiation moduleInstantiation,
            string pinName,
            WordReference pinReference,
            WordReference moduleIdentifier)
        {
            if (instancedModule == null) return;
            if (word.CompletionContext != null) return; // do not update references @ code completion partial parse
            DataObject? targetObject = nameSpace.NamedElements.GetDataObject(pinName);

            if (targetObject == null)
            {
                word.AddError("illegal port connection");
                return;
            }
            if (!instancedModule.Ports.ContainsKey(pinName))
            {
                word.AddError("illegal port connection : " + pinName);
                return;
            }
            Port port = instancedModule.Ports[pinName];

            Expressions.Expression? expression;

            expression = Expressions.DataObjectReference.Create(targetObject, nameSpace);
            if (port.Direction == Port.DirectionEnum.Output)
            {
                targetObject.AssignedReferences.Add(pinReference);
            }
            else
            {
                targetObject.UsedReferences.Add(pinReference);
            }

            if (targetObject.CommentAnnotation_Discarded)
            {
                word.AddError("Disarded.");
            }

            connectPort(word, moduleInstantiation, instancedModule, pinName, expression);
        }
        private static void connectPort(
            WordScanner word,
            ModuleInstantiation moduleInstantiation,
            Module? instancedModule,
            string pinName,
            Expressions.Expression expression
        )
        {
            bool outPort = false;
            if (instancedModule != null && instancedModule.Ports.ContainsKey(pinName))
            {
                if (instancedModule.Ports[pinName].Direction == DataObjects.Port.DirectionEnum.Output
                    || instancedModule.Ports[pinName].Direction == DataObjects.Port.DirectionEnum.Inout)
                {
                    outPort = true;
                }
            }

            if (outPort)
            {
                if (word.Prototype)
                {
                    if (expression != null && !moduleInstantiation.PortConnection.ContainsKey(pinName))
                    {
                        moduleInstantiation.PortConnection.Add(pinName, expression);
                    }
                }
                else
                {
                    if (expression != null && !moduleInstantiation.PortConnection.ContainsKey(pinName))
                    {
                        moduleInstantiation.PortConnection[pinName] = expression;
                    }
                    if (expression != null) expression.AssertAssigned();
                    // An output port drives the connected signal exactly like a
                    // continuous assignment, so connecting two instances'
                    // output ports to the same net (or an output port plus an
                    // assign / procedural assignment on the same net) is a
                    // multiple drive (IEEE 1800-2017 6.5 / 23.3.3). Without
                    // this the parser only filled AssignedMap (undriven
                    // detection) and never reported the conflict.
                    if (expression != null && !word.Prototype && word.CompletionContext == null)
                    {
                        ContinuousAssign.checkContinuousAssignmentConflict(
                            word, expression,
                            "'" + (ContinuousAssign.getAssignedDataObject(expression)?.Name ?? "?") +
                            "' is driven by multiple module instance output ports");
                    }
                    checkPortConnection(word.ProjectProperty, instancedModule, moduleInstantiation, expression, pinName, true);
                }

            }
            else
            {
                if (word.Prototype)
                {
                    if (expression != null && !moduleInstantiation.PortConnection.ContainsKey(pinName))
                    {
                        moduleInstantiation.PortConnection.Add(pinName, expression);
                    }
                }
                else
                {
                    if (expression != null && !moduleInstantiation.PortConnection.ContainsKey(pinName))
                    {
                        moduleInstantiation.PortConnection[pinName] = expression;
                    }
                    checkPortConnection(word.ProjectProperty, instancedModule, moduleInstantiation, expression, pinName, false);
                }

            }
        }



        private static void checkPortConnection(IVerilogParserSettings projectProperty, Module? instancedModule, ModuleInstantiation moduleInstantiation, Expressions.Expression? expression, string pinName, bool output)
        {
            if (instancedModule == null) return;
            if (expression == null) return;
            if (!instancedModule.Ports.ContainsKey(pinName)) return;
            Port? port = instancedModule.Ports[pinName];
            if (port == null) throw new Exception();

            DataObject? portDataObject = instancedModule.Ports[pinName].DataObject;

            if (portDataObject is ModportInstance)
            {
                // connect to modport
                ModportInstance? modportInstantiation = instancedModule.Ports[pinName].DataObject as ModportInstance;
                if (modportInstantiation == null) throw new Exception();
                string interfaceName = modportInstantiation.InterfaceName;
                // Resolve the interface through the UI-free settings view: the
                // instantiated module may live in another project.
                IVerilogParserSettings? instancedSettings = instancedModule.Project.Settings as IVerilogParserSettings;
                Interface? interface_ = instancedSettings?.DefinitionNameSpace.Get(interfaceName) as Interface;
                if (interface_ == null)
                {
                    expression.Reference.AddError("illegal interface");
                }
                else
                {
                    checkModPortConnection(projectProperty, expression, modportInstantiation, interface_, pinName, output);
                }
            }
            else if ((((portDataObject is InterfaceInstance))))
            {
                InterfaceInstance? portInterfaceInstantiation = (((instancedModule.Ports[pinName].DataObject as InterfaceInstance)));
                if (portInterfaceInstantiation == null) throw new Exception();
                IVerilogParserSettings? instancedSettings2 = instancedModule.Project.Settings as IVerilogParserSettings;
                Interface? interface_ = instancedSettings2?.DefinitionNameSpace.Get(portInterfaceInstantiation.SourceName) as Interface;
                if (interface_ == null)
                {
                    expression.Reference.AddError("illegal interface");
                }
                else
                {
                    checkInterfacePortConnection(projectProperty, expression, portInterfaceInstantiation, interface_, pinName, output);
                }
            }
            else if (portDataObject is Variable)
            {
                Variable? variable = portDataObject as Variable;
                if (variable == null) throw new Exception();

                checkVariablePortConnection(projectProperty, expression, port, variable, pinName, output, moduleInstantiation);
            }
            else if (portDataObject is DataObjects.Nets.Net)
            {
                DataObjects.Nets.Net? net = portDataObject as DataObjects.Nets.Net;
                if (net == null) throw new Exception();

                checkNetPortConnection(projectProperty, expression, port, net, pinName, output, moduleInstantiation);
            }

        }
        private static void checkNetPortConnection(
            IVerilogParserSettings projectProperty,
            Expressions.Expression expression,
            Port port,
            DataObjects.Nets.Net net,
            string pinName,
            bool output,
            ModuleInstantiation moduleInstantiation
            )
        {
            // Check for instance array
            int instanceCount = moduleInstantiation.InstanceCount;
            
            if (instanceCount > 1 && expression.BitWidth != null && expression.Reference != null)
            {
                // Instance array case
                int portBitWidth = port.BitWidth;
                int expectedTotalBits = instanceCount * portBitWidth;
                
                if (expression.BitWidth == expectedTotalBits)
                {
                    // Broadcast: all instances connected to same signal
                    // This is valid, no warning
                }
                else if (expression.BitWidth == portBitWidth)
                {
                    // Single port connected to array instance - this is also valid (broadcast)
                    // No warning needed
                }
                else if (expression.BitWidth < expectedTotalBits)
                {
                    // Error: insufficient bits for all instances
                    expression.Reference.AddError("insufficient bits for instance array: need " + expectedTotalBits + " bits for " + instanceCount + " instances, got " + expression.BitWidth);
                }
                else // expression.BitWidth > expectedTotalBits
                {
                    // Warning: excess bits for instance array
                    expression.Reference.AddWarning("excess bits for instance array: " + expression.BitWidth + " bits for " + instanceCount + " instances (expected " + expectedTotalBits + ")");
                }
            }
            else if (expression.BitWidth != port.BitWidth && expression.BitWidth != null && expression.Reference != null)
            {
                // Single instance case
                expression.Reference.AddWarning("bit width mismatch " + port.BitWidth + " <- " + expression.BitWidth);
            }

            checkDataTypeCompatibility(expression, net.DataType, pinName);
        }
        private static void checkVariablePortConnection(
            IVerilogParserSettings projectProperty,
            Expressions.Expression expression,
            Port port,
            Variable variable,
            string pinName,
            bool output,
            ModuleInstantiation moduleInstantiation
            )
        {
            // Check for instance array
            int instanceCount = moduleInstantiation.InstanceCount;

            if (instanceCount > 1 && expression.BitWidth != null && expression.Reference != null)
            {
                // Instance array case
                int portBitWidth = port.BitWidth;
                int expectedTotalBits = instanceCount * portBitWidth;

                if (expression.BitWidth == expectedTotalBits)
                {
                    // Broadcast: all instances connected to same signal
                    // This is valid, no warning
                }
                else if (expression.BitWidth == portBitWidth)
                {
                    // Single port connected to array instance - this is also valid (broadcast)
                    // No warning needed
                }
                else if (expression.BitWidth < expectedTotalBits)
                {
                    // Error: insufficient bits for all instances
                    expression.Reference.AddError("insufficient bits for instance array: need " + expectedTotalBits + " bits for " + instanceCount + " instances, got " + expression.BitWidth);
                }
                else // expression.BitWidth > expectedTotalBits
                {
                    // Warning: excess bits for instance array
                    expression.Reference.AddWarning("excess bits for instance array: " + expression.BitWidth + " bits for " + instanceCount + " instances (expected " + expectedTotalBits + ")");
                }
            }
            else if (port.BitWidth != expression.BitWidth && expression.Reference != null)
            {
                // Single instance case
                expression.Reference.AddWarning("bit width mismatch " + port.BitWidth + " <- " + expression.BitWidth);
            }

            checkDataTypeCompatibility(expression, variable.DataType, pinName);
        }
        private static void checkInterfacePortConnection(
            IVerilogParserSettings projectProperty,
            Expressions.Expression expression,
            InterfaceInstance portInterfaceInstantiation,
            Interface interface_,
            string pinName,
            bool output
            )
        {
            Expressions.DataObjectReference? variableReference = expression as Expressions.DataObjectReference;
            if (variableReference == null)
            {
                expression.Reference.AddError("should be " + portInterfaceInstantiation.SourceName);
                return;
            }

            InterfaceInstance? interfaceInstance = (((variableReference.TargetDataObject as InterfaceInstance)));
            if (interfaceInstance == null)
            {
                expression.Reference.AddError("should be " + portInterfaceInstantiation.SourceName);
                return;
            }

            if (interfaceInstance.SourceName != portInterfaceInstantiation.SourceName)
            {
                expression.Reference.AddError("should be " + portInterfaceInstantiation.SourceName);
                return;
            }
            // properly connected
        }
        private static void checkModPortConnection(
            IVerilogParserSettings projectProperty,
            Expressions.Expression expression,
            ModportInstance modportInstantiation,
            Interface interface_,
            string pinName,
            bool output
            )
        {
            Expressions.DataObjectReference? variableReference = expression as Expressions.DataObjectReference;
            if (variableReference == null)
            {
                expression.Reference.AddError("should be " + interface_.Name + "." + modportInstantiation.ModportName);
                return;
            }

            ModportInstance? modportInstance = variableReference.TargetDataObject as ModportInstance;
            if (modportInstance == null)
            {
                expression.Reference.ApplyRule(expression.Reference.RuleSet.ImplicitModportInterfaceConnectionToInstance,
                    "\nshould be " + interface_.Name + "." + modportInstantiation.ModportName
                    );
                return;
            }

            if ((interface_.Name != modportInstantiation.InterfaceName) | (modportInstance.ModportName != modportInstantiation.ModportName))
            {
                expression.Reference.AddError("should be " + interface_.Name + "." + modportInstantiation.ModportName);
                return;
            }
            // properly connected
        }

        /// <summary>
        /// Check type compatibility between the port connection expression and the port's data type.
        /// Only structural category mismatch (e.g. scalar vs struct/enum/class) is reported.
        /// Scalar-to-scalar and same-category connections are accepted (bit width is checked separately).
        /// </summary>
        private static void checkDataTypeCompatibility(
            Expressions.Expression expression,
            DataObjects.DataTypes.IDataType? portDataType,
            string pinName
            )
        {
            if (portDataType == null) return;

            // resolve the connected expression's data type
            DataObjects.DataTypes.IDataType? exprDataType;
            if (expression is Expressions.DataObjectReference dataObjectReference)
            {
                // use the original data object's type (TargetDataObject is a deep clone, so
                // reference equality of the underlying type instances cannot be relied on)
                exprDataType = dataObjectReference.OrigainalDataObject?.DataType;
            }
            else
            {
                // number literals / constant expressions are scalar values; skip
                return;
            }
            if (exprDataType == null) return;

            // unwrap typedefs
            if (portDataType is DataObjects.DataTypes.UserDefinedType portUdt) portDataType = portUdt.OriginalDataType;
            if (exprDataType is DataObjects.DataTypes.UserDefinedType exprUdt) exprDataType = exprUdt.OriginalDataType;

            if (portDataType.Type == exprDataType.Type) return;

            // scalar integer types are mutually compatible (bit width is checked separately)
            HashSet<DataObjects.DataTypes.DataTypeEnum> scalarTypes = new HashSet<DataObjects.DataTypes.DataTypeEnum>
            {
                DataObjects.DataTypes.DataTypeEnum.Bit,
                DataObjects.DataTypes.DataTypeEnum.Logic,
                DataObjects.DataTypes.DataTypeEnum.Reg,
                DataObjects.DataTypes.DataTypeEnum.Byte,
                DataObjects.DataTypes.DataTypeEnum.Shortint,
                DataObjects.DataTypes.DataTypeEnum.Int,
                DataObjects.DataTypes.DataTypeEnum.Longint,
                DataObjects.DataTypes.DataTypeEnum.Integer,
                DataObjects.DataTypes.DataTypeEnum.Time
            };
            if (scalarTypes.Contains(portDataType.Type) && scalarTypes.Contains(exprDataType.Type)) return;

            // real types are mutually compatible
            HashSet<DataObjects.DataTypes.DataTypeEnum> realTypes = new HashSet<DataObjects.DataTypes.DataTypeEnum>
            {
                DataObjects.DataTypes.DataTypeEnum.Shortreal,
                DataObjects.DataTypes.DataTypeEnum.Real,
                DataObjects.DataTypes.DataTypeEnum.Realtime
            };
            if (realTypes.Contains(portDataType.Type) && realTypes.Contains(exprDataType.Type)) return;

            if (expression.Reference != null)
            {
                expression.Reference.AddWarning(
                    "type mismatch on port " + pinName + " : " + portDataType.Type + " <- " + exprDataType.Type
                    );
            }
        }
        private static void checkDataObjectPortConnection(
            Module? instancedModule, Expressions.Expression? expression, string pinName, bool output)
        {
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
            Module? instancedModule = GetInstancedBuildingBlock() as Module;
            if (instancedModule == null) return null;

            StringBuilder sb = new StringBuilder();
            bool first;

            sb.Append(SourceName);
            if (ModuleNameComment != null && ModuleNameComment != "")
            {
                sb.Append(ModuleNameComment);
            }
            else
            {
                sb.Append(" ");
            }

            // Append instance array range if present
            if (InstanceRange != null)
            {
                sb.Append(InstanceRange.CreateString());
            }

            if (instancedModule.PortParameterNameList.Count != 0)
            {
                sb.Append("#(\n");

                first = true;
                foreach (var paramName in instancedModule.PortParameterNameList)
                {
                    if (!first) sb.Append(",\n");
                    sb.Append(indent);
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
                sb.Append("\n) ");
            }

            sb.Append(Name);
            sb.Append(" (\r\n");

            first = true;
            string? portGroupName = null;
            foreach (var port in instancedModule.Ports.Values)
            {
                if (!first) sb.Append(",\n");

                if (port.PortGroupName != portGroupName)
                {
                    portGroupName = port.PortGroupName;
                    sb.Append("// ");
                    sb.Append(portGroupName);
                    sb.Append("\r\n");
                }
                sb.Append(indent);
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
            sb.Append("\n);");


            return sb.ToString();
        }
        private void appendPortString(StringBuilder sb)
        {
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
