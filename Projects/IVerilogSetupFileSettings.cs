namespace SystemVerilogCore.Projects
{
    /// <summary>
    /// Settings that can be read from and written to a <c>.setup.yaml</c> file at
    /// a project root.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the file-based counterpart of
    /// <see cref="IVerilogSerializableProjectSettings"/> (which writes into the
    /// editor's solution file). Both exist because the two hosts store settings
    /// differently:
    /// </para>
    /// <list type="bullet">
    /// <item>the editor owns a solution file and can keep its JSON,</item>
    /// <item>the language server has no solution file, so the workspace root is the
    /// only place a project's settings can live.</item>
    /// </list>
    /// <para>
    /// <c>.setup.yaml</c> is the primary form: a workspace is configured by the
    /// file in its root, so the same file works whether it is opened in the editor
    /// or in VS Code. A host with a solution file writes this file as well, which
    /// keeps the two in step instead of letting them drift.
    /// </para>
    /// </remarks>
    public interface IVerilogSetupFileSettings
    {
        /// <summary>
        /// Reads <c>.setup.yaml</c> from <paramref name="rootPath"/> and applies
        /// it.
        /// </summary>
        /// <param name="rootPath">The project root to look in.</param>
        /// <param name="errorMessage">
        /// Null on success (or when there is no file), otherwise why a section
        /// could not be used.
        /// </param>
        /// <returns>True when a file was found and applied.</returns>
        bool LoadSetupFile(string? rootPath, out string? errorMessage);

        /// <summary>
        /// Writes <c>.setup.yaml</c> into <paramref name="rootPath"/>.
        /// </summary>
        /// <param name="rootPath">The project root to write into.</param>
        /// <param name="errorMessage">Null on success, otherwise why it failed.</param>
        /// <returns>True when the file was written.</returns>
        bool SaveSetupFile(string? rootPath, out string? errorMessage);

        /// <summary>
        /// The YAML body a <c>.setup.yaml</c> file should contain, so a host can
        /// write it itself (or show it).
        /// </summary>
        string ToSetupYaml();
    }
}
