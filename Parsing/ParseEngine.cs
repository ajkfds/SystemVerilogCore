using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;

namespace SystemVerilogCore.Parsing
{
    /// <summary>
    /// Entry point for hosts that parse without the editor: the language server
    /// and the tests.
    ///
    /// <para>
    /// <b>Why this lives here.</b> It used to sit in the editor plugin
    /// (<c>CoreBridge.ParseEngine</c>), which meant the language server had to
    /// reference the plugin - and through it the whole Avalonia stack - just to
    /// parse. Nothing in the parse needs the UI; only the plumbing did. Moving it
    /// here is what lets a host reference <c>SystemVerilogCore</c> alone.
    /// </para>
    ///
    /// <para>
    /// The editor keeps its own parse path (<c>Parser.VerilogParser</c> +
    /// <c>TextFile.AcceptParsedDocumentAsync</c>) because it has to copy colour
    /// marks and refresh the tree. This engine deliberately does neither.
    /// </para>
    /// </summary>
    public static class ParseEngine
    {
        /// <summary>
        /// Parses <paramref name="text"/> and returns the result, or null when
        /// nothing could be parsed.
        ///
        /// <para>
        /// Parses up to twice. The first pass registers the file's own building
        /// blocks; a forward reference such as <c>-&gt;&gt; top.e</c> where
        /// <c>top</c> is declared later in the same file cannot resolve until
        /// those names exist, so a second pass runs when the first reported
        /// errors (the same effect as the editor's multi-pass hierarchy parse).
        /// </para>
        /// </summary>
        /// <param name="text">The file text to parse.</param>
        /// <param name="file">The file, as the UI-free source-file contract.</param>
        /// <param name="cancellationToken">Cancellation token, or null.</param>
        /// <param name="document">The buffer to tokenise, or null to derive one.</param>
        /// <param name="parseMode">
        /// Why the document is being parsed. The default is
        /// <see cref="VerilogParseMode.BackgroundParse"/>, which parses a whole
        /// file; <see cref="VerilogParseMode.LoadParse"/> stops at the
        /// building-block header, which is all the hierarchy view needs to list
        /// names and is what makes a first load cheap on a large workspace.
        /// </param>
        public static async Task<Verilog.ParsedDocument?> ParseSystemVerilogAsync(
            string text,
            IVerilogSourceFile file,
            CancellationToken? cancellationToken = null,
            IVerilogTextDocument? document = null,
            VerilogParseMode parseMode = VerilogParseMode.BackgroundParse)
        {
            if (text == null) return null;
            if (file == null) return null;

            Verilog.ParsedDocument? parsedDocument =
                await ParseOnceAsync(text, file, cancellationToken, document, parseMode);
            if (parsedDocument == null) return null;

            // A load parse defers the bodies on purpose, so its "errors" are
            // not unresolved references: a second pass would only pay the full
            // parse this mode exists to avoid.
            if (parseMode == VerilogParseMode.LoadParse) return parsedDocument;

            if (parsedDocument.ErrorCount > 0)
            {
                Verilog.ParsedDocument? second =
                    await ParseOnceAsync(text, file, cancellationToken, document, parseMode);
                if (second != null) parsedDocument = second;
            }

            return parsedDocument;
        }

        /// <summary>
        /// Parses <paramref name="text"/> only far enough to register its
        /// building blocks: the hierarchy index (one entry per module /
        /// interface / package), without the instance bodies.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The hierarchy view's first load needs the NAMES a file declares, not
        /// what those blocks instantiate: instances are shown when the user
        /// clicks a node, which is when <see cref="ParseHierarchyAsync"/> walks
        /// them. Parsing the bodies up front is what made a large workspace
        /// take minutes to show the tree.
        /// </para>
        /// <para>
        /// <see cref="VerilogParseMode.LoadParse"/> is exactly that trade: the
        /// parser stops after a module / interface / program header and skips
        /// its body, so the cost per file is a header scan.
        /// </para>
        /// </remarks>
        public static Task<Verilog.ParsedDocument?> ParseIndexAsync(
            string text,
            IVerilogSourceFile file,
            CancellationToken? cancellationToken = null,
            IVerilogTextDocument? document = null)
            => ParseSystemVerilogAsync(
                text, file, cancellationToken, document, VerilogParseMode.LoadParse);

        /// <summary>
        /// Parses <paramref name="text"/> fully so its instance tree can be
        /// materialised: the background walk that fills in the hierarchy below a
        /// node the user clicked.
        /// </summary>
        /// <param name="text">The file text to parse.</param>
        /// <param name="file">The file, as the UI-free source-file contract.</param>
        /// <param name="cancellationToken">
        /// Cancels the walk. The parser checks it while it scans, so a walk that
        /// a newer one replaced stops instead of finishing a tree nobody reads.
        /// </param>
        /// <param name="document">The buffer to tokenise, or null to derive one.</param>
        public static Task<Verilog.ParsedDocument?> ParseHierarchyAsync(
            string text,
            IVerilogSourceFile file,
            CancellationToken? cancellationToken = null,
            IVerilogTextDocument? document = null)
            => ParseSystemVerilogAsync(
                text, file, cancellationToken, document, VerilogParseMode.HierarchyParse);

