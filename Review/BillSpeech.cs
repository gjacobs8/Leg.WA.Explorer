using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace WALeg.Review;

public enum ReadingMode { Bill, Additions, Deletions, Summary, Selection, Analysis }

public static class BillSpeech
{
    private static readonly Regex Heading = new(
        @"^(?<new>NEW SECTION\.\s*)?Sec(?:tion|\.)\s*(?<n>\d+[A-Za-z]?)\s*\.",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Format(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            string s = Regex.Replace(raw.Replace("\u00ad",""), @"\s+", " ").Trim();
            if (s is "" or "--- END ---" or "END") continue;
            s = Regex.Replace(s, @"\b(HB|SB)\s*(?=\d{4}\b)", m =>
                m.Groups[1].Value == "HB" ? "House Bill " : "Senate Bill ");
            s = Regex.Replace(s, @"\bSec\.\s*(?=\d)", "Section ");
            s = Regex.Replace(s, @"\b(RCW|WAC)\s+(\d+[A-Z]?(?:\.\d+[A-Z]?){1,2})\b", m =>
                string.Join(" ", m.Groups[1].Value.ToCharArray()) + " " +
                string.Join(" dot ", m.Groups[2].Value.Split('.').Select(part =>
                    part.StartsWith('0') ? string.Join(" ",part.ToCharArray()) : part)));
            s = Regex.Replace(s, @"\bRCW\b", "R C W");
            s = Regex.Replace(s, @"^(?:\((\d+|[a-z]{1,4})\)\s*)+", m =>
                string.Join(", ",m.Groups[1].Captures.Select(c =>
                    (char.IsDigit(c.Value[0]) ? "Subsection " : "Paragraph ") + c.Value)) + ". ");
            s = Regex.Replace(s, @"(\d)\s*%", "$1 percent");
            s = Regex.Replace(s, @"\s+([,.;:?!])", "$1");
            lines.Add(s.Trim());
        }
        return string.Join("\n\n",lines);
    }

    public static string FromHtml(string html, ReadingMode mode)
    {
        var body = new HtmlParser().ParseDocument(html).Body;
        if (body == null) return "";
        var output = new StringBuilder();
        var runs = new List<(string Text, bool Added, bool Deleted)>();
        string section = "";
        bool newSection = false, announce = false, pendingNew = false;

        void Flush()
        {
            if (runs.Count == 0) return;
            var line = string.Concat(runs.Select(r => r.Text)).Trim();
            var heading = Heading.Match(line);
            if (heading.Success)
            {
                newSection = heading.Groups["new"].Success || pendingNew;
                pendingNew = false;
                section = "Section " + heading.Groups["n"].Value + ".";
                announce = true;
            }
            else if (line.Equals("NEW SECTION.",StringComparison.OrdinalIgnoreCase))
            {
                pendingNew = true;
                newSection = false;
                section = "";
            }

            var words = new StringBuilder();
            bool gap = false;
            foreach (var run in runs)
            {
                bool include = mode switch
                {
                    ReadingMode.Bill => !run.Deleted,
                    ReadingMode.Additions => !run.Deleted && (run.Added || newSection),
                    ReadingMode.Deletions => run.Deleted,
                    _ => false
                };
                if (!include)
                {
                    if (words.Length > 0 && !string.IsNullOrWhiteSpace(run.Text)) gap = true;
                    else if (words.Length > 0 && !gap) words.Append(' ');
                    continue;
                }
                if (gap && mode != ReadingMode.Bill) words.Append(". ");
                gap = false;
                words.Append(run.Text);
            }
            runs.Clear();
            string result = words.ToString().Replace("((","").Replace("))","").Trim();
            if (result.Length == 0 || result == "--- END ---") return;
            if (announce && mode != ReadingMode.Bill && section.Length > 0 && !Heading.IsMatch(result))
                output.AppendLine(section);
            announce = false;
            output.AppendLine(result);
        }

        void Walk(INode node, bool added, bool deleted)
        {
            if (node is IText t) { runs.Add((t.Data,added,deleted)); return; }
            if (node is not IElement e) return;
            string tag = e.LocalName;
            if (tag is "script" or "style" or "iframe" or "object" or "noscript" or "footer" || e.HasAttribute("hidden")) return;
            string style = Regex.Replace(e.GetAttribute("style") ?? "", @"\s+", "").ToLowerInvariant();
            if (style.Contains("display:none")) return;
            bool block = tag is "p" or "div" or "tr" or "li" or "h1" or "h2" or "h3" or "hr";
            if (block) Flush();
            if (tag is "br" or "td" or "th") runs.Add((" ",added,deleted));
            added |= tag is "u" or "ins" || style.Contains("underline");
            deleted |= tag is "s" or "del" or "strike" || style.Contains("line-through");
            foreach (var child in e.ChildNodes) Walk(child,added,deleted);
            if (block) Flush();
        }
        Walk(body,false,false);
        Flush();
        return Format(output.ToString());
    }
}
