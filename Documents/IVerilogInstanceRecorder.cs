using SystemVerilogCore.Parsing;

namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// A file that can record an on-demand parsed instance in the project's item
    /// tree.
    ///
    /// <para>
    /// <b>What is recorded.</b> When a module is instantiated with parameter
    /// overrides (<c>child #(.WIDTH(4)) u(...)</c>), the parser re-parses the
    /// module as that instance, because the overrides change the port widths and
    /// the <c>generate</c> branches. The result belongs in the item tree: the
    /// hierarchy lists it, the click path opens it, and the simulation setup
    /// collects the files it pulls in.
    /// </para>
    ///
    /// <para>
    /// <b>Why a contract instead of a child list.</b> The parser used to write
    /// into <see cref="IVerilogSourceFile.ChildItems"/> of the file it was
    /// parsing. That tied the record to ONE tree: a host whose item tree is not
    /// that file's (the language server keeps the tree on the project and the
    /// buffers elsewhere) had to pretend the buffer owned the children, and the
    /// declaration side of an instance was left without the node. This contract
    /// says what to record, so each host puts it where its tree lives.
    /// </para>
    ///
    /// <para>
    /// <b>The declaring file records it.</b> The instance lives under the file
    /// that DECLARES the module, not under the file the instantiation is written
    /// in: the readers resolve an instance by name through the declaring file.
    /// </para>
    /// </summary>
    public interface IVerilogInstanceRecorder
    {
        /// <summary>
        /// Records <paramref name="instance"/> (an instance of a module declared
        /// by this file) under its name in the project's item tree.
        /// </summary>
        /// <param name="instance">
        /// The node to record. It carries the instantiation (hence the parameter
        /// overrides) and the parse result produced for it, or null when that
        /// parse produced nothing - the node is still recorded, so a name lookup
        /// finds it and the expand path can re-parse it.
        /// </param>
        void RecordInstance(object instance);

        /// <summary>
        /// The parse result recorded for the instance called
        /// <paramref name="name"/>, or null.
        /// </summary>
        /// <remarks>
        /// This is the read side of <see cref="RecordInstance"/>: the parser and
        /// the simulation setup ask the DECLARING file what an instance parsed to,
        /// without either of them knowing how the host stores it.
        /// </remarks>
        IParsedDocument? FindRecordedInstance(string name);
    }
}
