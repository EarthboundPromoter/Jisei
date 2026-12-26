using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Jisei.Core
{
    /// <summary>Turns one piece of the game's text into speakable text. Runs on each part before parts are joined,
    /// never across a join. DESIGN.md section 8 lists the markup.</summary>
    public sealed class Markup
    {
        private const char Break = '\u001e';

        private static readonly Regex Spacer =
            new Regex(@"<line-height=50%>\s*<line-height=100%>", RegexOptions.Compiled);
        private static readonly Regex RichTag = new Regex(@"</?[A-Za-z#][^<>]*>", RegexOptions.Compiled);
        private static readonly Regex BracketTag = new Regex(@"\[[A-Za-z_]+\]", RegexOptions.Compiled);
        private static readonly Regex Header = new Regex(@"^-\s+(.+?)\s+-$", RegexOptions.Compiled);
        private static readonly Regex Plus = new Regex(@"\s*\+\s*(?=\d)", RegexOptions.Compiled);
        private static readonly Regex Minus = new Regex(@"(?<!\w)[-\u2212](?=\d)", RegexOptions.Compiled);
        private static readonly Regex Breaks = new Regex(@"\s*\u001e[\s\u001e]*", RegexOptions.Compiled);
        private static readonly Regex Stutter = new Regex(@"([.,])(?:\s*[.,])+", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s{2,}", RegexOptions.Compiled);

        private readonly HashSet<string> _known;
        private readonly Strings _strings;
        private readonly Action<string> _warn;
        private readonly HashSet<string> _reported = new HashSet<string>();

        /// <param name="knownTags">The game's own bracket tags, "[orange]" and so on. Any other bracketed word is
        /// text (the credits have names in brackets), so it is kept, and logged once.</param>
        public Markup(IEnumerable<string> knownTags, Strings strings, Action<string> warn)
        {
            _known = new HashSet<string>(knownTags);
            _strings = strings;
            _warn = warn;
        }

        public string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            text = BracketTag.Replace(text, ReplaceBracketTag);
            text = Spacer.Replace(text, Break.ToString());
            text = RichTag.Replace(text, ReplaceRichTag);
            text = JoinLines(text);
            text = Plus.Replace(text, " " + _strings.Get("sign.plus") + " ");
            text = Minus.Replace(text, " " + _strings.Get("sign.minus") + " ");
            text = ResolveBreaks(text);
            text = Stutter.Replace(text, CollapseStutter);
            return Spaces.Replace(text, " ").Trim();
        }

        private string ReplaceBracketTag(Match m)
        {
            switch (m.Value)
            {
                case "[vspace]":
                case "[separator]":
                case "[begin_header]":
                case "[end_header]":
                    return Break.ToString();
            }
            if (_known.Contains(m.Value)) return "";
            ReportOnce("unknown bracket tag kept as text: " + m.Value);
            return m.Value;
        }

        private string ReplaceRichTag(Match m)
        {
            if (m.Value == "<br>") return "\n";
            if (m.Value.StartsWith("<sprite", StringComparison.Ordinal))
                ReportOnce("a picture inside text was dropped: " + m.Value);
            return "";
        }

        private void ReportOnce(string what)
        {
            if (_reported.Add(what)) _warn("markup: " + what);
        }

        /// <summary>Line ends are hard wraps, so they become spaces, except between Chinese or Japanese characters,
        /// which take none. A "- Name -" line is a header: the dashes go and it ends a sentence. A
        /// line that only starts with a dash is one of a list.</summary>
        private static string JoinLines(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var body = line.Trim(Break, ' ');
                var header = Header.Match(body);
                if (header.Success) line = Break + header.Groups[1].Value + Break;
                else if (body.StartsWith("- ", StringComparison.Ordinal)) line = Break + body.Substring(2);
                if (sb.Length > 0 && !(IsUnspaced(sb[sb.Length - 1]) && IsUnspaced(line[0]))) sb.Append(' ');
                sb.Append(line);
            }
            return sb.ToString();
        }

        private static bool IsUnspaced(char c) => c >= '\u3000' && c <= '\u9fff' || c >= '\uff00' && c <= '\uffef';

        private static string ResolveBreaks(string text) => Breaks.Replace(text, m =>
        {
            if (m.Index == 0 || m.Index + m.Length == text.Length) return "";
            return EndsSentence(text[m.Index - 1]) ? " " : ". ";
        });

        /// <summary>True when nothing needs adding between this character and what follows it.</summary>
        internal static bool EndsSentence(char c) => ".,:;!?\u2026\u3002\uff01\uff1f\uff1a\u3001".IndexOf(c) >= 0;

        /// <summary>Doubled punctuation collapses to its first mark. Three or more dots are the writer's own pause.</summary>
        private static string CollapseStutter(Match m)
        {
            foreach (char c in m.Value)
                if (c != '.') return m.Value.Substring(0, 1);
            return m.Value.Length >= 3 ? "..." : ".";
        }
    }
}
