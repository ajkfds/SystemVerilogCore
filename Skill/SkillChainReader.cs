using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Skill
{
    /// <summary>
    /// Reads the identifier chain and the partial word around a caret offset.
    ///
    /// <para>
    /// This is the part completion needs from a SKILL file, and it is separated
    /// from <see cref="SkillParser"/> because it works on the token stream alone:
    /// it does not care about scopes, so it stays correct even while the file is
    /// half-typed and the scope tree is incomplete.
    /// </para>
    ///
    /// <para>
    /// <b>Why the tokens and not the text.</b> A chain like <c>I0.I1</c> would be
    /// easy to find with a regular expression over the text, but the same text
    /// inside a string or a comment is not a chain. Reading the tokens is what
    /// keeps <c>"; I0."</c> from offering completions.
    /// </para>
    /// </summary>
    internal static class SkillChainReader
    {
        /// <summary>
        /// The dotted segments before <paramref name="index"/>, outermost first.
        /// </summary>
        /// <returns>
        /// <para>
        /// The segments when the caret is on or just after a chain:
        /// <c>I0.|</c> and <c>I0|</c> both give <c>["I0"]</c> is <b>false</b> -
        /// only a separator makes it a chain, so <c>I0.|</c> gives
        /// <c>["I0"]</c> while <c>I0|</c> gives an empty list.
        /// </para>
        /// <para>
        /// An empty list means "on a word, not on a chain": the caller should
        /// offer the names visible here instead of members.
        /// </para>
        /// <para>
        /// Null means "not a candidate position at all" (inside a comment, or
        /// before any token).
        /// </para>
        /// </returns>
        public static IReadOnlyList<string>? FindChainAt(IReadOnlyList<SkillToken> tokens, int index)
        {
            int caret = ClampIndex(tokens, index);
            int i = TokenIndexBefore(tokens, caret);
            if (i < 0) return null;

            // A caret inside a comment (or just after one) is never a chain.
            if (tokens[i].Kind == SkillTokenKind.Comment) return null;

            List<string> segments = new();
            bool sawSeparator = false;

            // The token touching the caret may be the word being typed.
            if (IsName(tokens[i]))
            {
                segments.Add(tokens[i].Text);
                i--;
            }

            // Then alternate separator / name backwards.
            while (i >= 0 && IsSeparator(tokens[i]))
            {
                sawSeparator = true;
                i--;
                if (i < 0 || !IsName(tokens[i])) break;
                segments.Add(tokens[i].Text);
                i--;
            }

            if (!sawSeparator) return Array.Empty<string>();

            segments.Reverse();
            return segments;
        }

        /// <summary>
        /// The word fragment immediately before <paramref name="index"/>, or an
        /// empty string. A host filters candidates by it.
        /// </summary>
        public static string WordPrefixAt(IReadOnlyList<SkillToken> tokens, int index)
        {
            int caret = ClampIndex(tokens, index);
            int i = TokenIndexBefore(tokens, caret);
            if (i < 0) return string.Empty;

            SkillToken token = tokens[i];
            if (!IsName(token)) return string.Empty;

            // Only the part of the token that lies before the caret.
            int length = caret - token.Start;
            if (length <= 0) return string.Empty;
            if (length >= token.Text.Length) return token.Text;
            return token.Text.Substring(0, length);
        }

        /// <summary>A symbol that is not one of the chain separators.</summary>
        private static bool IsName(SkillToken token) =>
            token.Kind == SkillTokenKind.Symbol && !IsSeparator(token);

        private static bool IsSeparator(SkillToken token) =>
            token.Kind == SkillTokenKind.Symbol &&
            (token.Text == "." || token.Text == "->");

        /// <summary>
        /// Index of the last token that starts before <paramref name="caret"/>, or
        /// -1 when the caret is before the first token.
        /// </summary>
        private static int TokenIndexBefore(IReadOnlyList<SkillToken> tokens, int caret)
        {
            int found = -1;
            for (int i = 0; i < tokens.Count; i++)
            {
                SkillToken token = tokens[i];
                if (token.Kind == SkillTokenKind.End) break;
                if (token.Start >= caret) break;
                found = i;
            }
            return found;
        }

        private static int ClampIndex(IReadOnlyList<SkillToken> tokens, int index)
        {
            if (index < 0) return 0;
            if (tokens.Count == 0) return index;
            SkillToken end = tokens[tokens.Count - 1];
            if (end.Kind == SkillTokenKind.End && index > end.Start) return end.Start;
            return index;
        }
    }
}
