using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Ui;

namespace SystemVerilogCore.AutoConnect
{
    /// <summary>
    /// The auto-connect form as a server-described UI: every decision the VS
    /// Code webview used to make in JavaScript now lives here.
    ///
    /// <para>
    /// <b>What moved.</b> The webview's <c>stateOf()</c> (kept / accepted /
    /// rejected / empty), its <c>acceptRow()</c> rule ("accept means
    /// <c>candidates[0]</c>, unless the row keeps an expression connection"),
    /// its <c>results[]</c> bookkeeping and its <c>selections</c> assembly were
    /// domain decisions, not rendering. They are implemented once, here, and
    /// covered by <c>AutoConnectFormControllerTests</c>; the renderer only turns
    /// <see cref="UiNode"/>s into widgets.
    /// </para>
    ///
    /// <para>
    /// <b>Keyboard model.</b> The desktop <c>AutoConnectWindow</c> drives the
    /// form with the keyboard only (Up / Down move, Left or Space accept, Right
    /// reject, Enter apply, Escape cancel). That model is reproduced here so
    /// both hosts behave identically; the mouse handlers the webview offers are
    /// just another way to fire the same node ids.
    /// </para>
    ///
    /// <para>
    /// <b>Indices.</b> The form keeps the document offset it was opened at and
    /// re-resolves the instantiation on every event. The document can be edited
    /// while the panel is open, and an offset that no longer lands on the same
    /// instantiation must not silently rewrite a different one - the controller
    /// reports that instead.
    /// </para>
    /// </summary>
    public sealed class AutoConnectFormController : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = "root";

        private const string AcceptHandler = "accept";
        private const string RejectHandler = "reject";
        private const string ApplyHandler = "apply";
        private const string CancelHandler = "cancel";
        private const string SelectPrefix = "select:";

        private readonly Verilog.ParsedDocument _parsedDocument;
        private readonly Func<int> _resolveIndex;
        private readonly Func<int, string> _getIndent;

        private readonly List<Row> _rows = new();
        private int _selected;
        private bool _closed;

        /// <summary>
        /// One port row: the immutable description taken from the parse tree
        /// plus the connection the user has chosen for it.
        /// </summary>
        private sealed class Row
        {
            public AutoConnectPort Port { get; init; } = new();

            /// <summary>
            /// The text that will be written for this port. Initialised from the
            /// existing connection, exactly like the desktop window's
            /// <c>ConnectionItem.target</c>.
            /// </summary>
            public string? Result { get; set; }
        }

        /// <summary>
        /// Builds the controller for the instantiation at <paramref name="index"/>.
        /// </summary>
        /// <param name="parsedDocument">The file's parse result.</param>
        /// <param name="index">
        /// Document offset of the instantiation. Re-resolved through
        /// <paramref name="resolveIndex"/> on every event so an edit cannot make
        /// the form act on a different instantiation.
        /// </param>
        /// <param name="resolveIndex">
        /// Returns the current document offset of the same instantiation, or a
        /// negative value when it is gone. Usually the caret position, or the
        /// instantiation's own start offset.
        /// </param>
        /// <param name="getIndent">
        /// Returns the indent used to rebuild the instantiation text.
        /// </param>
        public AutoConnectFormController(
            Verilog.ParsedDocument parsedDocument,
            int index,
            Func<int>? resolveIndex = null,
            Func<int, string>? getIndent = null)
        {
            _parsedDocument = parsedDocument ?? throw new ArgumentNullException(nameof(parsedDocument));
            int start = index;
            _resolveIndex = resolveIndex ?? (() => start);
            _getIndent = getIndent ?? (_ => string.Empty);

            AutoConnectModel model = AutoConnectBuilder.Build(_parsedDocument, start);
            ModuleName = model.ModuleName;
            InstanceName = model.InstanceName;
            Message = model.Message;

            foreach (AutoConnectPort port in model.Ports)
            {
                _rows.Add(new Row { Port = port, Result = port.CurrentConnection });
            }
        }

        /// <summary>Instantiated module name (the type).</summary>
        public string ModuleName { get; }

        /// <summary>Instance name written in the instantiation.</summary>
        public string InstanceName { get; }

        /// <summary>Why the form is empty, or null when it has rows.</summary>
        public string? Message { get; }

        /// <summary>Number of port rows (0 when the caret was not on an instantiation).</summary>
        public int RowCount => _rows.Count;

        /// <summary>The port row the keyboard is on.</summary>
        public int SelectedIndex => _selected;

