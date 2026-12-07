# SystemVerilogCore

UI-agnostic data, rules and parser for SystemVerilog.

**This assembly is the data layer.** It owns the item tree, the parser, the
update rules and the single definition of everything both hosts show (menus,
snippet text, forms). It is the seam that lets a host consume SystemVerilog
semantics without taking a dependency on a UI toolkit.

> **Design rule (do not break it):** the data lives here. A host reads it and
> renders it; a host never keeps a second copy of the tree, the parse result or
> a buffer. The language server is the reference host; the desktop editor is a
> second host in another repository and follows the same access shape.

## Layout

| Namespace | Purpose |
|-----------|---------|
| `SystemVerilogCore` | `ISystemVerilogCore` / `ISystemVerilogProject` entry points. |
| `SystemVerilogCore.Data` | **The item tree**: `VerilogItem`, `VerilogInstanceItem`, `VerilogItemProject`, `VerilogItemFactory`, `VerilogTreeUpdater`. This is what the RTL Hierarchy renders. |
| `SystemVerilogCore.Tree` | `IVerilogTreeNode`, `VerilogTreeBuilder` - the shape the hierarchy builder walks. |
| `SystemVerilogCore.Parsing` | `ParseEngine`, `VerilogParser`, `IParsedDocument`, `VerilogParseMode`. UI-free: the LSP host parses through this. |
| `SystemVerilogCore.Documents` | `ISystemVerilogFile`, `ISystemVerilogDocument`, `ISystemVerilogBuildingBlock`, `ISystemVerilogNamedElement`, `EditableTextDocument`, `HoverContent`, `IHoverContentProvider`, `SystemVerilogRange` / `SystemVerilogPosition`. |
| `SystemVerilogCore.Diagnostics` | `ISystemVerilogDiagnostic`, `SystemVerilogSeverity`, `DiagnosticCodeMap`. |
| `SystemVerilogCore.Menus` | `HierarchyMenuCatalog` (the node menu, as data), `NavigateNodeMenuBuilder`, `HierarchyMenuManifest` (writes `package.json`), `BadgeIconGenerator`. |
| `SystemVerilogCore.Snippets` | `SnippetProvider`, `ToolMenuCatalog` / `ToolMenuBuilder`, and the snippet builders. **The text is generated here**, for both hosts. |
| `SystemVerilogCore.Ui` | `UiNode` (`UiStack` / `UiText` / `UiButton` / `UiDivider`), `UiEvent`, `UiActionResult` - the vocabulary for server-described forms. |
| `SystemVerilogCore.AutoConnect` | `AutoConnectFormController` / `AutoConnectModel` - the auto-connect form, including **what "accept" means**. |
| `SystemVerilogCore.Completion` | Completion / signature help / formatting providers. |
| `SystemVerilogCore.Projects` | `IVerilogProject`. |
| `SystemVerilogCore.Verilog.*` | The syntax tree: building blocks, items, statements, expressions, data objects, data types, properties, sequences, assertions, coverage. |

The interfaces deliberately do **not** expose:

