using System;
using System.Collections.Generic;
using System.Text;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// A "one row per value, accept / reject / apply" form, built from
    /// <see cref="UiItem"/>s.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this exists.</b> Auto-connect, the port-connection form and the
    /// Connection Check list all show the same rows with the same keys and the
    /// same states. That is one <b>presentation</b>, so it is written once here;
    /// each tool supplies its own rows and its own meaning for "apply" /
    /// "activate" and gets the layout, the keyboard model and the wire shape for
    /// free.
    /// </para>
    /// <para>
    /// <b>It is a <see cref="UiForm"/>, not a node builder.</b> A form used to be
    /// emitted as <see cref="UiNode"/>s by hand and a click recovered its meaning
    /// from an id string (<c>"accept:3"</c> → split on <c>':'</c> →
    /// <c>int.TryParse</c> → call a method). Both halves described the same
    /// structure, so every state change meant writing the shape again. Here the
    /// structure IS the state: a row item closes over its own index.
    /// </para>
    /// <para>
    /// <b>Ids are still explicit.</b> <c>select:1</c> / <c>accept:1</c> /
    /// <c>apply</c> / <c>cancel</c> are kept on the items because they are the
    /// client's identity for a node (a host, a test or a stylesheet may key off
    /// them). Keeping them makes this a refactor of the server, not a change to
    /// the protocol.
    /// </para>
    /// <para>
    /// <b>Nothing here decides anything about a tool.</b> Which rows a tool has and
    /// what "accept" writes are the tool's (<see cref="UiSelectionModel"/> holds
    /// the rules); this type only lays them out and routes events.
    /// </para>
    /// <para>
    /// <b>It is an <see cref="IUiController"/>.</b> <c>rtl/ui/open</c> hands the
    /// host a controller, and a form is one: <see cref="Build"/> and
    /// <see cref="Handle"/> are the whole contract, so no adapter is needed and the
    /// wire shape is unchanged.
    /// </para>
    /// </remarks>
    public sealed class UiSelectionView : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = UiForm.RootNodeId;

        private const string AcceptHandler = "accept";
        private const string RejectHandler = "reject";
        private const string ApplyHandler = "apply";
        private const string CancelHandler = "cancel";
        private const string SelectPrefix = "select:";

        private readonly UiSelectionModel _model;

        /// <summary>
        /// The row items of the form currently rendered, so the keyboard focus can
        /// be put back on the selected row after every rebuild.
        /// </summary>
        private readonly List<UiItem> _rowItems = new();

        /// <summary>The form the client is currently showing.</summary>
        private UiForm? _rendered;

        /// <summary>What the most recent handler asked the host to do.</summary>
        private HostAction[]? _lastActions;

        /// <summary>Builds the view over <paramref name="model"/>.</summary>
        public UiSelectionView(UiSelectionModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
        }

        /// <summary>Heading (the module + instance, or whatever the form is about).</summary>
        public string Title { get; set; } = "";

        /// <summary>One line of instructions under the heading.</summary>
        public string? Subtitle { get; set; }

        /// <summary>Text shown instead of the rows when there are none.</summary>
        public string? EmptyMessage { get; set; }

        /// <summary>Caption of the apply button.</summary>
        public string ApplyLabel { get; set; } = "Apply (Enter)";

        /// <summary>Caption of the cancel button.</summary>
        public string CancelLabel { get; set; } = "Cancel (Esc)";

        /// <summary>
        /// Builds the replacement for the target from the chosen values, or null
        /// when the text cannot be rebuilt.
        /// </summary>
        public Func<int, IReadOnlyDictionary<string, string?>, UiSelectionApplyResult?>? Apply { get; set; }

        /// <summary>
        /// Returns the current document offset of the target, or a negative value
        /// when it is gone. Null keeps the offset the form was built at.
        /// </summary>
        public Func<int>? ResolveIndex { get; set; }

        /// <summary>Reported when the target moved away.</summary>
        public string StaleMessage { get; set; } = "the target is no longer at the caret; reopen the form";

        /// <summary>
        /// What activating a row does. Setting it makes this a <b>navigation
        /// list</b>: rows are destinations, so no accept / reject / apply controls
        /// are drawn and Enter / click performs the row's operations.
        /// </summary>
        public Func<int, string, IReadOnlyList<HostAction>>? Activate { get; set; }

        /// <summary>
        /// Renders a row's own text, or null for the port shape
        /// (<c>.port(value) → candidate</c>).
        /// </summary>
        public Func<UiSelectionRow, string?, string>? RenderRow { get; set; }

        /// <summary>
        /// Renders a row's own text with the parser's colours, or null for the
        /// plain <see cref="RenderRow"/> text. <see cref="RichRow"/> wins when
        /// both are set: colour is strictly more information than a string.
        /// </summary>
        public Func<UiSelectionRow, UiNode?>? RichRow { get; set; }

        /// <summary>
        /// A message to show above the rows (why an apply did not happen). Cleared
        /// at the start of every event, so a stale complaint cannot outlive the
        /// state it described.
        /// </summary>
        public string? Error { get; private set; }

        /// <summary>True once the panel was closed (by the user or by an apply).</summary>
        public bool IsClosed { get; private set; }

        /// <summary>Number of rows (0 when there is nothing to decide).</summary>
        public int RowCount => _model.Count;

        /// <summary>The row the keyboard is on.</summary>
        public int SelectedIndex => _model.SelectedIndex;

        /// <summary>
        /// The value currently chosen for the row with <paramref name="key"/>, for
        /// tests and for a host's diagnostics.
        /// </summary>
        public string? GetResult(string key) => _model.GetResult(key);

        /// <summary>The model behind the view.</summary>
        public UiSelectionModel Model => _model;

        /// <summary>Closes the panel (the next <see cref="Handle"/> reports it).</summary>
        public void Close()
        {
            IsClosed = true;
            _rendered?.Close();
        }

        // ------------------------------------------------------------------
        // Building
        // ------------------------------------------------------------------

        /// <summary>The tree to render, built fresh from the current state.</summary>
        public UiNode Build()
        {
            _rendered = BuildForm();
            return _rendered.Build();
        }

        /// <summary>
        /// The whole form as items: the heading, the rows and the buttons.
        /// </summary>
        /// <remarks>
        /// Every handler closes over the index (or nothing at all) it needs, which
        /// is what removes the id parsing: the row that was clicked IS the row the
        /// handler acts on.
        /// </remarks>
        public UiForm BuildForm()
        {
            _rowItems.Clear();

            bool isNavigationList = Activate != null;

            UiForm form = new()
            {
                Title = Title,
                Subtitle = _model.Count == 0 ? null : Subtitle,
                KeyDown = OnKeyDown,
                // The client can close the panel itself; the form must then report
                // it, so the session is dropped and no tree is sent for a panel
                // that is about to be disposed.
                Closed = () => IsClosed = true,
            };

            if (!string.IsNullOrEmpty(Error))
            {
                form.Add(new UiLabel
                {
                    Id = "error",
                    Text = Error!,
                    Kind = UiTextKind.Error,
                });
            }

            // A form with no rows is explained instead of listed: the heading alone
            // does not say why it is empty.
            if (_model.Count == 0)
            {
                form.Add(new UiLabel
                {
                    Id = "empty",
                    Text = EmptyMessage ?? "nothing to decide here",
                    Kind = UiTextKind.Muted,
                });

                UiPanel onlyCancel = form.Add(new UiPanel { Horizontal = true, Gap = 8 });
                onlyCancel.Items.Add(new UiButtonItem
                {
                    Id = CancelHandler,
                    Label = "Close",
                    Style = UiStyle.Secondary,
                    Clicked = _ => Close(),
                });
                return form;
            }

            form.Add(BuildHeader(isNavigationList));

            UiPanel rows = form.Add(new UiPanel { Id = "rows", Gap = 1 });
            string? lastGroup = null;
            for (int i = 0; i < _model.Count; i++)
            {
                UiSelectionRow row = _model[i];

                // Group annotations become comment rows, like the desktop window.
                // They are not focusable, so Up / Down always lands on a value.
                if (!string.IsNullOrEmpty(row.Group)
                    && !string.Equals(row.Group, lastGroup, StringComparison.Ordinal))
                {
                    lastGroup = row.Group;
                    rows.Items.Add(new UiLabel
                    {
                        Id = "group:" + i,
                        Text = "// " + row.Group,
                        Kind = UiTextKind.Muted,
                        Style = UiStyle.Muted,
                    });
                }

                UiItem line = BuildRow(i, row, isNavigationList);
                rows.Items.Add(line);
                _rowItems.Add(line);
            }

            // The hint describes what the form actually does: a navigation list is
            // entered / clicked rather than applied.
            form.Add(new UiLabel
            {
                Id = "hint",
                Text = isNavigationList
                    ? "\u2191/\u2193 move  \u00b7  Enter or click to go there  \u00b7  Esc close"
                    : "\u2191/\u2193 move  \u00b7  \u2190 / Space accept  \u00b7  "
                      + "\u2192 reject  \u00b7  Enter apply  \u00b7  Esc cancel",
                Kind = UiTextKind.Muted,
            });

            UiPanel buttons = form.Add(new UiPanel { Horizontal = true, Gap = 8 });
            // No apply button on a navigation list: there is nothing to write.
            if (!isNavigationList)
            {
                buttons.Items.Add(new UiButtonItem
                {
                    Id = ApplyHandler,
                    Label = ApplyLabel,
                    Style = UiStyle.Primary,
                    Clicked = _ => ApplyForm(),
                });
            }
            buttons.Items.Add(new UiButtonItem
            {
                Id = CancelHandler,
                Label = isNavigationList ? "Close (Esc)" : CancelLabel,
                Style = UiStyle.Secondary,
                Clicked = _ => Close(),
            });

            // The keyboard acts on the selected row, so that is where the focus
            // goes: a key is routed to the focused item first and only then to the
            // form's own handler.
            int selected = _model.SelectedIndex;
            if (selected >= 0 && selected < _rowItems.Count) form.Focused = _rowItems[selected];

            return form;
        }

        private static UiItem BuildHeader(bool isNavigationList)
        {
            UiPanel header = new() { Id = "header", Horizontal = true, Gap = 8 };
            // A navigation list has no direction column: its rows are places in the
            // design, so the port-form headings would read wrong.
            if (!isNavigationList)
            {
                header.Items.Add(new UiLabel
                {
                    Text = "Dir",
                    Kind = UiTextKind.Muted,
                    Style = UiStyle.Muted,
                });
            }
            header.Items.Add(new UiLabel
            {
                Text = isNavigationList ? "Where" : "Value (result) \u2192 candidate",
                Kind = UiTextKind.Muted,
                Style = UiStyle.Muted,
            });
            return header;
        }

        /// <summary>One row, as a clickable line of items.</summary>
        private UiItem BuildRow(int index, UiSelectionRow source, bool isNavigationList)
        {
            // A navigation row has NO decision state: `StateOf` compares "what is
            // written" with "what will be written", which only a row that WRITES
            // something can answer, so a Connection Check destination came out
            // `Empty` - a decision it never made.
            UiState state = isNavigationList
                ? UiState.None
                : UiSelectionModel.StateOf(source.CurrentValue, _model.ResultAt(index));
            string best = source.Candidates.Count > 0 ? source.Candidates[0] : string.Empty;
            string result = _model.ResultAt(index) ?? string.Empty;

            UiPanel line = new()
            {
                Id = SelectPrefix + index,
                Horizontal = true,
                Gap = 8,
                State = state,
                Style = index == _model.SelectedIndex ? UiStyle.Selected : UiStyle.Default,
                // A row takes the keyboard focus, so the key that decides it is
                // routed to the row the user is looking at.
                Focusable = true,
                Clicked = _ => OnRowClicked(index),
            };

            line.Items.Add(new UiLabel
            {
                Id = "marker:" + index,
                Text = index == _model.SelectedIndex ? "\u25b6" : string.Empty,
                Kind = UiTextKind.Muted,
                Style = UiStyle.Muted,
            });

            if (!isNavigationList)
            {
                line.Items.Add(new UiLabel
                {
                    Id = "dir:" + index,
                    Text = source.Direction ?? string.Empty,
                    Kind = UiTextKind.Muted,
                    Style = UiStyle.Muted,
                });
            }

            line.Items.Add(BuildExpression(index, source, _model.ResultAt(index), result, best, state));

            // A navigation list has no per-row decision, so it shows neither the
            // accept / reject buttons nor a state glyph: the row IS the action.
            if (!isNavigationList)
            {
                line.Items.Add(new UiLabel
                {
                    Id = "state:" + index,
                    Text = UiSelectionModel.Glyph(state),
                    State = state,
                    Kind = state switch
                    {
                        UiState.Accepted => UiTextKind.Success,
                        UiState.Rejected => UiTextKind.Error,
                        _ => UiTextKind.Muted,
                    },
                });
                line.Items.Add(new UiButtonItem
                {
                    Id = AcceptHandler + ":" + index,
                    Label = "\u2713",
                    Tooltip = "Accept (Left / Space)",
                    Enabled = source.Candidates.Count > 0 || source.KeepsExistingValue,
                    Clicked = _ => Accept(index),
                });
                line.Items.Add(new UiButtonItem
                {
                    Id = RejectHandler + ":" + index,
                    Label = "\u2717",
                    Tooltip = "Reject (Right)",
                    Clicked = _ => Reject(index),
                });
            }

            return line;
        }

        /// <summary>
        /// The expression column of a row.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A form that is a list of PLACES (Connection Check) supplies its own text:
        /// its rows are destinations, not decisions, so the port shape would read
        /// wrong. Otherwise the row reads like the desktop window's
        /// ConnectionItem:
        /// <c>.port( &lt;the value that will be written&gt; )   -> &lt;best candidate&gt;</c>.
        /// </para>
        /// <para>
        /// A row with a parser label renders <c>&lt;label&gt;( &lt;value&gt; ) → ...</c>
        /// in the parser's colours instead of the plain text, and still carries the
        /// value and the candidate: replacing the row's information with just the
        /// label would silently drop the connection the user is deciding about.
        /// </para>
        /// </remarks>
        private UiItem BuildExpression(
            int index, UiSelectionRow source, string? chosen, string result, string best, UiState state)
        {
            // Only a row that OFFERS something is emphasised: bold marks "there is
            // a candidate to pick here", so a row with none stays plain instead of
            // every row shouting at once.
            UiStyle? emphasis = source.Candidates.Count > 0 ? UiStyle.Emphasis : null;

            // A row that can colour its own text wins over the plain string: the
            // colour carries the run boundaries the string cannot, and both hooks
            // describe the same row.
            if (RichRow != null)
            {
                UiNode? rich = RichRow(source);
                if (rich != null)
                {
                    UiItem? item = UiItemImport.FromNode(rich);
                    if (item != null)
                    {
                        item.Id = "expr:" + index;
                        item.State = state;
                        item.Style = emphasis;
                        return item;
                    }
                }
            }

            if (RenderRow != null)
            {
                return new UiLabel
                {
                    Id = "expr:" + index,
                    Text = RenderRow(source, chosen),
                    Kind = UiTextKind.Monospace,
                    State = state,
                    Style = emphasis,
                };
            }

            if (source.RichLabel == null)
            {
                return new UiLabel
                {
                    Id = "expr:" + index,
                    Text = "." + source.Label + "(" + result + ")" + BuildRowSuffix(source, result, best),
                    Kind = UiTextKind.Monospace,
                    State = state,
                    Style = emphasis,
                };
            }

            // The label keeps the parser's own tones (it IS the declaration); the
            // value and the candidate get ValueTone, because both are references to
            // a signal; the punctuation stays muted, because it is the form's own
            // voice and not something the parser resolved.
            UiPanel expression = new()
            {
                Id = "expr:" + index,
                Horizontal = true,
                Gap = 0,
                State = state,
                Style = emphasis,
            };

            UiItem? label = UiItemImport.FromNode(source.RichLabel);
            if (label != null) expression.Items.Add(label);

            expression.Items.Add(MutedLabel("("));
            if (result.Length > 0) expression.Items.Add(TonedLabel(result, source.ValueTone));
            expression.Items.Add(MutedLabel(")"));

            AppendSuffix(expression, BuildRowSuffix(source, result, best), source.ValueTone);
            return expression;
        }

        /// <summary>
        /// The decoration after a row's value (<c>→ candidate</c>,
        /// <c>(kept as written)</c>, <c>+N</c>), or an empty string.
        /// </summary>
        /// <remarks>
        /// One rule, two renderings: the plain row concatenates it, the coloured row
        /// appends it as runs. Keeping it here is what stops the two from saying
        /// different things.
        /// </remarks>
        private static string BuildRowSuffix(UiSelectionRow source, string result, string best)
        {
            // The arrow only appears when the candidate differs from what will be
            // written, so a settled row does not repeat the same name twice.
            if (source.KeepsExistingValue && result.Length > 0)
            {
                return " (kept as written)";
            }

            if (best.Length == 0 || string.Equals(best, result, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            StringBuilder suffix = new();
            suffix.Append(" \u2192 ").Append(best);
            if (source.Candidates.Count > 1)
            {
                suffix.Append(" +").Append(source.Candidates.Count - 1);
            }
            return suffix.ToString();
        }

        /// <summary>
        /// Appends <paramref name="suffix"/> as runs, colouring the candidate name
        /// and leaving the decoration muted.
        /// </summary>
        /// <remarks>
        /// The suffix is built in ONE place (<see cref="BuildRowSuffix"/>) and has
        /// exactly two shapes, so it is split rather than re-derived: everything up
        /// to the arrow is punctuation, the token after it is the candidate, and a
        /// trailing <c>+N</c> is a count.
        /// </remarks>
        private static void AppendSuffix(
            UiPanel expression, string suffix, SystemVerilogCore.Documents.VerilogColorType? valueTone)
        {
            const string Arrow = " \u2192 ";

            if (suffix.Length == 0) return;

            int arrow = suffix.IndexOf(Arrow, StringComparison.Ordinal);
            if (arrow < 0)
            {
                // " (kept as written)": no signal name in it at all.
                expression.Items.Add(MutedLabel(suffix));
                return;
            }

            expression.Items.Add(MutedLabel(suffix.Substring(0, arrow + Arrow.Length)));

            string rest = suffix.Substring(arrow + Arrow.Length);
            int count = rest.IndexOf(" +", StringComparison.Ordinal);
            string candidate = count < 0 ? rest : rest.Substring(0, count);

            expression.Items.Add(TonedLabel(candidate, valueTone));

            if (count >= 0) expression.Items.Add(MutedLabel(rest.Substring(count)));
        }

        private static UiLabel MutedLabel(string text) => new()
        {
            Text = text,
            Kind = UiTextKind.Muted,
            Style = UiStyle.Muted,
            NoWrap = true,
        };

        private static UiLabel TonedLabel(
            string text, SystemVerilogCore.Documents.VerilogColorType? tone) => new()
        {
            Text = text,
            Kind = UiTextKind.Monospace,
            Tone = tone,
            NoWrap = true,
        };

        // ------------------------------------------------------------------
        // Interaction
        // ------------------------------------------------------------------

        /// <summary>
        /// Routes one interaction and returns the tree the client renders next plus
        /// whatever the host must do.
        /// </summary>
        /// <remarks>
        /// Never throws: a server-described form must not be able to take the
        /// language server down. An unexpected event leaves it as it was.
        /// </remarks>
        public UiActionResult Handle(UiEvent uiEvent)
        {
            if (uiEvent == null) return UiActionResult.WithTree(Build());
            if (IsClosed) return UiActionResult.WithTree(Build());

            _lastActions = null;
            Error = null;

            try
            {
                // Dispatch against the form the user is looking at, not a fresh one:
                // a handler would otherwise be looked up in items nobody ever saw.
                _rendered ??= BuildForm();
                _rendered.Handle(uiEvent);
            }
            catch (Exception)
            {
                // Contained on purpose; see the remarks.
            }

            // A closed panel carries no tree: the client is about to dispose it.
            UiActionResult result = IsClosed
                ? UiActionResult.Close()
                : new UiActionResult { Tree = Build() };

            if (_lastActions is { Length: > 0 } actions)
            {
                // Before the close action: the edit is applied, then the panel is
                // disposed.
                result.HostActions.InsertRange(0, actions);
            }
            return result;
        }

        /// <summary>
        /// The keyboard model, in one place.
        /// </summary>
        /// <remarks>
        /// Rows do not consume a key, so every key that no item handled reaches this
        /// handler. That is deliberate: moving the selection and applying are
        /// properties of the FORM, while accepting / rejecting a row is a property
        /// of that row (its buttons carry the same handlers).
        /// </remarks>
        private void OnKeyDown(UiKeyEvent key)
        {
            switch (key.Key)
            {
                case "ArrowDown":
                    _model.Move(1);
                    break;
                case "ArrowUp":
                    _model.Move(-1);
                    break;
                case "ArrowLeft":
                case " ":
                case "Spacebar":
                    Accept(_model.SelectedIndex);
                    break;
                case "ArrowRight":
                    Reject(_model.SelectedIndex);
                    break;
                case "Enter":
                    // A navigation list has nothing to apply, so Enter activates
                    // the row the keyboard is on (the same thing a click does).
                    if (Activate != null) ActivateRow(_model.SelectedIndex);
                    else ApplyForm();
                    break;
                case "Escape":
                    Close();
                    break;
                default:
                    return;
            }
            key.Handled = true;
        }

        /// <summary>
        /// What clicking a row means: a navigation list goes there, a decision form
        /// only moves the marker (its buttons decide the row).
        /// </summary>
        private void OnRowClicked(int index)
        {
            if (Activate != null)
            {
                ActivateRow(index);
                return;
            }
            _model.Select(index);
        }

        /// <summary>
        /// Performs the row's <see cref="Activate"/> operation, or only moves the
        /// marker when the view has none.
        /// </summary>
        /// <remarks>
        /// The form is NOT closed: a navigation list is meant to be used several
        /// times (look at a driver, then at a receiver), so closing on the first
        /// click would make the tool useless. The user closes it with Escape.
        /// </remarks>
        private void ActivateRow(int index)
        {
            if (index < 0 || index >= _model.Count) return;

            _model.Select(index);
            if (Activate == null) return;

            IReadOnlyList<HostAction>? actions;
            try
            {
                actions = Activate(index, _model[index].Key);
            }
            catch (Exception)
            {
                // A caller's activate callback must not take the server down.
                return;
            }

            if (actions == null || actions.Count == 0) return;

            HostAction[] collected = new HostAction[actions.Count];
            for (int i = 0; i < actions.Count; i++) collected[i] = actions[i];
            _lastActions = collected;
        }

        private void Accept(int index)
        {
            _model.Accept(index);
        }

        private void Reject(int index)
        {
            _model.Reject(index);
        }

        private void ApplyForm()
        {
            if (_model.Count == 0)
            {
                Close();
                return;
            }

            if (Apply == null)
            {
                Error = "this form cannot be applied";
                return;
            }

            int index = ResolveIndex?.Invoke() ?? 0;
            if (index < 0)
            {
                Error = StaleMessage;
                return;
            }

            UiSelectionApplyResult? applied;
            try
            {
                applied = Apply(index, _model.Selections());
            }
            catch (Exception)
            {
                // A caller's apply callback must not take the server down.
                applied = null;
            }

            if (applied == null)
            {
                Error = "the text could not be rebuilt";
                return;
            }

            IsClosed = true;
            _lastActions = new[]
            {
                new HostAction
                {
                    Kind = "applyTextEdits",
                    Edits = new List<HostTextEdit>
                    {
                        new() { Start = applied.Start, End = applied.End, NewText = applied.NewText },
                    },
                },
            };
        }
    }
}
