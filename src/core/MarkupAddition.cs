using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace sweepnet
{
    internal static class MarkupAddition
    {
        private static readonly Regex WikiLink = new(@"\[\[([^\[\]\|\r\n]+)(?:\|([^\[\]\|\r\n]+))?\]\]",
            RegexOptions.NonBacktracking);
        private static readonly Regex HorizontalSpace = new(@"[^\S\r\n]+", RegexOptions.NonBacktracking);

        internal static XElement[] FindFirstPendingChanges(MediaWikiSite site, XElement[] pages, CancellationToken cancellation)
        {
            var candidates = pages.Select((page, index) => (Page: page, Index: index,
                Stable: (long?)page.Attribute("stable_revid") ?? 0, Current: (long?)page.Attribute("revid") ?? 0))
                .Where(candidate => candidate.Stable > 0 && candidate.Current > 0 && candidate.Current != candidate.Stable).ToArray();
            if (candidates.Length == 0)
                return [];

            var parents = ByRevision(site, candidates.Select(candidate => candidate.Current), "rvprop=ids", cancellation);
            var byLength = candidates.ToLookup(candidate =>
                (long?)parents.GetValueOrDefault(candidate.Current)?.Attribute("parentid") == candidate.Stable);
            var accepted = new bool[pages.Length];
            foreach (var batch in byLength[true].Chunk(8))
            {
                var texts = ByRevision(site, batch.SelectMany(candidate => new[] { candidate.Stable, candidate.Current }),
                    "rvprop=ids|content|contentmodel&rvslots=main", cancellation);
                foreach (var candidate in batch)
                    accepted[candidate.Index] = Matches(site, texts.GetValueOrDefault(candidate.Stable), texts.GetValueOrDefault(candidate.Current));
            }

            Parallel.ForEach(byLength[false], new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = cancellation },
                candidate => accepted[candidate.Index] = IsFirstPendingChange(site, candidate.Page, cancellation));

            return pages.Where((_, index) => accepted[index]).ToArray();
        }

        private static Dictionary<long, XElement> ByRevision(MediaWikiSite site, IEnumerable<long> ids, string query,
            CancellationToken cancellation)
        {
            var revisions = new Dictionary<long, XElement>();
            foreach (long[] chunk in ids.Distinct().Chunk(50))
            {
                var batch = site.Query("action=query&prop=revisions&" + query + "&revids=" +
                    string.Join("|", chunk.Select(MediaWikiSite.Number)), cancellation).Descendants("rev");
                foreach (XElement revision in batch)
                    if ((long?)revision.Attribute("revid") is long id)
                        revisions[id] = revision;
            }
            return revisions;
        }

        internal static bool IsFirstPendingChange(MediaWikiSite site, XElement page, CancellationToken cancellation)
        {
            long pageId = (long?)page.Attribute("pageid") ?? 0;
            long stable = (long?)page.Attribute("stable_revid") ?? 0;
            if (pageId < 1 || stable < 1)
                return false;

            var revisions = site.Query("action=query&prop=revisions&rvprop=ids|content|contentmodel&rvslots=main" +
                "&rvdir=newer&rvlimit=2&pageids=" + MediaWikiSite.Number(pageId) +
                "&rvstartid=" + MediaWikiSite.Number(stable), cancellation)
                .Descendants("rev").ToArray();
            if (revisions.Length != 2 || (long?)revisions[0].Attribute("revid") != stable ||
                (long?)revisions[1].Attribute("parentid") != stable)
                return false;

            return Matches(site, revisions[0], revisions[1]);
        }

        private static bool Matches(MediaWikiSite site, XElement baseline, XElement first)
        {
            string before = ReadText(baseline);
            string after = ReadText(first);
            return before != null && after != null && IsOnlyChange(site, before, after);
        }

        private static string ReadText(XElement revision)
        {
            XElement slot = revision?.Element("slots")?.Elements("slot")
                .FirstOrDefault(item => (string)item.Attribute("role") == "main");
            return slot != null && revision.Attribute("texthidden") == null && slot.Attribute("texthidden") == null &&
                ((string)slot.Attribute("contentmodel") is null or "wikitext") ? slot.Value : null;
        }

        internal static bool IsOnlyChange(MediaWikiSite site, string before, string after)
        {
            before = WithoutBlankLines(before);
            after = WithoutBlankLines(after);
            if (before == after)
                return false;
            if (IsSingleInsertion(site, before, after))
                return true;

            string oldText = WithoutWikilinks(site, before);
            string newText = WithoutWikilinks(site, after);
            if (oldText == newText)
                return true;

            string oldBody = WithoutPunctuation(oldText);
            string newBody = WithoutPunctuation(newText);
            return (oldBody != oldText || newBody != newText) &&
                HorizontalSpace.Replace(oldBody, " ").Trim() == HorizontalSpace.Replace(newBody, " ").Trim();
        }

        private static bool IsSingleInsertion(MediaWikiSite site, string before, string after)
        {
            int added = after.Length - before.Length;
            if (added < 5)
                return false;

            int start = 0;
            while (start < before.Length && before[start] == after[start])
                start++;

            int end = before.Length;
            while (end > 0 && before[end - 1] == after[end + added - 1])
                end--;

            for (int position = end; position <= start; position++)
            {
                ReadOnlySpan<char> insertion = after.AsSpan(position, added).Trim();
                if (IsSingleTemplate(insertion) || IsSingleCategoryOrFile(site, insertion))
                    return true;
            }
            return false;
        }

        private static string WithoutBlankLines(string text) => string.Join('\n',
            text.ReplaceLineEndings("\n").Split('\n').Where(line => !string.IsNullOrWhiteSpace(line)));

        private static string WithoutWikilinks(MediaWikiSite site, string text) => WikiLink.Replace(text, match =>
        {
            string target = match.Groups[1].Value.Trim();
            int colon = target.IndexOf(':');
            if (colon == 0 || (colon > 0 && site.NamespaceId(target[..colon].Trim().Replace('_', ' ')) is "6" or "14"))
                return match.Value;
            return match.Groups[2].Success ? match.Groups[2].Value : target.Replace('_', ' ');
        });

        private static string WithoutPunctuation(string text)
        {
            StringBuilder result = null;
            int position = 0;
            int start = 0;
            foreach (Rune rune in text.EnumerateRunes())
            {
                // Preserve MediaWiki delimiters, e.g. pipes in templates and HTML tags.
                if ((Rune.IsPunctuation(rune) || Rune.IsSymbol(rune)) &&
                    rune.Value is not ('[' or ']' or '{' or '}' or '<' or '>' or '|' or '=' or '&' or '#' or '\\'))
                {
                    result ??= new StringBuilder(text.Length);
                    result.Append(text.AsSpan(start, position - start));
                    start = position + rune.Utf16SequenceLength;
                }
                position += rune.Utf16SequenceLength;
            }
            return result?.Append(text.AsSpan(start)).ToString() ?? text;
        }

        private static bool IsSingleCategoryOrFile(MediaWikiSite site, ReadOnlySpan<char> text)
        {
            if (!text.StartsWith("[[") || !text.EndsWith("]]"))
                return false;

            var link = text[2..^2];
            int colon = link.IndexOf(':');
            if (colon <= 0 || site.NamespaceId(link[..colon].Trim().ToString().Replace('_', ' ')) is not ("6" or "14"))
                return false;

            ReadOnlySpan<char> target = link[(colon + 1)..];
            int pipe = target.IndexOf('|');
            if (pipe >= 0)
                target = target[..pipe];
            if (target.Trim().IsEmpty || target.IndexOfAny('[', ']', '\n') >= 0)
                return false;

            int depth = 1;
            for (int index = 2; index < text.Length - 1; index++)
            {
                if (text[index] == '[' && text[index + 1] == '[')
                {
                    depth++;
                    index++;
                }
                else if (text[index] == ']' && text[index + 1] == ']')
                {
                    if (--depth == 0)
                        return index == text.Length - 2;
                    index++;
                }
            }
            return false;
        }

        private static bool IsSingleTemplate(ReadOnlySpan<char> text)
        {
            if (!text.StartsWith("{{") || text.StartsWith("{{{") || !text.EndsWith("}}"))
                return false;
            var name = text[2..].TrimStart();
            if (name.IsEmpty || name[0] is '}' or '|' or '#')
                return false;

            int depth = 1;
            for (int index = 2; index < text.Length - 1; index++)
            {
                switch (text[index], text[index + 1])
                {
                    case ('{', '{'):
                        depth++;
                        index++;
                        break;
                    case ('}', '}'):
                        if (--depth == 0)
                            return index == text.Length - 2;
                        index++;
                        break;
                }
            }
            return false;
        }
    }
}