        /// <summary>
        /// Parses <paramref name="text"/> as one parameter-overridden instance of
        /// <paramref name="moduleName"/>.
        ///
        /// <para>
        /// A plain file parse uses the declared default parameter values, so a
        /// module instantiated with <c>#(.P_WIDTH(5))</c> would still be reported
        /// with its default. This gives a host the same result the editor shows
        /// when the instance is opened.
        /// </para>
        ///
        /// <para>
        /// Unlike <see cref="ParseSystemVerilogAsync"/> this does NOT register the
        /// parsed building block into the project name spaces: the file's plain
        /// parse already registered the default-parameter version, and
        /// overwriting it with one instance's override would corrupt the
        /// resolution of every other instance of the same module.
        /// </para>
        /// </summary>
        public static async Task<Verilog.ParsedDocument?> ParseInstanceAsync(
            string text,
            IVerilogSourceFile file,
            string moduleName,
            Dictionary<string, Verilog.Expressions.Expression> parameterOverrides,
            CancellationToken? cancellationToken = null,
            IVerilogTextDocument? hostDocument = null)
        {
            if (text == null) return null;
            if (file == null) return null;
            if (string.IsNullOrEmpty(moduleName)) return null;

            IVerilogTextDocument document = hostDocument ?? CreateDocument(text, file);

            // Recorded here, not by the caller: every instance parse goes through
            // this one method (a node click, an expand, the background walk, the
            // Simulation Setup walk), so logging it here covers all of them
            // without each caller having to remember.
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();

            VerilogParser parser = new VerilogParser(
                file, document, moduleName, parameterOverrides, VerilogParseMode.BackgroundParse);

            await parser.ParseAsync(cancellationToken ?? CancellationToken.None);

            Verilog.ParsedDocument parsed = parser.VerilogParsedDocument;

            // Record the instance result under its PARAMETER-QUALIFIED key, which
            // is what the editor reads an instance through
            // (InstanceTextFile.ParsedDocument -> GetInstancedParsedDocument).
            // Without this every instance read back null and the opened document
            // fell back to the plain file parse (declared parameter values).
            string instanceKey =
                Verilog.ParsedDocument.KeyGenerator(file, moduleName, parameterOverrides);
            file.RegisterInstanceParsedDocument(instanceKey, parsed);

            // The instance's own key, so the log says WHICH module (and with which
            // parameter overrides) was parsed - not just which file.
            Global.AppendLog(
                "instance " + instanceKey + " " + stopwatch.Elapsed.TotalMilliseconds.ToString("F0") + " ms",
                LogColor.Info);

            return parsed;
        }

        private static async Task<Verilog.ParsedDocument?> ParseOnceAsync(
            string text,
            IVerilogSourceFile file,
            CancellationToken? cancellationToken,
            IVerilogTextDocument? hostDocument,
            VerilogParseMode parseMode)
        {
            IVerilogTextDocument document = hostDocument ?? CreateDocument(text, file);

            VerilogParser parser = new VerilogParser(
                file, document, parseMode);

            await parser.ParseAsync(cancellationToken ?? CancellationToken.None);

            Verilog.ParsedDocument parsedDocument = parser.VerilogParsedDocument;

            parser.RegisterRootElements();

            // Store the result on the file, which is what the editor does while
            // accepting a parse result. Everything downstream (hierarchy update,
            // completion / snippet / token adapters) reads it back from there, so
            // a host that drives the parse itself has to fill the same slot.
            file.SetVerilogParsedResult(parsedDocument);

            return parsedDocument;
        }

        /// <summary>
        /// The buffer to tokenise: the host's own document when it has one (so the
        /// colour spans land where the host can read them), otherwise a plain
        /// buffer.
        /// </summary>
        private static IVerilogTextDocument CreateDocument(string text, IVerilogSourceFile file)
        {
            IVerilogTextDocument? existing = file.VerilogTextDocument;
            if (existing != null
                && string.Equals(existing.CreateString(), text, StringComparison.Ordinal))
            {
                return existing;
            }

            // The buffer reports the file as its owner: a parse drops a message
            // when the buffer belongs to no file, so an in-memory host would lose
            // every diagnostic otherwise.
            return new PlainTextDocument(text, AsDocumentFile(file));
        }

        /// <summary>
        /// The file's identity view for the buffer to report.
        ///
        /// <para>
        /// A host file may already implement <see cref="IVerilogDocumentFile"/>
        /// (the language server's in-memory file does), but the editor's file does
        /// not: its <c>RelativePath</c> / <c>Name</c> live on a different
        /// interface, and re-declaring them would make every call site through
        /// the editor's types ambiguous (CS0229, hit twice already). So the
        /// editor file is wrapped here instead.
        /// </para>
        /// </summary>
        private static IVerilogDocumentFile AsDocumentFile(IVerilogSourceFile file)
        {
            if (file is IVerilogDocumentFile documentFile) return documentFile;
            return new SourceFileIdentity(file);
        }

        /// <summary>
        /// Identity-only view over a source file, used when the host's own file
        /// type cannot implement <see cref="IVerilogDocumentFile"/> directly.
        /// </summary>
        private sealed class SourceFileIdentity : IVerilogDocumentFile
        {
            private readonly IVerilogSourceFile file;

            public SourceFileIdentity(IVerilogSourceFile file) => this.file = file;

            public string Id => file.Id;

            public string RelativePath => file.FileRelativePath;

            public string Name
            {
                get
                {
                    string path = file.FileRelativePath;
                    int separator = path.LastIndexOf('/');
                    return separator >= 0 && separator + 1 < path.Length
                        ? path.Substring(separator + 1)
                        : path;
                }
            }
        }
    }
}
