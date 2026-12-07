using System.Collections.Generic;

namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// UI-agnostic autocomplete candidate data. Hosts (LSP server, IDE
    /// completion popup, tests) convert this into their own presentation
    /// objects; the core never references UI types.
    ///
    /// <para>
    /// This is a concrete type, not an interface. It used to be
    /// <c>ISystemVerilogAutocompleteItem</c> with one implementation, which
    /// only added a cast everywhere for no second implementation to justify it.
    /// </para>
    /// </summary>
    public sealed class SystemVerilogAutocompleteItem
    {
        public SystemVerilogAutocompleteItem(string label, SystemVerilogAutocompleteItemKind kind, string? detail = null)
        {
            Label = label;
            Kind = kind;
            Detail = detail;
        }

        public string Label { get; }

        public string? Detail { get; }

        public SystemVerilogAutocompleteItemKind Kind { get; }
    }

    public enum SystemVerilogAutocompleteItemKind
    {
        Unknown = 0,
        Keyword,
        Variable,
        Net,
        Parameter,
        LocalParameter,
        Port,
        Typedef,
        Function,
        Task,
        Module,
        Interface,
        Program,
        Checker,
        Primitive,
        Package,
        Class,
        Instance,
        Macro,
        Snippet,
    }
}
