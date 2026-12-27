using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.DataObjects;
using SystemVerilogCore.Verilog.Items;

namespace SystemVerilogCore.Snippets.ConnectionCheck
{
    /// <summary>
    /// UI-free Connection Check: traces where the data object under the caret is
    /// driven and read, <b>across module boundaries</b>.
    ///
    /// <para>
    /// <b>Why the trace lives here.</b> The desktop editor answered this from its
    /// own tree view, so the VS Code host could not offer the tool at all
    /// (<c>ToolMenuCatalog</c> marks it <c>DesktopOnly</c>). The trace only reads
    /// the parse tree, so it belongs in the UI-free core next to the other
    /// snippets, and both hosts show the same result from one implementation.
    /// </para>
    ///
    /// <para>
    /// <b>How a signal crosses a module boundary.</b> A port connection makes the
    /// child's port an alias of the parent's signal (<c>child u(.p(net))</c>), so
    /// the child's accesses to that port are accesses to the parent's net, and the
    /// port's direction decides whether the child drives or reads it. Descending
    /// accumulates the instance path ("u_mid.u_leaf"), which is what makes a row
    /// addressable in the RTL Hierarchy tree.
    /// </para>
    ///
    /// <para>
    /// Inside a block the parser's own bookkeeping decides the direction:
    /// <c>AssignedReferences</c> are writes (drivers) and <c>UsedReferences</c>
    /// are reads (receivers). That is the same data the LSP
    /// <c>textDocument/references</c> answer is built from, so the trace can never
    /// disagree with "Find References" about where a signal is touched.
    /// </para>
    ///
    /// <para>
    /// <b>Termination.</b> A design can connect one net to several ports of the
    /// same child. Every visited (block, data object) pair is therefore
    /// remembered, so the walk terminates instead of looping.
    /// </para>
    /// </summary>
    public static class ConnectionCheckBuilder
    {
        /// <summary>
        /// Traces the data object at <paramref name="index"/>.
        /// </summary>
        /// <param name="parsedDocument">The file's parse result.</param>
        /// <param name="index">Document offset of the caret.</param>
        /// <param name="uriOfFile">
        /// Returns the URI the host uses for a source file. The parse result only
        /// knows the file's host-defined id, which IS the URI in the LSP host, so
        /// the default is the identity; a host whose id differs can supply its own.
        /// </param>
        public static ConnectionCheckModel Build(
            ParsedDocument? parsedDocument,
            int index,
            Func<IVerilogSourceFile, string>? uriOfFile = null)
        {
            if (parsedDocument?.Root == null)
            {
                return new ConnectionCheckModel { Message = "the file has not been parsed yet" };
            }

            Func<IVerilogSourceFile, string> uriOf = uriOfFile ?? (file => file.Id);

            BuildingBlock? enclosing = parsedDocument.GetBuildingBlockAt(index);
            if (enclosing == null)
            {
                return new ConnectionCheckModel { Message = "the caret is not inside a module" };
            }

            DataObject? target = FindDataObjectAt(parsedDocument, enclosing, index);
            if (target == null)
            {
                return new ConnectionCheckModel { Message = "the caret is not on a signal" };
            }

            // The chain root: the file the hierarchy listed this node from. Every
            // instance path below is relative to it, exactly like rtl/hierarchy.
            string rootUri = parsedDocument.File is { } rootFile
                ? uriOf(rootFile)
                : string.Empty;

            Trace trace = new(uriOf);
            trace.Walk(enclosing, target, instancePath: string.Empty, rootUri: rootUri);

            return new ConnectionCheckModel
            {
                SignalName = target.Name,
                InstancePath = enclosing.Name,
                Drivers = trace.Drivers,
                Receivers = trace.Receivers,
                Message = trace.Drivers.Count == 0 && trace.Receivers.Count == 0
                    ? "no driver or receiver found for " + target.Name
                    : null,
            };
        }

        /// <summary>
        /// The data object the caret is on: the identifier under the caret,
        /// resolved in the name space that contains it.
        /// </summary>
        private static DataObject? FindDataObjectAt(
            ParsedDocument parsedDocument,
            BuildingBlock enclosing,
            int index)
        {
            IVerilogTextDocument? document = parsedDocument.VerilogDocument;
            if (document == null) return null;

            string? word = ReadWordAt(document, index);
            if (string.IsNullOrEmpty(word)) return null;

            // Resolve from the innermost scope outward: a local declaration
            // shadows the module-level one, and GetNamedElementUpward walks the
            // same chain the parser uses when it resolves a reference.
            IndexReference iref = IndexReference.Create(parsedDocument.IndexReference, index);
            NameSpace? nameSpace = parsedDocument.GetNameSpace(iref) ?? enclosing;

            INamedElement? element = nameSpace.GetNamedElementUpward(word);
            if (element is DataObject dataObject) return dataObject;

            // The identifier may be a port whose data object is registered on the
            // block rather than in the scope chain.
            return enclosing.NamedElements.GetDataObject(word);
        }

