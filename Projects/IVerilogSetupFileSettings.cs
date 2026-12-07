namespace SystemVerilogCore.Projects
{
    // NOTE: `IVerilogSetupFileSettings` used to sit here. Its only implementor
    // was `VerilogProjectSettings`, and every call site already named that
    // class (the language server casts to it before calling LoadSetupFile), so
    // the interface was never used polymorphically. The three members
    // (`LoadSetupFile` / `SaveSetupFile` / `ToSetupYaml`) live on
    // `VerilogProjectSettings` unchanged.
}
