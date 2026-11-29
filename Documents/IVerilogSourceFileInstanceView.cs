namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// A source file that is a view over another file: an instance.
    ///
    /// <para>
    /// An instance (a module or interface parsed with one instantiation's
    /// parameter overrides) shares its source file's buffer and parse results. A
    /// simulator compiles SOURCE files, so a collector that walks instances has to
    /// be able to ask "which file does this stand for" without knowing the host's
    /// instance type.
    /// </para>
    ///
    /// <para>
    /// A plain file returns null and is its own source, so a host implements this
    /// only on the types that wrap another file.
    /// </para>
    /// </summary>
    public interface IVerilogSourceFileInstanceView
    {
        /// <summary>The file this view stands for, or null when it is a plain file.</summary>
        IVerilogSourceFile? SourceFile { get; }
    }
}