- `Avalonia.*` or any other UI type
- `AvaloniaEdit.*` (a host's text document is `EditableTextDocument`)
- JSON serialisation attributes on the contract types (the `Ui` / menu DTOs do
  carry them, because they cross the LSP boundary)
- A `Dispatcher`: a change is announced (`VerilogItem.PresentationChanged`) and
  the subscriber decides how to surface it

## Interfaces only where a second implementation exists

The `Documents` folder used to be a wall of one-implementation interfaces. They
were written when the desktop editor was a second host in the same solution: a
contract was the seam that kept the parser from naming the editor's
`CodeDocument` / `VerilogFile` / `ColorLabel`.

**The editor is now a separate repository, and this repository has one host.**
So a contract whose only implementor is a type in this assembly buys nothing -
it adds a cast and hides the type the reader needs. Those were removed:

| Removed | Why | Replacement |
|---|---|---|
| `ISystemVerilogCodeDocument` | one implementor | `EditableTextDocument` |
| `ISystemVerilogAutocompleteItem` | one implementor | `SystemVerilogAutocompleteItem` |
| `IVerilogPopupItem` | one implementor | `VerilogLabel` |
| `IVerilogAutocompleteItem` + `VerilogSnippetCandidate` | two types differing only in `InsertText` | `VerilogAutocompleteCandidate` (optional `insertText`, derived `IsSnippet`) |
| `IVerilogSetupFileSettings` | one implementor, never used polymorphically | the members on `VerilogProjectSettings` |
| `IVerilogColorPalette` | **zero** implementors | `VerilogColorType` byte |
| `IVerilogHierarchyNode` | **zero** implementors | (nothing read it) |
| `IVerilogSourceFileInstanceView` | **zero** implementors | (the unwrap was identity) |
| `IVerilogInstanceRecorder` | **zero** implementors | (the node was built and dropped) |
| `IVerilogPresentationNotifier` | **zero** implementors | `VerilogItem.NotifyPresentationChanged` |
| `IVerilogProjectResolver` | **zero** implementors | `IVerilogProject.ResolveProject` |
| `IVerilogSerializableProjectSettings` | **zero** implementors | (the editor's write path) |
| `IVerilogParserSettings` + `IVerilogProjectSettings` | one implementor (`VerilogProjectSettings`), once the parser moved into this assembly | `VerilogProjectSettings` |
| `IVerilogIncludeFile` + `IVerilogIncludeFileFactory` | one implementor each | `Data.VerilogIncludeFile` / `Data.VerilogIncludeFileFactory` |
| `IVerilogItemTree` + `IVerilogItem` + `IVerilogItemList` | one implementor each; the tree is `Data.VerilogItem` now | `Data.VerilogItemProject` / `Data.VerilogItem` |
| `IVerilogSourceFileParseCache` + `IVerilogSourceFileInstanceCache` + `IVerilogInstanceItemSource` + `IVerilogInstanceItemSourceProvider` | all four implemented by the same file object | members of `IVerilogSourceFile` |
| `IVerilogDiagnosticLog` | **zero** implementors (the server answered null) | `SimulationSetup.Messages` |
| `IParsedDocumentMessagesProvider` | one implementor, no polymorphic reader | `ParsedDocument.Messages` |

**The rule going forward:** an interface in this assembly needs a second
implementation (a test double, or a host type that really differs). Otherwise
use the class. `IVerilogSourceFile` stays because the parser genuinely must not
know how a host stores its buffer; `ISystemVerilogNamedElement` stays because
tests implement it.

## Package references

`YamlDotNet` only (the parser reads and writes `.rule.yaml` severity settings).
It is plain managed code with no UI dependency.

**No UI package references, on purpose.** This assembly must stay free of
Avalonia (and any other UI stack) so the language server can be hosted in a plain
process and shipped in a ~100 MB bundle. It once referenced
`AvaloniaUI.DiagnosticsSupport` while containing no Avalonia code at all, which
dragged the whole Avalonia dependency graph into the bundled server.

## How the seam is wired

```
                    SystemVerilogLanguageServer        (reference host)
                                  │
                                  │  reads
                                  ▼
                          SystemVerilogCore  (this assembly)
                                  ▲
                                  │  parses through
                                  │
                    Parsing.ParseEngine  (UI-free)
```

- The language server implements `ISystemVerilogCore` in its own
  `Server/InMemorySystemVerilogCore.cs` and parses through
  `SystemVerilogCore.Parsing.ParseEngine`. It keeps only the text the client sent.
- **No host keeps its own parse result.** The parse result is a
  `ParsedDocument` inside the item tree here.
- There is exactly **one** implementation of the seam. An earlier adapter stack
  in the desktop plugin (which implemented these interfaces for the editor) was
  unreachable - the only entry point wrapped a project that nothing read - and
  was deleted. `HoverContent` / `IHoverContentProvider` remain as the extension
  point for a host that knows more than the default.

## Name spaces are per project

A project **is** a name space. Its three tables
(`DefinitionNameSpace` / `PackageNameSpace` / `UnitNameSpace` in
`VerilogProjectSettings`) hold only the declarations of the files below that
project's root, so:

- two projects may declare the **same** module / package name without colliding;
- a declaration of another project is **not** visible. The instantiation has to
  say `// @project <project name>`; `IVerilogProject.ResolveProject` is the only
  path across the boundary (`ModuleInstantiation.ParseAsync` swaps the settings
  to the target project's before it resolves the module and its
  parameter-overridden parse);
- `IVerilogNameSpaceFile.ProjectName` records the **project name** (not a path),
  which is the key the annotation resolves by;
- `ParsedDocument.KeyGenerator` starts the cache key with the project name, so
  two projects' parses of the same relative path cannot alias.

A host implements this by giving each workspace folder its own
`IVerilogProject`: the language server keys its `InMemoryProject` by workspace
root (`GetOrCreateProjectForRoot`), never by folder name, because two open
folders may share a name. A file that lives outside every workspace folder
belongs to a **rootless** project - it is parsed and gets diagnostics, but it
joins no name space.

## Thread freedom

- The tree and the parse results are readable and updatable from **any thread**.
  The UI thread is never required.
- A change is **announced only** (`VerilogItem.PresentationChanged`). How to
  surface it belongs to the subscriber.
- Nothing here references a dispatcher or a UI type. If you feel the need to,
  the design is being violated: put the decision in the data, the rendering in
  the host.

## Extending hover

A host that knows more about an element (its data type, bit width, port
direction, ...) can install a provider once at startup:

```csharp
SystemVerilogCore.Documents.HoverContent.RegisterProvider(
    new MyPluginHoverProvider());
```

The default `HoverContent` output is already a complete markdown block
(signature + defining file).

## Diagnostic codes

`SystemVerilogCore.Documents.SystemVerilogRange` is the source of truth for
source ranges. The diagnostic `Code` field is a free-form string;
`DiagnosticCodeMap` produces stable, slugified values such as:

| Text contains | Code |
|---|---|
| `undriven` | `verilog/undriven` |
| `unused` | `verilog/unused` |
| `not defined here` | `verilog/undefined` |
| `duplicate` | `verilog/duplicate` |
| `implicit net` | `verilog/implicit-net-declaration` |
| `bitwidth` | `verilog/assignment-bitwidth-mismatch` |
| (other) | `verilog/<slug-of-text>` |

Clients can use these codes for rule suppressions, filter UI, or diagnostic
grouping.

## Single definition, several hosts

Everything both hosts show is defined **once, here**, and each host maps it onto
its own API:

| Shared thing | Type | How a host consumes it |
|---|---|---|
| Node menu rows | `Menus.HierarchyMenuCatalog` | desktop: Avalonia `ContextMenu`; VS Code: generated `package.json` + `rtl/hierarchyMenuInvoke` |
| `Shift+Space` tool list | `Snippets.ToolMenuCatalog` | desktop: its own flyout; VS Code: `rtl/toolMenu` + QuickPick |
| Snippet text | `Snippets.*` builders | rendered twice: `snippetText` (VS Code tab stops) and `plainText` (editor highlights) |
| Auto-connect form | `AutoConnect.AutoConnectFormController` + `Ui.UiNode` | desktop: Avalonia window; VS Code: webview |
| Message list | the server's `MessageListController` | VS Code: `rtl/ui/open` with `kind: "messages"` |
| Colour palette | `Documents.VerilogColorPalette` | VS Code: `rtl/theme` + a generated TextMate grammar for hover blocks |

Adding a row, a tool or a form field is a **change here**, never a change in the
client. That is what keeps the two hosts from drifting apart.

## Building

```
dotnet build SystemVerilogCore/SystemVerilogCore.csproj -clp:ErrorsOnly
```
