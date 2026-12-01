using System.Collections.Generic;

namespace SystemVerilogCore.Verilog
{
    /// <summary>
    /// One section of a <c>.setup.yaml</c> file: a block of settings owned by one
    /// component (the core, or a plugin).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The file is a map of section id to body, so a plugin adds its own settings
    /// without touching the core's:
    /// </para>
    /// <code>
    /// Verilog:
    ///   compileOption: "-g2012"
    /// MyPlugin:
    ///   someOption: 1
    /// </code>
    /// <para>
    /// A section owns its own body: it receives the YAML text of that body and
    /// deserialises it into whatever type it likes. The core therefore does not
    /// need to know which settings exist, which is what keeps a plugin's settings
    /// out of this assembly.
    /// </para>
    /// </remarks>
    public interface IVerilogSetupSection
    {
        /// <summary>
        /// The top-level key this section is stored under.
        /// </summary>
        string ID { get; }

        /// <summary>
        /// Applies the body of this section.
        /// </summary>
        /// <param name="yaml">
        /// The YAML text of this section's body (the indented block under the
        /// section's key).
        /// </param>
        /// <returns>
        /// Null on success, otherwise why the section could not be applied. A
        /// failing section must leave its own settings unchanged; the other
        /// sections are still applied.
        /// </returns>
        string? Load(string yaml);

        /// <summary>
        /// The YAML body to write for this section, or null / empty to leave the
        /// section out of the file.
        /// </summary>
        string? Save();
    }

    /// <summary>
    /// The sections a <c>.setup.yaml</c> file may contain.
    /// </summary>
    /// <remarks>
    /// Plugins register their own section at startup, the same way they register
    /// a project property in the editor. Registering the same id twice replaces
    /// the earlier one, so a reload cannot accumulate duplicates.
    /// </remarks>
    public static class VerilogSetupSections
    {
        private static readonly object lockObject = new();
        private static readonly List<IVerilogSetupSection> sections = new();

        /// <summary>Every registered section, in registration order.</summary>
        public static IReadOnlyList<IVerilogSetupSection> All
        {
            get
            {
                lock (lockObject)
                {
                    return sections.ToArray();
                }
            }
        }

        /// <summary>
        /// Registers <paramref name="section"/>, replacing one with the same
        /// <see cref="IVerilogSetupSection.ID"/>.
        /// </summary>
        public static void Register(IVerilogSetupSection section)
        {
            if (section == null) return;

            lock (lockObject)
            {
                sections.RemoveAll(existing => string.Equals(
                    existing.ID, section.ID, System.StringComparison.Ordinal));
                sections.Add(section);
            }
        }

        /// <summary>Removes the section with <paramref name="id"/>, if any.</summary>
        public static void Unregister(string id)
        {
            if (string.IsNullOrEmpty(id)) return;

            lock (lockObject)
            {
                sections.RemoveAll(existing => string.Equals(
                    existing.ID, id, System.StringComparison.Ordinal));
            }
        }

        /// <summary>Removes every registered section (tests / host shutdown).</summary>
        public static void Clear()
        {
            lock (lockObject)
            {
                sections.Clear();
            }
        }
    }
}