        /// <summary>
        /// The identifier that contains / touches <paramref name="index"/>.
        /// A caret parked just after a word (the usual editor position) resolves
        /// to that word.
        /// </summary>
        private static string? ReadWordAt(IVerilogTextDocument document, int index)
        {
            if (index < 0) return null;
            if (index > document.Length) index = document.Length;

            int start = index;
            while (start > 0 && IsIdentifierChar(document.GetCharAt(start - 1))) start--;
            int end = index;
            while (end < document.Length && IsIdentifierChar(document.GetCharAt(end))) end++;

            if (end <= start) return null;
            return document.CreateString(start, end - start);
        }

        private static bool IsIdentifierChar(char c) =>
            char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '\\';

        /// <summary>
        /// One trace run: the accumulated endpoints and the visited set that
        /// makes a repeated port connection terminate.
        /// </summary>
        private sealed class Trace
        {
            private readonly Func<IVerilogSourceFile, string> _uriOf;
            private readonly HashSet<(BuildingBlock Block, DataObject Signal)> _visited =
                new(new BlockSignalComparer());

            public Trace(Func<IVerilogSourceFile, string> uriOf)
            {
                _uriOf = uriOf;
            }

            public List<ConnectionCheckEndpoint> Drivers { get; } = new();

            public List<ConnectionCheckEndpoint> Receivers { get; } = new();

            /// <summary>
            /// Collects the accesses to <paramref name="signal"/> inside
            /// <paramref name="block"/>, then descends into every instantiation
            /// that connects the same signal to one of its ports.
            /// </summary>
            /// <param name="block">The block the accesses are written in.</param>
            /// <param name="signal">The data object being traced.</param>
            /// <param name="instancePath">
            /// Instance path from the chain root ("u_mid.u_leaf"), or empty for
            /// the root file's own building block.
            /// </param>
            /// <param name="rootUri">
            /// URI of the file the instance path chain starts at (what
            /// rtl/hierarchy reports as <c>parentUri</c>).
            /// </param>
            public void Walk(BuildingBlock block, DataObject signal, string instancePath, string rootUri)
            {
                if (block == null || signal == null) return;
                if (!_visited.Add((block, signal))) return;

                AppendLocalEndpoints(signal, instancePath, rootUri);
                DescendIntoInstantiations(block, signal, instancePath, rootUri);
            }

            /// <summary>
            /// The parser's own reference lists for <paramref name="signal"/>.
            /// Writes are drivers, reads are receivers.
            /// </summary>
            private void AppendLocalEndpoints(DataObject signal, string instancePath, string rootUri)
            {
                int declaredAt = signal.DefinedReference?.Index ?? -1;

                foreach (WordReference reference in signal.AssignedReferences)
                {
                    Append(reference, signal, instancePath, rootUri, ConnectionCheckEndpointKind.Driver, declaredAt);
                }
                foreach (WordReference reference in signal.UsedReferences)
                {
                    Append(reference, signal, instancePath, rootUri, ConnectionCheckEndpointKind.Receiver, declaredAt);
                }
            }

