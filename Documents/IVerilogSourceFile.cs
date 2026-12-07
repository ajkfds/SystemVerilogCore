namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// The extra capabilities the parser needs from a source file, beyond what
    /// the editor's <c>ITextFile</c> already provides.
    ///
    /// <para>
    /// Parse sites used to reach these through the editor's concrete
    /// <c>Data.VerilogFile</c>:
    /// </para>
    ///
    /// <code>
    /// Data.IVerilogRelatedFile? file = ...;
    /// if (file is not Data.VerilogFile) return null;
    /// Data.VerilogFile source = (Data.VerilogFile)file;
    /// ParsedDocument? parsed = source.GetInstancedVerilogParsedDocument(key);
    /// </code>
    ///
    /// <para>
    /// That cast is what kept the parser bound to the editor assembly.
    /// </para>
    ///
    /// <para>
    /// <b>Why the member names differ from <c>ITextFile</c>.</b> The editor's
    /// <c>Data.IVerilogRelatedFile</c> derives from <c>ITextFile</c>, which
    /// already declares <c>ID</c>, <c>RelativePath</c>, <c>Name</c>,
    /// <c>Project</c>, <c>ParsedDocument</c> and <c>CodeDocument</c>. Declaring
    /// any of those again on a second base interface makes every call site
    /// through the editor's file type fail with CS0229 (ambiguous member), and
    /// an interface cannot resolve that by re-declaring them. The same trap was
    /// hit twice while moving the parser (see the git history), so this contract
    /// uses distinct names for the same values: <see cref="VerilogTextDocument"/>
    /// rather than <c>CodeDocument</c>, <see cref="ProjectSettings"/> rather than
    /// <c>ProjectProperty</c>, and so on. Implementations forward to their
    /// existing members, so the host keeps its <c>ITextFile</c> base and no call
    /// site changes meaning.
    /// </para>
    /// </summary>
    public interface IVerilogSourceFile
    {
        /// <summary>
        /// The parse result produced for one parameter-overridden instance of a
        /// module in this file, or null when no such instance has been parsed.
        ///
        /// <para>
        /// A module instantiated as <c>child #(.WIDTH(4)) u(...)</c> is parsed
        /// again with those overrides applied, under a key derived from the
        /// module name and the overrides. Resolving that instance has to find
        /// <em>that</em> result, not the file's default-parameter parse, or the
        /// port widths and <c>generate</c> branches would be wrong. The key is
        /// built by the parser (<c>ParsedDocument.KeyGenerator</c>), so this
        /// lookup is the only thing the parser needs from the host here.
        /// </para>
        /// </summary>
        Parsing.IParsedDocument? GetInstancedParsedDocument(string instanceKey);

        /// <summary>
        /// This file's own parse result, or null when it has not been parsed yet.
        ///
        /// <para>
        /// Used as the fallback when a parameter-overridden instance result is not
        /// available: the base parse is what the instance would otherwise
        /// resolve against. Same value as the editor's
        /// <c>IVerilogRelatedFile.VerilogParsedDocument</c>, under a name that does
        /// not collide with <c>ITextFile.ParsedDocument</c>.
        /// </para>
        /// </summary>
        Parsing.IParsedDocument? VerilogParsedResult { get; }

        /// <summary>
        /// The document the parser reads and colours, or null when the file has
        /// no buffer yet.
        ///
        /// <para>
        /// The parser tokenises this document and writes colour spans into it.
        /// Same value as the editor's <c>ITextFile.CodeDocument</c>, under a name
        /// that does not collide with it.
        /// </para>
        /// </summary>
        IVerilogTextDocument? VerilogTextDocument { get; }

        /// <summary>
        /// Version of the buffer <see cref="VerilogTextDocument"/> returned when
        /// it was handed out.
        ///
        /// <para>
        /// A parse result records this so a host can tell whether the document
        /// has been edited since (a stale result is re-parsed). Kept as a plain
        /// number so the contract does not depend on the editor's document type.
        /// </para>
        /// </summary>
        ulong VerilogTextDocumentVersion { get; }

        /// <summary>
        /// The parser settings of this file's project, or null when the file is
        /// not attached to a project yet.
        ///
        /// <para>
        /// Same value as the editor's <c>ProjectProperty</c>, under a name that
        /// does not collide with it. Carries the name spaces, macros, system task
        /// tables and rule set.
        /// </para>
        ///
        /// <para>
        /// Typed as the concrete <see cref="Verilog.VerilogProjectSettings"/>:
        /// it is the only settings type, and a reader that had to test the cast
        /// could only fail on a host that does not exist.
        /// </para>
        /// </summary>
        Verilog.VerilogProjectSettings? ProjectSettings { get; }

        /// <summary>
        /// The project this file belongs to, or null.
        ///
        /// <para>
        /// Needed for <c>// @project &lt;name&gt;</c> resolution and for building
        /// parse-cache keys (the key starts with the project name).
        /// </para>
        /// </summary>
        Projects.IVerilogProject? VerilogProject { get; }

        /// <summary>
        /// Unique id of the file (host-defined).
        ///
        /// <para>
        /// Same value as the editor's <c>ITextFile.ID</c>. Spelled with a lower
        /// case `d` so it does not collide with that member (a re-declaration
        /// would make every call site through the editor's file types ambiguous).
        /// </para>
        /// </summary>
        string Id { get; }

        /// <summary>
        /// Project-relative path, '/'-separated.
        ///
        /// <para>
        /// Part of the parse-cache key. Same value as
        /// <c>ITextFile.RelativePath</c>, under a name that does not collide.
        /// </para>
        /// </summary>
        string FileRelativePath { get; }

        /// <summary>
        /// True when the file is SystemVerilog (as opposed to Verilog-2001).
        /// A few constructs are only legal in one of the two.
        /// </summary>
        bool IsSystemVerilog { get; }

        /// <summary>
        /// Ensures this file has a buffer holding <paramref name="text"/>.
        ///
        /// <para>
        /// The autocomplete partial parse reads the source text from the file's
        /// buffer, and the identifier-chain walk that decides what to offer reads
        /// it too. A host that never loaded the file (the language server) has no
        /// buffer, so the parse result's text is handed over here and the
        /// implementation makes one.
        /// </para>
        ///
        /// <para>
        /// This is a host operation (creating a document is a host type), which is
        /// why it is on the contract rather than in the provider: the provider
        /// only knows <see cref="IVerilogTextDocument"/>.
        /// </para>
        /// </summary>
        /// <param name="text">The text the buffer must hold.</param>
        void PrepareVerilogTextDocument(string text);

        /// <summary>
        /// Creates a parser for this file, typed as the UI-free contract.
        ///
        /// <para>
        /// The parser needs this when it has to parse a file on demand: the
        /// parameter-overridden instance (<c>child #(.WIDTH(4)) u(...)</c>) and
        /// the <c>@scope</c> target file. It used to call the editor's
        /// <c>CreateDocumentParser</c> directly, and that single type reference
        /// kept the parser bound to the editor assembly for parse-mode purposes.
        /// Returning the contract lets the parser drive a parse without naming
        /// the editor.
        /// </para>
        ///
        /// <para>
        /// Returning null means "this file has nothing to parse in this mode"
        /// (a header file during a background parse is parsed together with its
        /// parent).
        /// </para>
        /// </summary>
        /// <param name="parseMode">Why the document is being parsed.</param>
        /// <param name="token">Cancellation token, or null.</param>
        Parsing.IVerilogDocumentParser? CreateVerilogDocumentParser(
            Parsing.VerilogParseMode parseMode,
            System.Threading.CancellationToken? token);

        /// <summary>
        /// Creates a parser that parses this file AS ONE INSTANCE of
        /// <paramref name="moduleName"/>, with the instantiation's parameter
        /// overrides applied.
        ///
        /// <para>
        /// A plain parse uses the declared defaults, so a module instantiated as
        /// <c>child #(.P_WIDTH(5)) u(...)</c> would otherwise be reported with
        /// <c>P_WIDTH = 8</c> and every width derived from it would be wrong. The
        /// editor's hierarchy walks INSTANCES, so it needs this; the language
        /// server gets the same result from <c>ParseEngine.ParseInstanceAsync</c>.
        /// </para>
        ///
        /// <para>
        /// Additive on purpose: a host that cannot parse instances returns null
        /// (the caller then falls back to the plain file parse), so implementing
        /// this is optional and no existing member changes meaning.
        /// </para>
        /// </summary>
        /// <param name="moduleName">The instantiated building block.</param>
        /// <param name="parameterOverrides">
        /// Overrides written at the instantiation, or null for none.
        /// </param>
        /// <param name="parseMode">Why the document is being parsed.</param>
        /// <param name="token">Cancellation token, or null.</param>
        Parsing.IVerilogDocumentParser? CreateVerilogInstanceDocumentParser(
            string moduleName,
            System.Collections.Generic.Dictionary<string, Verilog.Expressions.Expression>? parameterOverrides,
            Parsing.VerilogParseMode parseMode,
            System.Threading.CancellationToken? token);

        /// <summary>
        /// Stores <paramref name="parsedDocument"/> as this file's own parse
        /// result.
        /// </summary>
        /// <remarks>
        /// The write side of <see cref="VerilogParsedResult"/>. A host that drives
        /// a parse itself has to fill this slot, or every reader downstream
        /// (hierarchy, completion, snippets, diagnostics) sees no parse result.
        /// </remarks>
        void SetVerilogParsedResult(Parsing.IParsedDocument parsedDocument);

        /// <summary>
        /// Records <paramref name="parsedDocument"/> as the parse result of the
        /// parameter-overridden instance identified by
        /// <paramref name="instanceKey"/>.
        /// </summary>
        /// <remarks>
        /// The write side of <see cref="GetInstancedParsedDocument"/>.
        /// </remarks>
        void RegisterInstanceParsedDocument(
            string instanceKey, Parsing.IParsedDocument parsedDocument);

        /// <summary>
        /// Drops every recorded instance parse result.
        /// </summary>
        /// <remarks>
        /// A file's text changed, so every parameter-overridden parse it produced
        /// describes the old text. A host that refreshes a buffer has to call
        /// this, or an expand under a parent keeps showing the previous
        /// instantiations.
        /// </remarks>
        void ClearInstanceParsedDocuments();

        /// <summary>
        /// The instance item registered under <paramref name="name"/>, or null.
        /// </summary>
        /// <remarks>
        /// The simulation setup walks instances to collect the files a simulator
        /// would compile, and it looks an instance up by name because the
        /// INSTANCE - not the definition file - carries the parameter-overridden
        /// parse. The returned object is host-defined; the caller narrows it back
        /// to <see cref="IVerilogSourceFile"/>.
        /// </remarks>
        object? FindInstanceItem(string name);

        /// <summary>
        /// Accepts a parse result produced through
        /// <see cref="CreateVerilogDocumentParser"/>.
        ///
        /// <para>
        /// The editor-facing acceptance copies colour marks out of the parser's
        /// document - a host concern. The parser only knows the contract, so it
        /// hands the parser over and the implementation (which lives in the
        /// data layer and may name the editor) does the rest.
        /// </para>
        /// </summary>
        System.Threading.Tasks.Task AcceptVerilogParsedDocumentAsync(
            Parsing.IVerilogDocumentParser parser);
    }
}
