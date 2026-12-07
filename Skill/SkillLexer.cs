using System.Collections.Generic;
using System.Text;

namespace SystemVerilogCore.Skill
{
    /// <summary>
    /// Tokenizer for Cadence SKILL source (the <c>.il</c> files an OCEAN script
    /// is written in).
    ///
    /// <para>
    /// SKILL is a Lisp, so this is deliberately small: whitespace, <c>;</c> line
    /// comments, <c>(</c> / <c>)</c>, double-quoted strings, numbers, the
    /// apostrophe quote, and everything else as a symbol. There is no keyword
    /// table - what a symbol means is the parser's decision.
    /// </para>
    ///
    /// <para>
    /// <b>What is deliberately NOT done.</b> No macro expansion, no reader
    /// syntax beyond the quote, no Virtuoso built-in knowledge. A call such as
    /// <c>dbGetInstByName("I0")</c> lexes as three symbols and a string like any
    /// other call; giving those names meaning is a later stage (and belongs in
    /// data, not in the lexer).
    /// </para>
    /// </summary>
    public static class SkillLexer
    {
        /// <summary>
        /// Tokenizes <paramref name="text"/>. The result always ends with a
        /// <see cref="SkillTokenKind.End"/> token, so a parser can index forward
        /// without a bounds check.
        /// </summary>
        public static IReadOnlyList<SkillToken> Tokenize(string? text)
        {
            List<SkillToken> tokens = new();
            if (string.IsNullOrEmpty(text))
            {
                tokens.Add(new SkillToken(SkillTokenKind.End, string.Empty, 0, 0));
                return tokens;
            }

            int n = text.Length;
            int i = 0;

            while (i < n)
            {
                char c = text[i];

                // ---- whitespace -------------------------------------------------
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f')
                {
                    i++;
                    continue;
                }

                // ---- line comment ----------------------------------------------
                // SKILL has no block comment: `;` runs to the end of the line.
                if (c == ';')
                {
                    int start = i;
                    while (i < n && text[i] != '\n') i++;
                    tokens.Add(new SkillToken(
                        SkillTokenKind.Comment, text.Substring(start, i - start), start, i));
                    continue;
                }

                // ---- parentheses -----------------------------------------------
                if (c == '(')
                {
                    tokens.Add(new SkillToken(SkillTokenKind.OpenParen, "(", i, i + 1));
                    i++;
                    continue;
                }
                if (c == ')')
                {
                    tokens.Add(new SkillToken(SkillTokenKind.CloseParen, ")", i, i + 1));
                    i++;
                    continue;
                }

                // ---- quote ------------------------------------------------------
                // `'foo` means the symbol, not its value. Kept as its own token so
                // the parser can tell `'(a b)` from `(a b)`.
                if (c == '\'')
                {
                    tokens.Add(new SkillToken(SkillTokenKind.Quote, "'", i, i + 1));
                    i++;
                    continue;
                }

                // ---- string -----------------------------------------------------
                if (c == '"')
                {
                    int start = i;
                    i++;
                    StringBuilder value = new();
                    while (i < n && text[i] != '"')
                    {
                        char ch = text[i];
                        if (ch == '\\' && i + 1 < n)
                        {
                            i++;
                            value.Append(Unescape(text[i]));
                            i++;
                            continue;
                        }
                        value.Append(ch);
                        i++;
                    }
                    // Consume the closing quote when there is one. An unterminated
                    // string ends at EOF rather than throwing: an editor sees
                    // half-typed code constantly, and a throw would kill the
                    // completion request.
                    if (i < n) i++;
                    tokens.Add(new SkillToken(SkillTokenKind.String, value.ToString(), start, i));
                    continue;
                }

                // ---- number ------------------------------------------------------
                // Checked before the separators so `2.5` stays one number: a lone
                // `.` only becomes a separator when it does not continue a digit
                // sequence.
                if (IsNumberStart(text, i))
                {
                    int start = i;
                    i = ScanNumber(text, i);
                    tokens.Add(new SkillToken(
                        SkillTokenKind.Number, text.Substring(start, i - start), start, i));
                    continue;
                }

                // ---- slot access / hierarchy separators --------------------------
                // SKILL writes `I0->name` and `I0.I1` with no spaces, so these must
                // be split out here or they would be absorbed into one symbol and
                // the chain reader would never see the separator.
                if (c == '-' && i + 1 < n && text[i + 1] == '>')
                {
                    tokens.Add(new SkillToken(SkillTokenKind.Symbol, "->", i, i + 2));
                    i += 2;
                    continue;
                }
                if (c == '.')
                {
                    tokens.Add(new SkillToken(SkillTokenKind.Symbol, ".", i, i + 1));
                    i++;
                    continue;
                }

                // ---- symbol ------------------------------------------------------
                // Everything else, up to a delimiter. SKILL identifiers may contain
                // `-`, `_`, `?`, `!`, `*`, `<`, `>` and `->`, so the delimiter set
                // is what ends a symbol - not an identifier grammar.
                {
                    int start = i;
                    while (i < n && !IsDelimiter(text[i]) && !StartsSeparator(text, i)) i++;
                    // A lone delimiter we do not recognise (e.g. `,`) would loop
                    // forever without this guard; it becomes a one-char symbol.
                    if (i == start) i++;
                    tokens.Add(new SkillToken(
                        SkillTokenKind.Symbol, text.Substring(start, i - start), start, i));
                    continue;
                }
            }

            tokens.Add(new SkillToken(SkillTokenKind.End, string.Empty, n, n));
            return tokens;
        }