            /// <summary>
            /// Adds one endpoint, skipping the declaration site (the declaration is
            /// neither a driver nor a receiver: the parser also records it in
            /// <c>AssignedReferences</c> for a port / a net with an initialiser,
            /// which would otherwise show up as a driver).
            /// </summary>
            private void Append(
                WordReference? reference,
                DataObject signal,
                string instancePath,
                string rootUri,
                string kind,
                int declaredAt)
            {
                if (reference == null) return;
                if (reference.Length <= 0) return;
                if (declaredAt >= 0 && reference.Index == declaredAt) return;

                ParsedDocument? document = reference.ParsedDocument;
                IVerilogTextDocument? text = reference.Document;
                if (document == null || text == null) return;

                int line = text.GetLineAt(reference.Index);
                int character = reference.Index - text.GetLineStartIndex(line);

                string uri = document.File is { } file ? _uriOf(file) : string.Empty;
                if (uri.Length == 0) return;

                ConnectionCheckEndpoint endpoint = new()
                {
                    Kind = kind,
                    InstancePath = instancePath,
                    // The chain is relative to the file the trace started at; a
                    // child's access keeps the SAME chain, so the host can select
                    // the instance node the access belongs to.
                    InstancePathSegments = SplitPath(instancePath),
                    BaseUri = rootUri.Length == 0 ? uri : rootUri,
                    Uri = uri,
                    FileName = FileNameOf(document),
                    Line = line,
                    Character = character,
                    // The parser's own reference length: the exact word the trace
                    // followed, so the host can select it rather than re-derive a
                    // word boundary from the text.
                    Length = reference.Length,
                    SignalName = signal.Name,
                    SignalTone = ColorAt(text, reference.Index),
                    Description = DescribeAccess(text, reference.Index, kind),
                };

                // The same site can be recorded twice (a port connection is both
                // an assignment to the parent's net and a use inside the child),
                // so de-duplicate on identity, not on the object.
                if (Contains(Drivers, endpoint) || Contains(Receivers, endpoint)) return;

                if (kind == ConnectionCheckEndpointKind.Driver) Drivers.Add(endpoint);
                else Receivers.Add(endpoint);
            }

