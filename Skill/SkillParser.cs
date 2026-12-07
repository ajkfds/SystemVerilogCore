using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Skill
{
    /// <summary>
    /// Scope-aware parser for Cadence SKILL (the <c>.il</c> files an OCEAN script
    /// is written in).
    ///
    /// <para>
    /// <b>What this is.</b> It reads the token stream and records (a) the lexical
    /// scopes and the names bound in them, and (b) the hierarchical identifier
    /// chains. That is exactly what completion needs: "what names are visible
    /// here" and "what does <c>I0</c> in <c>I0.</c> refer to".
    /// </para>
    ///
    /// <para>
    /// <b>What this is not.</b> No evaluation, no type checking, no Virtuoso API
    /// knowledge. A call such as <c>dbGetInstByName("I0")</c> is recorded as a
    /// binding whose <see cref="SkillBinding.ValueText"/> is that call - the
    /// parser keeps the text but does not interpret it. Interpretation belongs to
    /// the stage that knows which netlist instance the variable stands for, and
    /// that knowledge is data, not code.
    /// </para>
    ///
    /// <para>
    /// <b>Error tolerance.</b> Half-typed code is the normal input for an editor,
    /// so nothing here throws on malformed input. An unbalanced <c>)</c> ends the
    /// current form early; an unclosed <c>(</c> runs to end of file. The scopes
    /// that were recognised before the problem are still returned, because a
    /// completion request in the middle of a half-written form still has to
    /// answer.
    /// </para>
    /// </summary>
    public static class SkillParser
    {
        /// <summary>
        /// Tokenizes and parses <paramref name="text"/>.
        /// </summary>
        public static SkillDocument Parse(string? text)
        {
            IReadOnlyList<SkillToken> tokens = SkillLexer.Tokenize(text);
            Parser parser = new(tokens, text ?? string.Empty);
            return parser.Run();
        }

        /// <summary>
        /// The identifier chain immediately before <paramref name="index"/>, or
        /// null when the caret is not on a chain.
        ///
        /// <para>
        /// This is the completion entry point: <c>I0.</c> yields
        /// <c>["I0"]</c>, <c>I0.I1.</c> yields <c>["I0","I1"]</c>, and a caret in
        /// the middle of a bare word yields <c>[]</c> (nothing hierarchical) so the
        /// caller can offer the names visible at that point instead.
        /// </para>
        /// </summary>
        /// <param name="document">The parsed document.</param>
        /// <param name="index">Caret offset.</param>
        public static IReadOnlyList<string>? FindChainAt(SkillDocument document, int index)
        {
            if (document == null) return null;
            return SkillChainReader.FindChainAt(document.Tokens, index);
        }

        /// <summary>
        /// The prefix of the word being typed at <paramref name="index"/> (empty
        /// when the caret is not on a word). A host filters candidates by it.
        /// </summary>
        public static string WordPrefixAt(SkillDocument document, int index)
        {
            if (document == null) return string.Empty;
            return SkillChainReader.WordPrefixAt(document.Tokens, index);
        }

        /// <summary>One parse pass over a token list.</summary>
        private sealed class Parser
        {
            private readonly IReadOnlyList<SkillToken> _tokens;
            private readonly string _text;
            private readonly int _length;
            private readonly List<SkillReference> _references = new();
            private int _position;

            public Parser(IReadOnlyList<SkillToken> tokens, string text)
            {
                _tokens = tokens;
                _text = text ?? string.Empty;
                _length = _text.Length;
            }

            public SkillDocument Run()
            {
                SkillScope root = new(SkillScopeKind.File, null, 0, _length);
                ParseForms(root, 0);
                return new SkillDocument(_tokens, root, _references);
            }

            private SkillToken Current => _tokens[Math.Min(_position, _tokens.Count - 1)];

            private bool AtEnd => Current.Kind == SkillTokenKind.End;

            private void Advance()
            {
                if (_position < _tokens.Count - 1) _position++;
            }

            /// <summary>
            /// Parses forms until end of input or, when <paramref name="stopAtClose"/>
            /// is set, until the <c>)</c> that closes the enclosing list.
            /// </summary>
            /// <returns>True when the list was closed; false at end of input.</returns>
            private bool ParseForms(SkillScope scope, int depth)
            {
                while (!AtEnd)
                {
                    SkillToken token = Current;

                    if (token.Kind == SkillTokenKind.Comment)
                    {
                        Advance();
                        continue;
                    }

                    if (token.Kind == SkillTokenKind.CloseParen)
                    {
                        // The caller consumes it; an unmatched one is simply skipped
                        // so a stray `)` cannot stall the loop.
                        return true;
                    }

                    if (token.Kind == SkillTokenKind.OpenParen)
                    {
                        ParseList(scope, depth);
                        continue;
                    }

                    if (token.Kind == SkillTokenKind.Quote)
                    {
                        // `'foo` - the quoted symbol is data, not a reference.
                        Advance();
                        if (!AtEnd && Current.Kind != SkillTokenKind.CloseParen) Advance();
                        continue;
                    }

                    // A bare token: record a chain when it is one, then step over it.
                    if (token.Kind == SkillTokenKind.Symbol)
                    {
                        RecordChain(scope);
                    }
                    Advance();
                }
                return false;
            }

            /// <summary>
            /// Parses one parenthesised list, recognising the forms that create
            /// scopes or bindings. Anything else is walked for nested forms.
            /// </summary>
            private void ParseList(SkillScope scope, int depth)
            {
                int listStart = Current.Start;
                Advance(); // consume "("

                if (AtEnd) return;

                // The head decides what this list is.
                SkillToken head = Current;
                if (head.Kind != SkillTokenKind.Symbol)
                {
                    // Not a form with a known head: walk its contents.
                    ParseForms(scope, depth + 1);
                    ConsumeClose();
                    return;
                }

                string headName = head.Text;
                Advance();

                switch (headName)
                {
                    case "procedure":
                        ParseProcedure(scope, depth, listStart);
                        return;
                    case "defun":
                        ParseDefun(scope, depth, listStart);
                        return;
                    case "let":
                    case "letseq":
                    case "letrec":
                        ParseLet(scope, depth, listStart);
                        return;
                    case "foreach":
                        ParseForeach(scope, depth, listStart);
                        return;
                    case "setq":
                    case "set":
                    case "=":
                        ParseSetq(scope, depth);
                        return;
                    case "defclass":
                    case "defstruct":
                        ParseClass(scope, depth, listStart);
                        return;
                    default:
                        // Any other call: its arguments may still contain forms
                        // (a `when`, a nested `let`, a chain), so keep walking.
                        ParseForms(scope, depth + 1);
                        ConsumeClose();
                        return;
                }
            }

            private void ConsumeClose()
            {
                if (!AtEnd && Current.Kind == SkillTokenKind.CloseParen) Advance();
            }

            /// <summary>
            /// True when the current token is a chain separator (<c>.</c> /
            /// <c>-&gt;</c>) rather than a name.
            /// </summary>
            private static bool IsSeparator(SkillToken token) =>
                token.Kind == SkillTokenKind.Symbol &&
                (token.Text == "." || token.Text == "->");

            /// <summary>
            /// <c>(procedure (p1 p2) body...)</c> - the parameters become bindings
            /// in a new function scope.
            /// </summary>
            private void ParseProcedure(SkillScope parent, int depth, int listStart)
            {
                SkillScope scope = new(SkillScopeKind.Function, parent, listStart, _length);
                parent.AddChild(scope);

                // (p1 p2) - or (p1 "description" p2) / (p1 @optional p2).
                if (!AtEnd && Current.Kind == SkillTokenKind.OpenParen)
                {
                    Advance();
                    while (!AtEnd && Current.Kind != SkillTokenKind.CloseParen)
                    {
                        SkillToken token = Current;
                        if (token.Kind == SkillTokenKind.Symbol && token.Text != "@optional" &&
                            token.Text != "@rest" && token.Text != "@key")
                        {
                            scope.AddBinding(new SkillBinding(token.Text, scope, token.Start)
                            {
                                Kind = SkillBindingKind.Local
                            });
                        }
                        Advance();
                    }
                    ConsumeClose();
                }

                scope.Start = listStart;
                ParseForms(scope, depth + 1);
                scope.End = AtEnd ? _length : Current.End;
                ConsumeClose();
            }

            /// <summary>
            /// <c>(defun name (p1 p2) body...)</c> - like <c>procedure</c> but the
            /// function name is bound in the enclosing scope.
            /// </summary>
            private void ParseDefun(SkillScope parent, int depth, int listStart)
            {
                if (!AtEnd && Current.Kind == SkillTokenKind.Symbol)
                {
                    SkillToken name = Current;
                    parent.AddBinding(new SkillBinding(name.Text, parent, name.Start)
                    {
                        Kind = SkillBindingKind.Function
                    });
                    Advance();
                }

                ParseProcedure(parent, depth, listStart);
            }

            /// <summary>
            /// <c>(let ((a 1) (b 2)) body...)</c> - the bound names are local to the
            /// body. <c>let</c> and <c>letseq</c> are both handled: the difference
            /// (whether an initialiser sees the earlier bindings) does not change
            /// which names the body can use.
            /// </summary>
            private void ParseLet(SkillScope parent, int depth, int listStart)
            {
                SkillScope scope = new(SkillScopeKind.Let, parent, listStart, _length);
                parent.AddChild(scope);

                if (!AtEnd && Current.Kind == SkillTokenKind.OpenParen)
                {
                    Advance();
                    while (!AtEnd && Current.Kind != SkillTokenKind.CloseParen)
                    {
                        if (Current.Kind == SkillTokenKind.OpenParen)
                        {
                            Advance();
                            if (!AtEnd && Current.Kind == SkillTokenKind.Symbol)
                            {
                                SkillToken name = Current;
                                scope.AddBinding(new SkillBinding(name.Text, scope, name.Start)
                                {
                                    Kind = SkillBindingKind.Local
                                });
                                Advance();
                                // The initialiser may itself be a form.
                                ParseForms(scope, depth + 2);
                            }
                            ConsumeClose();
                            continue;
                        }
                        Advance();
                    }
                    ConsumeClose();
                }

                ParseForms(scope, depth + 1);
                scope.End = AtEnd ? _length : Current.End;
                ConsumeClose();
            }

            /// <summary>
            /// <c>(foreach (x list) body...)</c> - <c>x</c> is bound for the body.
            /// </summary>
            private void ParseForeach(SkillScope parent, int depth, int listStart)
            {
                SkillScope scope = new(SkillScopeKind.Foreach, parent, listStart, _length);
                parent.AddChild(scope);

                // `(foreach x myList body...)` - the loop variable is a bare
                // symbol, NOT a parenthesised list (unlike `let`). Getting this
                // wrong silently loses the binding, so it is spelled out here.
                if (!AtEnd && Current.Kind == SkillTokenKind.Symbol && !IsSeparator(Current))
                {
                    SkillToken name = Current;
                    scope.AddBinding(new SkillBinding(name.Text, scope, name.Start)
                    {
                        Kind = SkillBindingKind.Local
                    });
                    Advance();
                }

                // The list expression may itself be a form or a chain.
                if (!AtEnd && Current.Kind == SkillTokenKind.OpenParen)
                {
                    SkipForm(depth + 1);
                }
                else if (!AtEnd && Current.Kind == SkillTokenKind.Symbol)
                {
                    RecordChain(scope);
                }

                ParseForms(scope, depth + 1);
                scope.End = AtEnd ? _length : Current.End;
                ConsumeClose();
            }

            /// <summary>
            /// <c>(setq a 1 b 2)</c> / <c>(setq a)</c> - binds in the scope the
            /// assignment appears in. The value text is recorded verbatim so a
            /// later stage can read <c>dbGetInstByName("I0")</c> out of it.
            /// </summary>
            private void ParseSetq(SkillScope scope, int depth)
            {
                while (!AtEnd && Current.Kind != SkillTokenKind.CloseParen)
                {
                    if (Current.Kind != SkillTokenKind.Symbol || IsSeparator(Current))
                    {
                        Advance();
                        continue;
                    }

                    SkillToken name = Current;
                    Advance();

                    // Collect the value form's source text, if there is one. A
                    // `setq` with no value (a declaration) records null.
                    //
                    // The end offset has to be the end of the form we just
                    // skipped, which is the last token consumed - tracked here
                    // rather than read back from `_position`, because a call
                    // (`f(x)`) consumes several tokens and the position alone
                    // does not say where the form ended.
                    string? valueText = null;
                    if (!AtEnd && Current.Kind != SkillTokenKind.CloseParen)
                    {
                        int valueStart = Current.Start;
                        int valueEnd = SkipFormAndReportEnd(depth + 1, scope);
                        if (valueEnd > valueStart)
                        {
                            valueText = SourceSlice(valueStart, valueEnd);
                        }
                    }

                    scope.AddBinding(new SkillBinding(name.Text, scope, name.Start)
                    {
                        Kind = SkillBindingKind.Variable,
                        ValueText = valueText
                    });
                }
                ConsumeClose();
            }

            /// <summary>
            /// Skips one form and returns the offset one past its last token,
            /// recording any identifier chain it contains.
            /// </summary>
            /// <remarks>
            /// Recording matters: `(setq n I0.I1-&gt;name)` is exactly the shape a
            /// later stage reads to learn which netlist instance a variable
            /// refers to, so the chain inside the value must not be lost just
            /// because the value itself is not parsed for bindings.
            /// </remarks>
            private int SkipFormAndReportEnd(int depth, SkillScope scope)
            {
                int lastEnd = AtEnd ? _length : Current.Start;
                while (!AtEnd && Current.Kind != SkillTokenKind.CloseParen)
                {
                    int before = _position;
                    if (Current.Kind == SkillTokenKind.Symbol && !IsSeparator(Current))
                    {
                        RecordChain(scope);
                    }
                    else
                    {
                        SkipForm(depth);
                    }
                    if (_position > 0) lastEnd = _tokens[_position - 1].End;
                    // A form always consumes at least one token; if it did not,
                    // stop rather than loop.
                    if (_position == before) break;
                }
                return lastEnd;
            }

            /// <summary>
            /// <c>(defclass name (super) ((slot1 ...) (slot2 ...)))</c> - the slots
            /// become members of a class scope rather than variables.
            /// </summary>
            private void ParseClass(SkillScope parent, int depth, int listStart)
            {
                SkillScope scope = new(SkillScopeKind.Class, parent, listStart, _length);
                parent.AddChild(scope);

                if (!AtEnd && Current.Kind == SkillTokenKind.Symbol)
                {
                    SkillToken name = Current;
                    scope.ClassName = name.Text;
                    parent.AddBinding(new SkillBinding(name.Text, parent, name.Start)
                    {
                        Kind = SkillBindingKind.Function
                    });
                    Advance();
                }

                // Walk the rest, recording every symbol that appears as a slot
                // list head: ((slot1 init) (slot2 init)).
                bool insideSlots = false;
                int nesting = 0;
                while (!AtEnd)
                {
                    if (Current.Kind == SkillTokenKind.OpenParen)
                    {
                        nesting++;
                        Advance();
                        // A list directly inside the slots list is a slot
                        // definition: its first symbol is the slot name.
                        if (insideSlots && nesting == 2 && !AtEnd &&
                            Current.Kind == SkillTokenKind.Symbol)
                        {
                            SkillToken slot = Current;
                            scope.AddBinding(new SkillBinding(slot.Text, null, slot.Start)
                            {
                                Kind = SkillBindingKind.Slot
                            });
                        }
                        continue;
                    }
                    if (Current.Kind == SkillTokenKind.CloseParen)
                    {
                        if (nesting == 1) insideSlots = true;
                        if (nesting == 0) break;
                        nesting--;
                        Advance();
                        continue;
                    }
                    Advance();
                }

                scope.End = AtEnd ? _length : Current.End;
                ConsumeClose();
            }

            /// <summary>
            /// Steps over one form without recording anything.
            /// </summary>
            private void SkipForm(int depth)
            {
                if (depth > 200) return; // pathological nesting: stop rather than overflow
                if (AtEnd) return;

                // A bare token is a one-token form. A symbol immediately followed
                // by `(` is a CALL (`dbGetInstByName("I0")`): SKILL writes calls
                // without the outer parens, so the argument list belongs to it and
                // has to be consumed too - otherwise the caller sees the `(` as a
                // new form and the value text stops at the function name.
                if (Current.Kind != SkillTokenKind.OpenParen)
                {
                    Advance();
                    if (!AtEnd && Current.Kind == SkillTokenKind.OpenParen)
                    {
                        SkipParenthesised(depth + 1);
                    }
                    return;
                }

                SkipParenthesised(depth + 1);
            }

            /// <summary>Steps over one balanced <c>( ... )</c> list.</summary>
            private void SkipParenthesised(int depth)
            {
                if (depth > 200) return;
                if (AtEnd || Current.Kind != SkillTokenKind.OpenParen) return;

                int nesting = 0;
                while (!AtEnd)
                {
                    if (Current.Kind == SkillTokenKind.OpenParen)
                    {
                        nesting++;
                    }
                    else if (Current.Kind == SkillTokenKind.CloseParen)
                    {
                        nesting--;
                        Advance();
                        if (nesting <= 0) return;
                        continue;
                    }
                    Advance();
                }
            }

            /// <summary>
            /// Records the identifier chain starting at the current token, then
            /// leaves the position on the token after it.
            /// </summary>
            private void RecordChain(SkillScope scope)
            {
                List<string> segments = new();
                int start = Current.Start;
                int end = Current.End;
                int slotAccessFrom = -1;

                while (!AtEnd && Current.Kind == SkillTokenKind.Symbol && !IsSeparator(Current))
                {
                    end = Current.End;
                    segments.Add(Current.Text);
                    Advance();

                    // A chain continues through `.` or `->`. `->` means the next
                    // segment is a SLOT of what came before, not another level of
                    // hierarchy - recording which is what lets a consumer use
                    // only the instance part of the path.
                    if (!AtEnd && IsSeparator(Current))
                    {
                        if (Current.Text == "->" && slotAccessFrom < 0)
                        {
                            slotAccessFrom = segments.Count;
                        }
                        Advance();
                        continue;
                    }
                    break;
                }

                if (segments.Count > 0)
                {
                    _references.Add(new SkillReference(segments, start, end, slotAccessFrom));
                }
            }

            /// <summary>
            /// The raw source between two offsets.
            /// </summary>
            /// <remarks>
            /// It must be the SOURCE, not the tokens: a string token's
            /// <see cref="SkillToken.Text"/> is the decoded value, so rebuilding
            /// from tokens would turn <c>"I0"</c> into <c>I0</c> and the caller
            /// (which reads this to find the instance name) would see the wrong
            /// text.
            /// </remarks>
            private string SourceSlice(int start, int end)
            {
                if (end <= start) return string.Empty;
                if (start < 0) start = 0;
                if (end > _text.Length) end = _text.Length;
                if (end <= start) return string.Empty;
                return _text.Substring(start, end - start);
            }
        }
    }
}