        /// <summary>
        /// The connection currently chosen for a port, for tests and for the
        /// host's diagnostics. Null means "leave unconnected".
        /// </summary>
        public string? GetResult(string portName)
        {
            foreach (Row row in _rows)
            {
                if (string.Equals(row.Port.Name, portName, StringComparison.Ordinal))
                {
                    return row.Result;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // IUiController
        // ------------------------------------------------------------------

        /// <inheritdoc/>
        public Ui.UiNode Build()
        {
            Ui.UiStack root = new() { Id = RootNodeId, Gap = 8 };

            root.Children.Add(new Ui.UiText
            {
                Id = "title",
                Text = (ModuleName + " " + InstanceName).Trim(),
                Kind = Ui.UiTextKind.Monospace,
                Style = Ui.UiStyle.Default,
            });

            if (_rows.Count == 0)
            {
                root.Children.Add(new Ui.UiText
                {
                    Id = "empty",
                    Text = Message ?? "no module instantiation at the caret",
                    Kind = Ui.UiTextKind.Muted,
                });
                root.Children.Add(new Ui.UiStack { Horizontal = true, Gap = 8 }.With(
                    new Ui.UiButton
                    {
                        Id = CancelHandler,
                        Label = "Close",
                        OnClick = CancelHandler,
                        Style = Ui.UiStyle.Secondary,
                    }));
                return root;
            }

            root.Children.Add(new Ui.UiText
            {
                Id = "sub",
                Text = "Accept the signal for each port, then Apply.",
                Kind = Ui.UiTextKind.Muted,
            });

            root.Children.Add(BuildHeader());

            Ui.UiStack rows = new() { Id = "rows", Gap = 1 };
            string? lastGroup = null;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];

                // Port groups (the editor's // @group annotations) become comment
                // rows, like the desktop window. They are not selectable, so Up /
                // Down always lands on a port.
                if (!string.IsNullOrEmpty(row.Port.PortGroup)
                    && !string.Equals(row.Port.PortGroup, lastGroup, StringComparison.Ordinal))
                {
                    lastGroup = row.Port.PortGroup;
                    rows.Children.Add(new Ui.UiText
                    {
                        Id = "group:" + i,
                        Text = "// " + row.Port.PortGroup,
                        Kind = Ui.UiTextKind.Muted,
                        Style = Ui.UiStyle.Muted,
                    });
                }

                rows.Children.Add(BuildRow(i, row));
            }
            root.Children.Add(rows);

            root.Children.Add(new Ui.UiText
            {
                Id = "hint",
                Text = "\u2191/\u2193 move  \u00b7  \u2190 / Space accept  \u00b7  "
                     + "\u2192 reject  \u00b7  Enter apply  \u00b7  Esc cancel",
                Kind = Ui.UiTextKind.Muted,
            });

            root.Children.Add(new Ui.UiStack { Horizontal = true, Gap = 8 }.With(
                new Ui.UiButton
                {
                    Id = ApplyHandler,
                    Label = "Apply (Enter)",
                    OnClick = ApplyHandler,
                    Style = Ui.UiStyle.Primary,
                },
                new Ui.UiButton
                {
                    Id = CancelHandler,
                    Label = "Cancel (Esc)",
                    OnClick = CancelHandler,
                    Style = Ui.UiStyle.Secondary,
                }));

            return root;
        }

        /// <inheritdoc/>
        public Ui.UiActionResult Handle(Ui.UiEvent uiEvent)
        {
            if (uiEvent == null) return Ui.UiActionResult.WithTree(Build());
            if (_closed) return Ui.UiActionResult.WithTree(Build());

            try
            {
                return uiEvent.Kind switch
                {
                    "key" => HandleKey(uiEvent.Key),
                    "click" => HandleClick(uiEvent.NodeId),
                    "close" => Close(),
                    _ => Ui.UiActionResult.WithTree(Build()),
                };
            }
            catch (Exception)
            {
                // A server-described form must never take the language server
                // down: an unexpected event simply leaves the tree as it is.
                return Ui.UiActionResult.WithTree(Build());
            }
        }

        // ------------------------------------------------------------------
        // Rendering helpers
        // ------------------------------------------------------------------

        private static Ui.UiNode BuildHeader()
        {
            Ui.UiStack header = new() { Id = "header", Horizontal = true, Gap = 8 };
            header.Children.Add(HeaderCell("Dir", 5));
            header.Children.Add(HeaderCell("Connection (result) \u2192 candidate", 0));
            return header;
        }

        private static Ui.UiText HeaderCell(string text, int _)
            => new() { Text = text, Kind = Ui.UiTextKind.Muted, Style = Ui.UiStyle.Muted };

        private Ui.UiNode BuildRow(int index, Row row)
        {
            AutoConnectPort port = row.Port;
            UiState state = StateOf(row);
            List<string> candidates = (List<string>)port.Candidates;
            string best = candidates.Count > 0 ? candidates[0] : string.Empty;
            string result = row.Result ?? string.Empty;

            // The row reads like the desktop window's ConnectionItem:
            //   .port( <the signal that will be written> )   -> <best candidate>
            // The arrow only appears when the candidate differs from the result,
            // so a settled row does not repeat the same name twice.
            StringBuilder expression = new();
            expression.Append('.').Append(port.Name).Append('(').Append(result).Append(')');
            if (port.KeepsExistingConnection && result.Length > 0)
            {
                // The candidates are whole signal names, so this row keeps the
                // written expression (AAA[2:1], {a, b}, ...). Say so instead of
                // showing an arrow that will not be applied.
                expression.Append(" (kept as written)");
            }
            else if (best.Length > 0 && !string.Equals(best, result, StringComparison.Ordinal))
            {
                expression.Append(" \u2192 ").Append(best);
                if (candidates.Count > 1)
                {
                    expression.Append(" +").Append(candidates.Count - 1);
                }
            }

            Ui.UiStack line = new()
            {
                Id = SelectPrefix + index,
                Horizontal = true,
                Gap = 8,
                State = state,
                Style = index == _selected ? Ui.UiStyle.Selected : Ui.UiStyle.Default,
                OnClick = SelectPrefix + index,
            };

            line.Children.Add(new Ui.UiText
            {
                Id = "marker:" + index,
                Text = index == _selected ? "\u25b6" : string.Empty,
                Kind = Ui.UiTextKind.Muted,
                Style = Ui.UiStyle.Muted,
            });
            line.Children.Add(new Ui.UiText
            {
                Id = "dir:" + index,
                Text = port.Direction,
                Kind = Ui.UiTextKind.Muted,
                Style = Ui.UiStyle.Muted,
            });
            line.Children.Add(new Ui.UiText
            {
                Id = "expr:" + index,
                Text = expression.ToString(),
                Kind = Ui.UiTextKind.Monospace,
                State = state,
            });
            line.Children.Add(new Ui.UiText
            {
                Id = "state:" + index,
                Text = StateGlyph(state),
                State = state,
                Kind = state switch
                {
                    UiState.Accepted => Ui.UiTextKind.Success,
                    UiState.Rejected => Ui.UiTextKind.Error,
                    _ => Ui.UiTextKind.Muted,
                },
            });
            line.Children.Add(new Ui.UiButton
            {
                Id = AcceptHandler + ":" + index,
                Label = "\u2713",
                OnClick = AcceptHandler + ":" + index,
                Tooltip = "Accept (Left / Space)",
                Enabled = candidates.Count > 0 || port.KeepsExistingConnection,
            });
            line.Children.Add(new Ui.UiButton
            {
                Id = RejectHandler + ":" + index,
                Label = "\u2717",
                OnClick = RejectHandler + ":" + index,
                Tooltip = "Reject (Right)",
            });

            return line;
        }

        /// <summary>
        /// The glyph for a row state. Purely presentational, but kept next to the
        /// state itself so the two hosts cannot disagree.
        /// </summary>
        public static string StateGlyph(UiState state) => state switch
        {
            UiState.Accepted => "\u2713",   // picked a candidate that is not connected yet
            UiState.Kept => "=",            // already connected, nothing to change
            UiState.Rejected => "\u2717",   // the port stays unconnected
            UiState.Empty => "\u00b7",      // no connection and no candidate
            _ => string.Empty,
        };

        /// <summary>
        /// The state of a row: the decision the webview used to derive in
        /// <c>stateOf()</c>.
        /// </summary>
        public static UiState StateOf(string? currentConnection, string? result)
        {
            if (result == null) return string.IsNullOrEmpty(currentConnection) ? UiState.Empty : UiState.Rejected;
            if (!string.IsNullOrEmpty(currentConnection)
                && string.Equals(currentConnection, result, StringComparison.Ordinal))
            {
                return UiState.Kept;
            }
            return UiState.Accepted;
        }

        private UiState StateOf(Row row) => StateOf(row.Port.CurrentConnection, row.Result);

        // ------------------------------------------------------------------
        // Interaction
        // ------------------------------------------------------------------

        private Ui.UiActionResult HandleKey(string? key)
        {
            switch (key)
            {
                case "ArrowDown":
                    return Move(1);
                case "ArrowUp":
                    return Move(-1);
                case "ArrowLeft":
                case " ":
                case "Spacebar":
                    return Accept(_selected);
                case "ArrowRight":
                    return Reject(_selected);
                case "Enter":
                    return Apply();
                case "Escape":
                    return Close();
                default:
                    return Ui.UiActionResult.WithTree(Build());
            }
        }

        private Ui.UiActionResult HandleClick(string? nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return Ui.UiActionResult.WithTree(Build());

            if (nodeId.StartsWith(SelectPrefix, StringComparison.Ordinal))
            {
                if (int.TryParse(nodeId.AsSpan(SelectPrefix.Length), out int index))
                {
                    return Select(index);
                }
                return Ui.UiActionResult.WithTree(Build());
            }

            switch (nodeId)
            {
                case ApplyHandler:
                    return Apply();
                case CancelHandler:
                    return Close();
            }

            // Row buttons carry their row index: "accept:3" / "reject:3".
            int separator = nodeId.LastIndexOf(':');
            if (separator > 0 && int.TryParse(nodeId.AsSpan(separator + 1), out int rowIndex))
            {
                string handler = nodeId.Substring(0, separator);
                if (handler == AcceptHandler) return Accept(rowIndex);
                if (handler == RejectHandler) return Reject(rowIndex);
            }

            return Ui.UiActionResult.WithTree(Build());
        }

        private Ui.UiActionResult Move(int delta)
        {
            int next = _selected + delta;
            // Clamped at both ends, like the desktop moveUpWard / moveDownWard.
            if (next >= 0 && next < _rows.Count) _selected = next;
            return Ui.UiActionResult.WithTree(Build());
        }

        private Ui.UiActionResult Select(int index)
        {
            if (index >= 0 && index < _rows.Count) _selected = index;
            return Ui.UiActionResult.WithTree(Build());
        }

        private Ui.UiActionResult Accept(int index)
        {
            if (index < 0 || index >= _rows.Count) return Ui.UiActionResult.WithTree(Build());
            Row row = _rows[index];

            if (row.Port.KeepsExistingConnection)
            {
                // The candidates are whole signal names; "accept" on a row that
                // keeps an expression must not replace the select.
                row.Result = row.Port.CurrentConnection;
            }
            else if (row.Port.Candidates.Count > 0)
            {
                row.Result = row.Port.Candidates[0];
            }
            // With no candidate the row keeps its current state (the desktop
            // ConnectionItem.Accept() does the same).

            return AdvanceAndRender(index);
        }

        private Ui.UiActionResult Reject(int index)
        {
            if (index < 0 || index >= _rows.Count) return Ui.UiActionResult.WithTree(Build());
            _rows[index].Result = null;
            return AdvanceAndRender(index);
        }

        /// <summary>
        /// Moves to the next row after a per-row decision (the desktop window's
        /// <c>moveDownWard()</c> after accept / reject).
        /// </summary>
        private Ui.UiActionResult AdvanceAndRender(int index)
        {
            if (index == _selected && _selected < _rows.Count - 1) _selected++;
            return Ui.UiActionResult.WithTree(Build());
        }

        private Ui.UiActionResult Apply()
        {
            if (_rows.Count == 0) return Close();

            int index = _resolveIndex();
            if (index < 0)
            {
                return Ui.UiActionResult.WithTree(BuildWithMessage(
                    "the instantiation is no longer at the caret; reopen the form"));
            }

            Dictionary<string, string?> selections = new(StringComparer.Ordinal);
            foreach (Row row in _rows)
            {
                selections[row.Port.Name] = row.Result;
            }

            string indent = _getIndent(index);
            string? replacement = AutoConnectBuilder.Apply(_parsedDocument, index, selections, indent);
            if (replacement == null)
            {
                return Ui.UiActionResult.WithTree(BuildWithMessage("the instantiation could not be rebuilt"));
            }

            if (!AutoConnectBuilder.TryGetInstantiationRange(_parsedDocument, index, out int start, out int end))
            {
                return Ui.UiActionResult.WithTree(BuildWithMessage("the instantiation could not be located"));
            }

            _closed = true;
            Ui.UiActionResult result = Ui.UiActionResult.Close();
            result.HostActions.Insert(0, new Ui.HostAction
            {
                Kind = "applyTextEdits",
                Edits = new List<Ui.HostTextEdit>
                {
                    new() { Start = start, End = end, NewText = replacement },
                },
            });
            return result;
        }

        private Ui.UiActionResult Close()
        {
            _closed = true;
            return Ui.UiActionResult.Close();
        }

        private Ui.UiNode BuildWithMessage(string message)
        {
            Ui.UiNode tree = Build();
            if (tree is Ui.UiStack stack)
            {
                stack.Children.Insert(0, new Ui.UiText
                {
                    Id = "error",
                    Text = message,
                    Kind = Ui.UiTextKind.Error,
                });
            }
            return tree;
        }
    }

    /// <summary>Small helpers so the tree construction stays readable.</summary>
    internal static class UiStackExtensions
    {
        /// <summary>Adds children and returns the stack (fluent construction).</summary>
        public static UiStack With(this UiStack stack, params UiNode[] children)
        {
            foreach (UiNode child in children) stack.Children.Add(child);
            return stack;
        }
    }
}