        /// <summary>
        /// Characters that end a symbol. Whitespace, parentheses, the quote, the
        /// string delimiter and the comment start all belong here so the main
        /// loop's earlier branches stay reachable.
        /// </summary>
        private static bool IsDelimiter(char c) =>
            c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f' ||
            c == '(' || c == ')' || c == '\'' || c == '"' || c == ';';

        /// <summary>
        /// True when a chain separator (<c>.</c> or <c>-&gt;</c>) starts at
        /// <paramref name="index"/>. They end a symbol because SKILL writes
        /// <c>I0-&gt;name</c> and <c>I0.I1</c> without spaces.
        /// </summary>
        private static bool StartsSeparator(string text, int index)
        {
            char c = text[index];
            if (c == '.') return true;
            return c == '-' && index + 1 < text.Length && text[index + 1] == '>';
        }

        /// <summary>
        /// True when a number starts at <paramref name="index"/>: a digit, or a
        /// sign immediately followed by a digit.
        /// </summary>
        /// <remarks>
        /// The sign case is why this cannot just be <c>char.IsDigit</c>. It has to
        /// be narrow, though: <c>-&gt;</c> (the slot-access operator) also starts
        /// with <c>-</c> and must stay a symbol, so a sign only counts when a
        /// digit follows it.
        /// </remarks>
        private static bool IsNumberStart(string text, int index)
        {
            char c = text[index];
            if (char.IsDigit(c)) return true;
            if (c != '+' && c != '-') return false;
            return index + 1 < text.Length && char.IsDigit(text[index + 1]);
        }

        /// <summary>
        /// Scans a numeric literal and returns the offset one past its end.
        /// Accepts digits, a single decimal point, an exponent, and the
        /// <c>1e-3</c> sign inside the exponent.
        /// </summary>
        private static int ScanNumber(string text, int index)
        {
            int n = text.Length;
            int i = index;

            if (i < n && (text[i] == '+' || text[i] == '-')) i++;

            while (i < n && char.IsDigit(text[i])) i++;

            if (i < n && text[i] == '.' && i + 1 < n && char.IsDigit(text[i + 1]))
            {
                i++;
                while (i < n && char.IsDigit(text[i])) i++;
            }

            if (i < n && (text[i] == 'e' || text[i] == 'E'))
            {
                int afterExponent = i + 1;
                if (afterExponent < n && (text[afterExponent] == '+' || text[afterExponent] == '-'))
                {
                    afterExponent++;
                }
                if (afterExponent < n && char.IsDigit(text[afterExponent]))
                {
                    i = afterExponent;
                    while (i < n && char.IsDigit(text[i])) i++;
                }
            }

            return i;
        }

        /// <summary>
        /// Decodes one escape character. Unknown escapes keep the character
        /// itself, which is what a reader that only needs the value (completion,
        /// hover) should do rather than failing the whole string.
        /// </summary>
        private static char Unescape(char c) => c switch
        {
            'n' => '\n',
            't' => '\t',
            'r' => '\r',
            '0' => '\0',
            _ => c,
        };
    }
}
