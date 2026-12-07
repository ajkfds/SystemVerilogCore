namespace SystemVerilogCore.Skill
{
    /// <summary>
    /// What a <see cref="SkillToken"/> is.
    ///
    /// <para>
    /// SKILL is a Lisp, so the vocabulary is small: parentheses, a symbol, a
    /// string, a number, and a quote. There is no separate keyword token - a
    /// form is a keyword because it appears in head position, which the parser
    /// decides, not the lexer.
    /// </para>
    /// </summary>
    public enum SkillTokenKind
    {
        /// <summary>End of input (always the last token).</summary>
        End,

        /// <summary><c>(</c></summary>
        OpenParen,

        /// <summary><c>)</c></summary>
        CloseParen,

        /// <summary>
        /// An identifier or operator: <c>I0</c>, <c>setq</c>, <c>dbGetInstByName</c>,
        /// <c>+</c>, <c>==</c>, <c>I0-&gt;name</c>.
        ///
        /// <para>
        /// SKILL has no reserved words at the lexer level, so operators and
        /// function names land here too. Telling them apart is the parser's job.
        /// </para>
        /// </summary>
        Symbol,

        /// <summary>A double-quoted string literal.</summary>
        String,

        /// <summary>A numeric literal (integer, float, or a <c>1e-3</c> form).</summary>
        Number,

        /// <summary>
        /// The apostrophe quote (<c>'foo</c>), which reads as "the symbol foo,
        /// not the value of foo". Used for lists and for <c>defclass</c> slots.
        /// </summary>
        Quote,

        /// <summary>
        /// A single-line comment (<c>; ...</c>). Kept as a token so a host can
        /// colour it; the parser skips it.
        /// </summary>
        Comment
    }

    /// <summary>
    /// One lexical token of a SKILL source file.
    ///
    /// <para>
    /// Positions are <b>character offsets</b> into the source text, the same
    /// convention <c>Documents.IVerilogTextDocument</c> uses. Converting to an
    /// LSP (line, character) pair is the host's job, not the parser's: a host
    /// that reports zero-based positions owns that conversion.
    /// </para>
    /// </summary>
    public readonly struct SkillToken
    {
        public SkillToken(SkillTokenKind kind, string text, int start, int end)
        {
            Kind = kind;
            Text = text;
            Start = start;
            End = end;
        }

        /// <summary>What this token is.</summary>
        public SkillTokenKind Kind { get; }

        /// <summary>
        /// The token's source text.
        ///
        /// <para>
        /// For a <see cref="SkillTokenKind.String"/> this is the <b>decoded</b>
        /// value (escapes resolved, quotes removed); for everything else it is
        /// the source slice, so a host can paint <see cref="Start"/>..
        /// <see cref="End"/> directly.
        /// </para>
        /// </summary>
        public string Text { get; }

        /// <summary>Offset of the first character.</summary>
        public int Start { get; }

        /// <summary>Offset one past the last character (exclusive).</summary>
        public int End { get; }

        /// <summary>Length in characters.</summary>
        public int Length => End - Start;

        /// <summary>True when <paramref name="index"/> falls inside this token.</summary>
        public bool Contains(int index) => index >= Start && index < End;

        public override string ToString() => Kind + "(" + Text + ")@" + Start;
    }
}