            private static bool Contains(List<ConnectionCheckEndpoint> list, ConnectionCheckEndpoint candidate)
            {
                foreach (ConnectionCheckEndpoint existing in list)
                {
                    if (existing.Line == candidate.Line
                        && existing.Character == candidate.Character
                        && string.Equals(existing.Uri, candidate.Uri, StringComparison.Ordinal)
                        && string.Equals(existing.Kind, candidate.Kind, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
                return false;
            }

            /// <summary>
            /// Descends into every instantiation of <paramref name="block"/> whose
            /// port connection names <paramref name="signal"/>, and traces the
            /// port's data object inside the instantiated block.
            /// </summary>
            private void DescendIntoInstantiations(
                BuildingBlock block,
                DataObject signal,
                string instancePath,
                string rootUri)
            {
                List<IBuildingBlockInstantiation> instantiations;
                try
                {
                    instantiations = block.GetBuildingBlockInstantiations();
                }
                catch (Exception)
                {
                    // A half-built parse must not take the whole trace down.
                    return;
                }

                foreach (IBuildingBlockInstantiation instantiation in instantiations)
                {
                    if (instantiation is not ModuleInstantiation moduleInstantiation) continue;
                    if (moduleInstantiation.PortConnection.Count == 0) continue;

                    BuildingBlock? child = moduleInstantiation.GetInstancedBuildingBlock();
                    if (child is not IPortNameSpace portNameSpace) continue;

                    string childPath = string.IsNullOrEmpty(instancePath)
                        ? moduleInstantiation.Name
                        : instancePath + "." + moduleInstantiation.Name;

                    foreach (KeyValuePair<string, SystemVerilogCore.Verilog.Expressions.Expression> connection
                             in moduleInstantiation.PortConnection)
                    {
                        if (!ConnectsTo(connection.Value, signal)) continue;

                        if (!portNameSpace.Ports.TryGetValue(connection.Key, out Port? port)) continue;
                        if (port?.DataObject == null) continue;

                        Walk(child, port.DataObject, childPath, rootUri);
                    }
                }
            }

            /// <summary>
            /// True when the connection expression names <paramref name="signal"/>.
            /// </summary>
            /// <remarks>
            /// The parser stores a generated expression for a connection rather
            /// than a link back to the data object, and walking an arbitrary
            /// expression tree would need every operator type to expose its
            /// operands. The rendered text is the honest answer here: a connection
            /// is either the signal itself or an expression over it, so a name
            /// match bounded by non-identifier characters covers <c>.p(net)</c>,
            /// <c>.p(net[0])</c>, <c>.p({net, x})</c> and <c>.p(~net)</c> alike,
            /// and never matches a different signal that merely starts with the
            /// same letters.
            /// </remarks>
            private static bool ConnectsTo(
                SystemVerilogCore.Verilog.Expressions.Expression? expression,
                DataObject signal)
            {
                if (expression == null) return false;

                string text;
                try
                {
                    text = expression.CreateString();
                }
                catch (Exception)
                {
                    return false;
                }
                if (string.IsNullOrEmpty(text)) return false;

                int from = 0;
                while (true)
                {
                    int found = text.IndexOf(signal.Name, from, StringComparison.Ordinal);
                    if (found < 0) return false;

                    bool startsAtBoundary = found == 0 || !IsIdentifierChar(text[found - 1]);
                    int after = found + signal.Name.Length;
                    bool endsAtBoundary = after >= text.Length || !IsIdentifierChar(text[after]);

                    if (startsAtBoundary && endsAtBoundary) return true;
                    from = found + 1;
                }
            }

            private static string FileNameOf(ParsedDocument document)
            {
                string path = document.File?.FileRelativePath ?? string.Empty;
                if (path.Length == 0) return string.Empty;
                int slash = path.LastIndexOfAny(new[] { '/', '\\' });
                return slash < 0 ? path : path.Substring(slash + 1);
            }

            private static List<string> SplitPath(string instancePath)
            {
                List<string> segments = new();
                if (string.IsNullOrEmpty(instancePath)) return segments;
                foreach (string segment in instancePath.Split('.'))
                {
                    if (segment.Length > 0) segments.Add(segment);
                }
                return segments;
            }

            /// <summary>
            /// A short phrase for what the access is, so two rows of the same file
            /// are distinguishable: "assign", "always_ff", "input port", ...
            /// </summary>
            private static string DescribeAccess(
                IVerilogTextDocument text,
                int index,
                string kind)
            {
                string line = ReadLine(text, index);

                // A port declaration line is the port itself, not a statement.
                if (ContainsWord(line, "input")) return "input port";
                if (ContainsWord(line, "output")) return "output port";
                if (ContainsWord(line, "inout")) return "inout port";

                if (ContainsWord(line, "assign")) return "assign";
                if (ContainsWord(line, "always_ff")) return "always_ff";
                if (ContainsWord(line, "always_comb")) return "always_comb";
                if (ContainsWord(line, "always_latch")) return "always_latch";
                if (ContainsWord(line, "always")) return "always";
                if (ContainsWord(line, "initial")) return "initial";
                if (ContainsWord(line, "final")) return "final";

                return kind == ConnectionCheckEndpointKind.Driver ? "assigned" : "used";
            }

            private static string ReadLine(IVerilogTextDocument text, int index)
            {
                int line = text.GetLineAt(index);
                int start = text.GetLineStartIndex(line);
                int length = text.GetLineLength(line);
                if (length <= 0) return string.Empty;
                return text.CreateString(start, length);
            }

            /// <summary>
            /// The palette slot the parser painted at <paramref name="index"/>,
            /// or null when nothing covers it.
            /// </summary>
            /// <remarks>
            /// <b>Read from the parse, never re-derived.</b> The parser already
            /// decided whether this identifier is a net, a register or a
            /// parameter, and it wrote that decision into the colour spans. A
            /// caller that guessed from the text would be a second opinion that
            /// can disagree with the editor's own highlighting - which is the
            /// one thing a "same colours as the code" requirement cannot afford.
            /// </remarks>
            private static Documents.VerilogColorType? ColorAt(
                IVerilogTextDocument text, int index)
            {
                foreach (VerilogColorSpan span in text.GetColorSpans())
                {
                    if (index < span.Index) break;
                    if (index >= span.Index + span.Length) continue;
                    return (Documents.VerilogColorType)span.ColorIndex;
                }
                return null;
            }

            private static bool ContainsWord(string line, string word)
            {
                int from = 0;
                while (true)
                {
                    int found = line.IndexOf(word, from, StringComparison.Ordinal);
                    if (found < 0) return false;

                    bool startsAtBoundary = found == 0 || !IsIdentifierChar(line[found - 1]);
                    int after = found + word.Length;
                    bool endsAtBoundary = after >= line.Length || !IsIdentifierChar(line[after]);

                    if (startsAtBoundary && endsAtBoundary) return true;
                    from = found + 1;
                }
            }
        }

        /// <summary>
        /// Identity comparison for the visited set: two blocks with the same name
        /// in different files are different blocks, and a data object must be
        /// compared by reference (the parser clones data objects freely).
        /// </summary>
        private sealed class BlockSignalComparer : IEqualityComparer<(BuildingBlock Block, DataObject Signal)>
        {
            public bool Equals((BuildingBlock Block, DataObject Signal) x, (BuildingBlock Block, DataObject Signal) y) =>
                ReferenceEquals(x.Block, y.Block) && ReferenceEquals(x.Signal, y.Signal);

            public int GetHashCode((BuildingBlock Block, DataObject Signal) obj) =>
                HashCode.Combine(
                    System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Block),
                    System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Signal));
        }
    }
}
