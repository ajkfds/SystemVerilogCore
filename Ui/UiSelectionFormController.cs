using System;
using System.Collections.Generic;
using System.Text;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// One row of a <see cref="UiSelectionForm"/>: a labelled value the user
    /// accepts, rejects, or leaves as written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A row is pure data on purpose. The auto-connect form describes a port
    /// (<c>.clk_i(clk)</c>), the port-connection form describes the same shape for
    /// a different tool, and a host's own form can describe anything at all - the
    /// controller only needs a key, a label, the value that is written today and
    /// the values that could replace it.
    /// </para>
    /// </remarks>
    public sealed class UiSelectionRow
    {
        /// <summary>
        /// Identity of the row inside the form. It is what
        /// <see cref="UiSelectionForm.Apply"/> receives as the dictionary key, so
        /// it must be unique within one form (a port name, a field name, ...).
        /// </summary>
        public string Key { get; init; } = "";

        /// <summary>
        /// Text the row is built from: the form renders
        /// <c>.&lt;Label&gt;(&lt;value&gt;)</c>, which is what both the
        /// auto-connect window and the desktop port form show.
        /// </summary>
        public string Label { get; init; } = "";

        /// <summary>
        /// The same label with the parser's colours, or null to render
        /// <see cref="Label"/> as plain text.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The parser already knows the port is <c>input [7:0] DATA_I</c> and
        /// which part of that is a keyword / a number / a net; this carries that
        /// decision to the form instead of re-deriving it from the text. Build it
        /// with <see cref="Ui.VerilogLabelUi.ToUi"/>.
        /// </para>
        /// <para>
        /// <b>Optional on purpose.</b> A form whose rows are not parser
        /// declarations (Connection Check's destinations) has no label to
        /// colour, and a host that cannot render runs still has
        /// <see cref="Label"/> to fall back on - so this is additive, not a
        /// replacement.
        /// </para>
        /// </remarks>
        public UiNode? RichLabel { get; init; }

        /// <summary>
        /// Palette slot for the row's VALUE (<see cref="CurrentValue"/> and the
        /// candidate written after it), or null for the default foreground.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A connection is a signal reference, so the parser already resolved it
        /// to a net / register / variable - the same colour the editor paints it
        /// with. Without this the value would be the one monochrome piece left in
        /// an otherwise coloured row.
        /// </para>
        /// <para>
        /// <b>Why one tone for both.</b> The candidate is a signal of the
        /// enclosing module and the value is what the instantiation writes; both
        /// are references to a signal, so the row uses one slot rather than a
        /// parallel list of per-candidate colours that could fall out of step
        /// with <see cref="Candidates"/>.
        /// </para>
        /// </remarks>
        public SystemVerilogCore.Documents.VerilogColorType? ValueTone { get; init; }

        /// <summary>
        /// Direction / type shown in its own column (<c>input</c>,
        /// <c>output</c>, ...), or null for a form without that column.
        /// </summary>
        public string? Direction { get; init; }

        /// <summary>
        /// Group name (the editor's <c>// @group</c> annotation). The form prints
        /// a comment row whenever it changes, exactly like the desktop window.
        /// </summary>
        public string? Group { get; init; }

        /// <summary>
        /// The value written today, or null when nothing is written yet.
        /// </summary>
        public string? CurrentValue { get; init; }

        /// <summary>
        /// Values the user may pick from, best match first. The first one is what
        /// "accept" writes.
        /// </summary>
        public IReadOnlyList<string> Candidates { get; init; } = Array.Empty<string>();

        /// <summary>
        /// <c>true</c> when <see cref="CurrentValue"/> is not a plain value the
        /// candidates can reproduce (a bit select <c>AAA[2:1]</c>, a
        /// concatenation, <c>~x</c>, ...).
        /// </summary>
        /// <remarks>
        /// The candidates are whole names, so replacing such a value with
        /// <c>Candidates[0]</c> would silently drop the select. "Accept" on an
        /// untouched row therefore means "keep what is written".
        /// </remarks>
        public bool KeepsExistingValue { get; init; }
    }

    /// <summary>
    /// What applying a <see cref="UiSelectionForm"/> produced: the text that
    /// replaces a document range.
    /// </summary>
    public sealed class UiSelectionApplyResult
    {
        /// <summary>Document offset where the replacement starts.</summary>
        public int Start { get; init; }

        /// <summary>Document offset where the replacement ends (exclusive).</summary>
        public int End { get; init; }

        /// <summary>The text that replaces the range.</summary>
        public string NewText { get; init; } = "";

        /// <summary>
        /// Why the form could not be applied, when the caller can explain it.
        /// Null means "no explanation available" and the controller uses its own
        /// wording.
        /// </summary>
        public string? Message { get; init; }
    }

    /// <summary>
    /// A form described as rows plus one apply callback, rendered by
    /// <see cref="UiSelectionFormController"/>.
    ///
    /// <para>
    /// <b>Why this is not the auto-connect form.</b> The auto-connect form used to
    /// be the only <see cref="IUiController"/> implementation, and its whole
    /// interaction model (accept / reject / keep, arrow keys, the selection) was
    /// written into it. That made the model unusable for any other snippet, so
    /// every new "let the user pick a value per row" tool would have copied it.
    /// This type is that model as data: a caller describes its rows and how to
    /// apply them, and gets the same keyboard behaviour, the same states and the
    /// same wire shape for free.
    /// </para>
    ///
    /// <para>
    /// Nothing here knows about ports, instantiations or the parser, so a host
    /// (the desktop editor, the wrapper's C#, a future snippet) can describe a
    /// form without touching the controller.
    /// </para>
    /// </summary>
    public sealed class UiSelectionForm
    {
        /// <summary>Heading (the module + instance, or whatever the form is about).</summary>
        public string Title { get; init; } = "";

        /// <summary>One line of instructions under the heading.</summary>
        public string? Subtitle { get; init; }

        /// <summary>
        /// Text shown instead of the rows when there are none (why the form is
        /// empty). Null falls back to a generic sentence.
        /// </summary>
        public string? EmptyMessage { get; init; }

        /// <summary>The rows, in display order.</summary>
        public IReadOnlyList<UiSelectionRow> Rows { get; init; } = Array.Empty<UiSelectionRow>();

        /// <summary>Caption of the apply button.</summary>
        public string ApplyLabel { get; init; } = "Apply (Enter)";

        /// <summary>Caption of the cancel button.</summary>
        public string CancelLabel { get; init; } = "Cancel (Esc)";

        /// <summary>
        /// Reported when the form is applied after the document changed so much
        /// that the target is gone.
        /// </summary>
        public string StaleMessage { get; init; } = "the target is no longer at the caret; reopen the form";

        /// <summary>
        /// Builds the replacement for <paramref name="index"/> from the chosen
        /// values, or null when the text cannot be rebuilt.
        /// </summary>
        /// <remarks>
        /// <paramref name="selections"/> maps a <see cref="UiSelectionRow.Key"/> to
        /// the value to write; a key mapped to null / "" means "leave it out".
        /// </remarks>
        public Func<int, IReadOnlyDictionary<string, string?>, UiSelectionApplyResult?>? Apply { get; init; }

        /// <summary>
        /// What activating a row does (click, or Enter on a form that cannot be
        /// applied): the host operations to perform, or null when the row is not
        /// a navigation target.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is what turns the same form into a <b>list you can jump from</b>
        /// (Connection Check: one row per driver / receiver, click to go there)
        /// without a second interaction model. The auto-connect form leaves it
        /// null: its rows are decisions, not destinations.
        /// </para>
        /// <para>
        /// The callback is server-side, so <b>where</b> a row points stays in C#
        /// and the host only performs the operation - the same split as
        /// <see cref="Apply"/> and <see cref="HostAction"/>.
        /// </para>
        /// </remarks>
        public Func<int, string, IReadOnlyList<HostAction>>? Activate { get; init; }

        /// <summary>
        /// Renders a row's own text, or null for the auto-connect shape
        /// (<c>.port(value) → candidate</c>).
        /// </summary>
        /// <remarks>
        /// A port row reads as <c>.clk_i(clk)</c>, but a Connection Check row is
        /// a place in the design (<c>clk</c> assigned on some line), so the form
        /// lets the caller say what its rows look like. The layout, the keyboard
        /// model and the states stay the controller's.
        /// </remarks>
        public Func<UiSelectionRow, string?, string>? RenderRow { get; init; }
    }

    /// <summary>
    /// The generic "one row per value, accept / reject / apply" form.
    ///
    /// <para>
    /// <b>What this reproduces.</b> The desktop editor's
    /// <c>AutoConnectWindow</c> drives its list with the keyboard only (Up / Down
    /// move, Left or Space accept, Right reject, Enter apply, Escape cancel).
    /// That model is implemented once, here, so every host and every tool behaves
    /// identically; the mouse handlers a webview offers are just another way to
    /// fire the same node ids.
    /// </para>
    ///
    /// <para>
    /// <b>Indices.</b> The form keeps the document offset it was opened at and
    /// re-resolves the target on every apply. The document can be edited while
    /// the panel is open, and an offset that no longer lands on the same
    /// construct must not silently rewrite a different one - the controller
    /// reports that instead.
    /// </para>
    /// </summary>
    public sealed class UiSelectionFormController : IUiController
    {
        /// <summary>Node id of the whole-form keyboard sink.</summary>
        public const string RootNodeId = "root";

        private const string AcceptHandler = "accept";
        private const string RejectHandler = "reject";
        private const string ApplyHandler = "apply";
        private const string CancelHandler = "cancel";
        private const string SelectPrefix = "select:";

        private readonly UiSelectionForm _form;
        private readonly Func<int> _resolveIndex;

        private readonly List<Row> _rows = new();
        private int _selected;
        private bool _closed;

        /// <summary>One row: the immutable description plus the chosen value.</summary>
        private sealed class Row
        {
            public UiSelectionRow Row_ { get; init; } = new();

            /// <summary>
            /// The value that will be written for this row. Initialised from the
            /// existing value, exactly like the desktop window's
            /// <c>ConnectionItem.target</c>.
            /// </summary>
            public string? Result { get; set; }
        }

        /// <summary>Builds the controller for <paramref name="form"/>.</summary>
        /// <param name="form">The rows and how to apply them.</param>
        /// <param name="resolveIndex">
        /// Returns the current document offset of the target, or a negative value
        /// when it is gone. Usually the caret position, or the construct's own
        /// start offset. Null keeps the offset the form was built at (which is
        /// only correct for a form that does not edit a document).
        /// </param>
        public UiSelectionFormController(UiSelectionForm form, Func<int>? resolveIndex = null)
        {
            _form = form ?? throw new ArgumentNullException(nameof(form));
            _resolveIndex = resolveIndex ?? (() => 0);

            foreach (UiSelectionRow row in form.Rows)
            {
                _rows.Add(new Row { Row_ = row, Result = row.CurrentValue });
            }
        }

        /// <summary>Number of rows (0 when there is nothing to decide).</summary>
        public int RowCount => _rows.Count;

        /// <summary>The row the keyboard is on.</summary>
        public int SelectedIndex => _selected;

        /// <summary>
        /// The value currently chosen for a row, for tests and for the host's
        /// diagnostics. Null means "leave it out".
        /// </summary>
        public string? GetResult(string key)
        {
            foreach (Row row in _rows)
            {
                if (string.Equals(row.Row_.Key, key, StringComparison.Ordinal))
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
        public UiNode Build()
        {
            UiStack root = new() { Id = RootNodeId, Gap = 8 };

            root.Children.Add(new UiText
            {
                Id = "title",
                Text = _form.Title,
                Kind = UiTextKind.Monospace,
                Style = UiStyle.Default,
            });

            if (_rows.Count == 0)
            {
                root.Children.Add(new UiText
                {
                    Id = "empty",
                    Text = _form.EmptyMessage ?? "nothing to decide here",
                    Kind = UiTextKind.Muted,
                });

                UiStack onlyCancel = new() { Horizontal = true, Gap = 8 };
                onlyCancel.Children.Add(new UiButton
                {
                    Id = CancelHandler,
                    Label = "Close",
                    OnClick = CancelHandler,
                    Style = UiStyle.Secondary,
                });
                root.Children.Add(onlyCancel);
                return root;
            }

            if (!string.IsNullOrEmpty(_form.Subtitle))
            {
                root.Children.Add(new UiText
                {
                    Id = "sub",
                    Text = _form.Subtitle!,
                    Kind = UiTextKind.Muted,
                });
            }

            root.Children.Add(BuildHeader(_form.Activate != null));

            UiStack rows = new() { Id = "rows", Gap = 1 };
            string? lastGroup = null;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];

                // Group annotations become comment rows, like the desktop window.
                // They are not selectable, so Up / Down always lands on a value.
                if (!string.IsNullOrEmpty(row.Row_.Group)
                    && !string.Equals(row.Row_.Group, lastGroup, StringComparison.Ordinal))
                {
                    lastGroup = row.Row_.Group;
                    rows.Children.Add(new UiText
                    {
                        Id = "group:" + i,
                        Text = "// " + row.Row_.Group,
                        Kind = UiTextKind.Muted,
                        Style = UiStyle.Muted,
                    });
                }

                rows.Children.Add(BuildRow(i, row));
            }
            root.Children.Add(rows);

            // The hint describes what the form actually does: a navigation list
            // is entered / clicked rather than applied.
            root.Children.Add(new UiText
            {
                Id = "hint",
                Text = _form.Activate != null
                    ? "\u2191/\u2193 move  \u00b7  Enter or click to go there  \u00b7  Esc close"
                    : "\u2191/\u2193 move  \u00b7  \u2190 / Space accept  \u00b7  "
                      + "\u2192 reject  \u00b7  Enter apply  \u00b7  Esc cancel",
                Kind = UiTextKind.Muted,
            });

            UiStack buttons = new() { Horizontal = true, Gap = 8 };
            // No apply button on a navigation list: there is nothing to write.
            if (_form.Activate == null)
            {
                buttons.Children.Add(new UiButton
                {
                    Id = ApplyHandler,
                    Label = _form.ApplyLabel,
                    OnClick = ApplyHandler,
                    Style = UiStyle.Primary,
                });
            }
            buttons.Children.Add(new UiButton
            {
                Id = CancelHandler,
                Label = _form.Activate != null ? "Close (Esc)" : _form.CancelLabel,
                OnClick = CancelHandler,
                Style = UiStyle.Secondary,
            });
            root.Children.Add(buttons);

            return root;
        }

        /// <inheritdoc/>
        public UiActionResult Handle(UiEvent uiEvent)
        {
            if (uiEvent == null) return UiActionResult.WithTree(Build());
            if (_closed) return UiActionResult.WithTree(Build());

            try
            {
                return uiEvent.Kind switch
                {
                    "key" => HandleKey(uiEvent.Key),
                    "click" => HandleClick(uiEvent.NodeId),
                    "close" => Close(),
                    _ => UiActionResult.WithTree(Build()),
                };
            }
            catch (Exception)
            {
                // A server-described form must never take the language server
                // down: an unexpected event simply leaves the tree as it is.
                return UiActionResult.WithTree(Build());
            }
        }

        // ------------------------------------------------------------------
        // Rendering helpers
        // ------------------------------------------------------------------

        private static UiNode BuildHeader(bool isNavigationList)
        {
            UiStack header = new() { Id = "header", Horizontal = true, Gap = 8 };
            // A navigation list has no direction column: its rows are places in
            // the design, so the port-form headings would read wrong.
            if (!isNavigationList)
            {
                header.Children.Add(new UiText
                {
                    Text = "Dir",
                    Kind = UiTextKind.Muted,
                    Style = UiStyle.Muted,
                });
            }
            header.Children.Add(new UiText
            {
                Text = isNavigationList ? "Where" : "Value (result) \u2192 candidate",
                Kind = UiTextKind.Muted,
                Style = UiStyle.Muted,
            });
            return header;
        }

        private UiNode BuildRow(int index, Row row)
        {
            UiSelectionRow source = row.Row_;
            UiState state = StateOf(source.CurrentValue, row.Result);
            string best = source.Candidates.Count > 0 ? source.Candidates[0] : string.Empty;
            string result = row.Result ?? string.Empty;

            // The row reads like the desktop window's ConnectionItem:
            //   .port( <the value that will be written> )   -> <best candidate>
            // The arrow only appears when the candidate differs from the result,
            // so a settled row does not repeat the same name twice.
            //
            // A form that is a list of PLACES (Connection Check) supplies its own
            // text: its rows are destinations, not decisions, so the port shape
            // would read wrong.
            string expressionText;
            // The parser-coloured form of the row, when the caller supplied a
            // label. It REPLACES the plain text for the expression column, so the
            // row shows `input [7:0] DATA_I` the way the editor's hover does
            // instead of a monochrome port name - with the value it writes, in the
            // same colours.
            UiNode? richExpression = null;
            if (_form.RenderRow != null)
            {
                expressionText = _form.RenderRow(source, row.Result);
            }
            else if (source.RichLabel != null)
            {
                expressionText = string.Empty;
                richExpression = BuildRichExpression(source, result, best, state, index);
            }
            else
            {
                // ONE rule for the trailing decoration, used by both paths, so a
                // coloured row and a plain row can never say different things.
                string suffix = BuildRowSuffix(source, result, best);
                expressionText = "." + source.Label + "(" + result + ")" + suffix;
            }

            UiStack line = new()
            {
                Id = SelectPrefix + index,
                Horizontal = true,
                Gap = 8,
                State = state,
                Style = index == _selected ? UiStyle.Selected : UiStyle.Default,
                OnClick = SelectPrefix + index,
            };

            line.Children.Add(new UiText
            {
                Id = "marker:" + index,
                Text = index == _selected ? "\u25b6" : string.Empty,
                Kind = UiTextKind.Muted,
                Style = UiStyle.Muted,
            });
            if (_form.Activate == null)
            {
                line.Children.Add(new UiText
                {
                    Id = "dir:" + index,
                    Text = source.Direction ?? string.Empty,
                    Kind = UiTextKind.Muted,
                    Style = UiStyle.Muted,
                });
            }
            if (richExpression != null)
            {
                line.Children.Add(richExpression);
            }
            else
            {
                line.Children.Add(new UiText
                {
                    Id = "expr:" + index,
                    Text = expressionText,
                    Kind = UiTextKind.Monospace,
                    State = state,
                });
            }
            // A navigation list has no per-row decision, so it shows neither the
            // accept / reject buttons nor a state glyph: the row IS the action.
            if (_form.Activate == null)
            {
                line.Children.Add(new UiText
                {
                    Id = "state:" + index,
                    Text = StateGlyph(state),
                    State = state,
                    Kind = state switch
                    {
                        UiState.Accepted => UiTextKind.Success,
                        UiState.Rejected => UiTextKind.Error,
                        _ => UiTextKind.Muted,
                    },
                });
                line.Children.Add(new UiButton
                {
                    Id = AcceptHandler + ":" + index,
                    Label = "\u2713",
                    OnClick = AcceptHandler + ":" + index,
                    Tooltip = "Accept (Left / Space)",
                    Enabled = source.Candidates.Count > 0 || source.KeepsExistingValue,
                });
                line.Children.Add(new UiButton
                {
                    Id = RejectHandler + ":" + index,
                    Label = "\u2717",
                    OnClick = RejectHandler + ":" + index,
                    Tooltip = "Reject (Right)",
                });
            }

            return line;
        }

        /// <summary>
        /// The decoration after a row's value (<c>→ candidate</c>,
        /// <c>(kept as written)</c>, <c>+N</c>), or an empty string.
        /// </summary>
        /// <remarks>
        /// One rule, two renderings: the plain row concatenates it, the coloured
        /// row appends it as a muted run. Keeping it here is what stops the two
        /// from saying different things.
        /// </remarks>
        private static string BuildRowSuffix(
            UiSelectionRow source, string result, string best)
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
        /// The whole expression column as coloured runs:
        /// <c>&lt;label&gt;( &lt;value&gt; ) → &lt;candidate&gt;</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>The value is never dropped.</b> The coloured form replaces the
        /// PLAIN TEXT of the row, not the row's information, so it has to carry
        /// what the plain form carried: which port, what is written now, and what
        /// accepting would change it to. Rendering only the label would silently
        /// lose the connection the user is deciding about.
        /// </para>
        /// <para>
        /// <b>Which run gets which colour.</b> The label keeps the parser's own
        /// tones (it IS the declaration). The value and the candidate get
        /// <see cref="UiSelectionRow.ValueTone"/>, because both are references to
        /// a signal. The punctuation and the decoration stay muted: they are the
        /// form's own voice, not something the parser resolved.
        /// </para>
        /// <para>
        /// The id and the state go on the OUTERMOST node, because that is what
        /// the renderer fires an event for and what it colours by state. Nothing
        /// here mutates the caller's label node: it is reused on every rebuild.
        /// </para>
        /// </remarks>
        private static UiNode BuildRichExpression(
            UiSelectionRow source, string result, string best, UiState state, int index)
        {
            UiStack row = new()
            {
                Id = "expr:" + index,
                Horizontal = true,
                Gap = 0,
                State = state,
            };

            row.Children.Add(source.RichLabel!);

            // `.port( value )` - the same shape the plain row draws, so the two
            // read identically apart from the colours.
            row.Children.Add(MutedText("("));
            if (result.Length > 0)
            {
                row.Children.Add(TonedText(result, source.ValueTone));
            }
            row.Children.Add(MutedText(")"));

            string suffix = BuildRowSuffix(source, result, best);
            if (suffix.Length > 0)
            {
                // The suffix is " -> best (+N)" / " (kept as written)". Only the
                // candidate NAME is a signal, so it is split out and coloured;
                // the arrow and the count stay muted.
                AppendSuffix(row, suffix, source.ValueTone);
            }
            return row;
        }

        /// <summary>
        /// Appends <paramref name="suffix"/> as runs, colouring the candidate
        /// name and leaving the decoration muted.
        /// </summary>
        /// <remarks>
        /// The suffix is built in ONE place (<see cref="BuildRowSuffix"/>) and has
        /// exactly two shapes, so it is split rather than re-derived: everything
        /// up to the arrow is punctuation, the token after it is the candidate,
        /// and a trailing <c>+N</c> is a count.
        /// </remarks>
        private static void AppendSuffix(
            UiStack row, string suffix, SystemVerilogCore.Documents.VerilogColorType? valueTone)
        {
            const string Arrow = " \u2192 ";

            int arrow = suffix.IndexOf(Arrow, StringComparison.Ordinal);
            if (arrow < 0)
            {
                // " (kept as written)": no signal name in it at all.
                row.Children.Add(MutedText(suffix));
                return;
            }

            row.Children.Add(MutedText(suffix.Substring(0, arrow + Arrow.Length)));

            string rest = suffix.Substring(arrow + Arrow.Length);
            int count = rest.IndexOf(" +", StringComparison.Ordinal);
            string candidate = count < 0 ? rest : rest.Substring(0, count);

            row.Children.Add(TonedText(candidate, valueTone));

            if (count >= 0) row.Children.Add(MutedText(rest.Substring(count)));
        }

        private static UiText MutedText(string text) => new()
        {
            Text = text,
            Kind = UiTextKind.Muted,
            Style = UiStyle.Muted,
            NoWrap = true,
        };

        private static UiText TonedText(
            string text, SystemVerilogCore.Documents.VerilogColorType? tone) => new()
        {
            Text = text,
            Kind = UiTextKind.Monospace,
            Tone = tone,
            NoWrap = true,
        };

        /// <summary>
        /// The glyph for a row state. Purely presentational, but kept next to the
        /// state itself so the two hosts cannot disagree.
        /// </summary>
        public static string StateGlyph(UiState state) => state switch
        {
            UiState.Accepted => "\u2713",   // picked a candidate that is not written yet
            UiState.Kept => "=",            // already written, nothing to change
            UiState.Rejected => "\u2717",   // the row is left out
            UiState.Empty => "\u00b7",      // nothing written and no candidate
            _ => string.Empty,
        };

        /// <summary>
        /// The state of a row: the decision the webview used to derive in
        /// <c>stateOf()</c>.
        /// </summary>
        public static UiState StateOf(string? currentValue, string? result)
        {
            if (result == null) return string.IsNullOrEmpty(currentValue) ? UiState.Empty : UiState.Rejected;
            if (!string.IsNullOrEmpty(currentValue)
                && string.Equals(currentValue, result, StringComparison.Ordinal))
            {
                return UiState.Kept;
            }
            return UiState.Accepted;
        }

        // ------------------------------------------------------------------
        // Interaction
        // ------------------------------------------------------------------

        private UiActionResult HandleKey(string? key)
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
                    // A navigation list has nothing to apply, so Enter activates
                    // the row the keyboard is on (the same thing a click does).
                    if (_form.Activate != null) return ActivateRow(_selected);
                    return Apply();
                case "Escape":
                    return Close();
                default:
                    return UiActionResult.WithTree(Build());
            }
        }

        private UiActionResult HandleClick(string? nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return UiActionResult.WithTree(Build());

            if (nodeId.StartsWith(SelectPrefix, StringComparison.Ordinal))
            {
                if (int.TryParse(nodeId.AsSpan(SelectPrefix.Length), out int index))
                {
                    // A row of a navigation list is also its own action: clicking
                    // a driver / receiver must go there, not only move the
                    // marker. A form without Activate keeps the old meaning
                    // (select the row, then decide it with the buttons).
                    if (_form.Activate != null) return ActivateRow(index);
                    return Select(index);
                }
                return UiActionResult.WithTree(Build());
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

            return UiActionResult.WithTree(Build());
        }

        private UiActionResult Move(int delta)
        {
            int next = _selected + delta;
            // Clamped at both ends, like the desktop moveUpWard / moveDownWard.
            if (next >= 0 && next < _rows.Count) _selected = next;
            return UiActionResult.WithTree(Build());
        }

        private UiActionResult Select(int index)
        {
            if (index >= 0 && index < _rows.Count) _selected = index;
            return UiActionResult.WithTree(Build());
        }

        /// <summary>
        /// Performs the row's <see cref="UiSelectionForm.Activate"/> operation
        /// and re-renders, or just re-renders when the form has none.
        /// </summary>
        /// <remarks>
        /// The form is NOT closed: a navigation list is meant to be used several
        /// times (look at a driver, then at a receiver), so closing on the first
        /// click would make the tool useless. The user closes it with Escape.
        /// </remarks>
        private UiActionResult ActivateRow(int index)
        {
            if (index < 0 || index >= _rows.Count) return UiActionResult.WithTree(Build());

            Row row = _rows[index];
            _selected = index;

            if (_form.Activate == null) return UiActionResult.WithTree(Build());

            IReadOnlyList<HostAction>? actions;
            try
            {
                actions = _form.Activate(index, row.Row_.Key);
            }
            catch (Exception)
            {
                // A caller's activate callback must not take the server down.
                actions = null;
            }

            if (actions == null || actions.Count == 0) return UiActionResult.WithTree(Build());

            UiActionResult result = UiActionResult.WithTree(Build());
            result.HostActions.AddRange(actions);
            return result;
        }

        private UiActionResult Accept(int index)
        {
            if (index < 0 || index >= _rows.Count) return UiActionResult.WithTree(Build());
            Row row = _rows[index];

            if (row.Row_.KeepsExistingValue)
            {
                // The candidates are whole names; "accept" on a row that keeps an
                // expression must not replace the select.
                row.Result = row.Row_.CurrentValue;
            }
            else if (row.Row_.Candidates.Count > 0)
            {
                row.Result = row.Row_.Candidates[0];
            }
            // With no candidate the row keeps its current state (the desktop
            // ConnectionItem.Accept() does the same).

            return AdvanceAndRender(index);
        }

        private UiActionResult Reject(int index)
        {
            if (index < 0 || index >= _rows.Count) return UiActionResult.WithTree(Build());
            _rows[index].Result = null;
            return AdvanceAndRender(index);
        }

        /// <summary>
        /// Moves to the next row after a per-row decision (the desktop window's
        /// <c>moveDownWard()</c> after accept / reject).
        /// </summary>
        private UiActionResult AdvanceAndRender(int index)
        {
            if (index == _selected && _selected < _rows.Count - 1) _selected++;
            return UiActionResult.WithTree(Build());
        }

        private UiActionResult Apply()
        {
            if (_rows.Count == 0) return Close();

            if (_form.Apply == null)
            {
                return UiActionResult.WithTree(BuildWithMessage("this form cannot be applied"));
            }

            int index = _resolveIndex();
            if (index < 0)
            {
                return UiActionResult.WithTree(BuildWithMessage(_form.StaleMessage));
            }

            Dictionary<string, string?> selections = new(StringComparer.Ordinal);
            foreach (Row row in _rows)
            {
                selections[row.Row_.Key] = row.Result;
            }

            UiSelectionApplyResult? applied;
            try
            {
                applied = _form.Apply(index, selections);
            }
            catch (Exception)
            {
                // A caller's apply callback must not take the server down.
                applied = null;
            }

            if (applied == null)
            {
                return UiActionResult.WithTree(BuildWithMessage("the text could not be rebuilt"));
            }

            _closed = true;
            UiActionResult result = UiActionResult.Close();
            result.HostActions.Insert(0, new HostAction
            {
                Kind = "applyTextEdits",
                Edits = new List<HostTextEdit>
                {
                    new() { Start = applied.Start, End = applied.End, NewText = applied.NewText },
                },
            });
            return result;
        }

        private UiActionResult Close()
        {
            _closed = true;
            return UiActionResult.Close();
        }

        private UiNode BuildWithMessage(string message)
        {
            UiNode tree = Build();
            if (tree is UiStack stack)
            {
                stack.Children.Insert(0, new UiText
                {
                    Id = "error",
                    Text = message,
                    Kind = UiTextKind.Error,
                });
            }
            return tree;
        }
    }
}
