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
    [Flags]
    internal enum TechnicalChange
    {
        None = 0,
        Template = 1,
        Category = 2,
        File = 4,
        Wikilinks = 8,
        Punctuation = 16,
        Symbols = 32,
        RemoveTemplate = 64,
        RemoveLink = 128,
        All = Template | Category | File | Wikilinks | Punctuation | Symbols | RemoveTemplate | RemoveLink
    }

    internal readonly record struct TechnicalEditOptions(TechnicalChange Changes, int MaxSymbols, int MaxEdits = 1)
    {
        internal static readonly TechnicalEditOptions Default = new(TechnicalChange.All, 1);
        internal bool Includes(TechnicalChange change) => (Changes & change) != 0;
    }

    internal static class MarkupAddition
    {
        private static readonly Regex WikiLink = new(@"\[\[([^\[\]\|\r\n]+)(?:\|([^\[\]\|\r\n]+))?\]\]",
            RegexOptions.NonBacktracking);
        private static readonly Regex HorizontalSpace = new(@"[^\S\r\n]+", RegexOptions.NonBacktracking);

        internal static XElement[] FindPendingChanges(MediaWikiSite site, XElement[] pages, CancellationToken cancellation,
            TechnicalEditOptions? options = null)
        {
            TechnicalEditOptions rules = options ?? TechnicalEditOptions.Default;
            if (rules.Changes == TechnicalChange.None)
                return [];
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
                    accepted[candidate.Index] = Matches(site, texts.GetValueOrDefault(candidate.Stable), texts.GetValueOrDefault(candidate.Current), rules);
            }

            if (rules.MaxEdits > 1)
                Parallel.ForEach(byLength[false], new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = cancellation },
                    candidate => accepted[candidate.Index] = MatchesPendingEdits(site, candidate.Page, cancellation, rules));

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

        internal static bool MatchesPendingEdits(MediaWikiSite site, XElement page, CancellationToken cancellation,
            TechnicalEditOptions? options = null)
        {
            TechnicalEditOptions rules = options ?? TechnicalEditOptions.Default;
            long pageId = (long?)page.Attribute("pageid") ?? 0;
            long stable = (long?)page.Attribute("stable_revid") ?? 0;
            long current = (long?)page.Attribute("revid") ?? 0;
            if (pageId < 1 || stable < 1 || current < 1 || current == stable)
                return false;

            string query = "action=query&prop=revisions&rvprop=ids|content|contentmodel&rvslots=main" +
                "&rvdir=newer&rvlimit=" + Math.Min((long)rules.MaxEdits + 1, 50) +
                "&pageids=" + MediaWikiSite.Number(pageId) + "&rvstartid=" + MediaWikiSite.Number(stable) +
                "&rvendid=" + MediaWikiSite.Number(current);
            string cursor = null;
            XElement previous = null;
            int matched = 0;
            do
            {
                XElement response = site.Query(query + cursor, cancellation);
                foreach (XElement revision in response.Descendants("rev"))
                {
                    if (previous == null)
                    {
                        if ((long?)revision.Attribute("revid") != stable)
                            return false;
                    }
                    else
                    {
                        if ((long?)revision.Attribute("parentid") != (long?)previous.Attribute("revid") ||
                            !Matches(site, previous, revision, rules))
                            return false;
                        matched++;
                        if ((long?)revision.Attribute("revid") == current)
                            return true;
                        if (matched == rules.MaxEdits)
                            return false;
                    }
                    previous = revision;
                }

                string next = MediaWikiSite.ContinueWith(response);
                if (next == cursor)
                    break;
                cursor = next;
            } while (cursor != null);

            return false;
        }

        private static bool Matches(MediaWikiSite site, XElement baseline, XElement first, TechnicalEditOptions options)
        {
            string before = ReadText(baseline);
            string after = ReadText(first);
            return before != null && after != null && IsOnlyChange(site, before, after, options);
        }

        private static string ReadText(XElement revision)
        {
            XElement slot = revision?.Element("slots")?.Elements("slot")
                .FirstOrDefault(item => (string)item.Attribute("role") == "main");
            return slot != null && revision.Attribute("texthidden") == null && slot.Attribute("texthidden") == null &&
                ((string)slot.Attribute("contentmodel") is null or "wikitext") ? slot.Value : null;
        }

        internal static bool IsOnlyChange(MediaWikiSite site, string before, string after, TechnicalEditOptions? options = null)
        {
            TechnicalEditOptions rules = options ?? TechnicalEditOptions.Default;
            before = WithoutBlankLines(before);
            after = WithoutBlankLines(after);
            if (before == after)
                return false;
            if (rules.Includes(TechnicalChange.Template | TechnicalChange.Category | TechnicalChange.File) &&
                IsSingleInsertion(site, before, after, rules))
                return true;

            if (rules.Includes(TechnicalChange.RemoveTemplate) &&
                IsSingleInsertion(site, after, before, rules with { Changes = TechnicalChange.Template }))
                return true;

            if (rules.Includes(TechnicalChange.Wikilinks | TechnicalChange.RemoveLink))
            {
                var oldLinks = new Dictionary<int, string>();
                var newLinks = new Dictionary<int, string>();
                before = WithoutWikilinks(site, before, oldLinks);
                after = WithoutWikilinks(site, after, newLinks);
                if (before == after)
                {
                    bool removed = oldLinks.Keys.Any(position => !newLinks.ContainsKey(position));
                    bool addedOrChanged = newLinks.Any(link => oldLinks.GetValueOrDefault(link.Key) != link.Value);
                    return (removed || addedOrChanged) && (!removed || rules.Includes(TechnicalChange.RemoveLink)) &&
                        (!addedOrChanged || rules.Includes(TechnicalChange.Wikilinks));
                }
                if (oldLinks.Count > newLinks.Count && !rules.Includes(TechnicalChange.RemoveLink) ||
                    newLinks.Count > oldLinks.Count && !rules.Includes(TechnicalChange.Wikilinks))
                    return false;
            }
            return rules.Includes(TechnicalChange.Punctuation | TechnicalChange.Symbols) &&
                WithinSymbolLimit(before, after, rules);
        }

        private static bool IsSingleInsertion(MediaWikiSite site, string before, string after, TechnicalEditOptions rules)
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
                if ((rules.Includes(TechnicalChange.Template) && IsSingleTemplate(insertion)) ||
                    (rules.Includes(TechnicalChange.Category | TechnicalChange.File) && IsSingleCategoryOrFile(site, insertion, rules)))
                    return true;
            }
            return false;
        }

        private static string WithoutBlankLines(string text) => string.Join('\n',
            text.ReplaceLineEndings("\n").Split('\n').Where(line => !string.IsNullOrWhiteSpace(line)));

        private static string WithoutWikilinks(MediaWikiSite site, string text, Dictionary<int, string> links)
        {
            int markupLength = 0;
            return WikiLink.Replace(text, match =>
            {
                string target = match.Groups[1].Value.Trim();
                int colon = target.IndexOf(':');
                if (target.Length == 0 || colon == 0 ||
                    (colon > 0 && site.NamespaceId(target[..colon].Trim().Replace('_', ' ')) is "6" or "14"))
                    return match.Value;
                string label = match.Groups[2].Success ? match.Groups[2].Value : target.Replace('_', ' ');
                links[match.Index - markupLength] = match.Value;
                markupLength += match.Length - label.Length;
                return label;
            });
        }

        private static bool WithinSymbolLimit(string before, string after, TechnicalEditOptions rules)
        {
            string oldBody = ReadSymbols(before, rules, out var oldMarks);
            string newBody = ReadSymbols(after, rules, out var newMarks);
            if (oldBody != newBody)
                return false;

            var oldRuns = oldMarks.ToLookup(mark => mark.Position, mark => mark.Symbol);
            var newRuns = newMarks.ToLookup(mark => mark.Position, mark => mark.Symbol);
            int changed = 0;
            foreach (int position in oldRuns.Select(run => run.Key).Union(newRuns.Select(run => run.Key)))
            {
                if (oldRuns[position].SequenceEqual(newRuns[position]))
                    continue;
                Rune[] oldRun = oldRuns[position].ToArray();
                Rune[] newRun = newRuns[position].ToArray();
                int start = 0;
                while (start < oldRun.Length && start < newRun.Length && oldRun[start] == newRun[start])
                    start++;
                int oldEnd = oldRun.Length;
                int newEnd = newRun.Length;
                while (oldEnd > start && newEnd > start && oldRun[oldEnd - 1] == newRun[newEnd - 1])
                {
                    oldEnd--;
                    newEnd--;
                }
                changed += Math.Max(oldEnd, newEnd) - start;
                if (changed > rules.MaxSymbols)
                    return false;
            }
            return changed > 0;
        }

        private static string ReadSymbols(string text, TechnicalEditOptions rules, out List<(int Position, Rune Symbol)> marks)
        {
            marks = [];
            StringBuilder result = null;
            int position = 0;
            int anchor = 0;
            int start = 0;
            bool punctuation = rules.Includes(TechnicalChange.Punctuation);
            bool symbols = rules.Includes(TechnicalChange.Symbols);
            foreach (Rune rune in text.EnumerateRunes())
            {
                // Preserve MediaWiki delimiters, e.g. pipes in templates and HTML tags.
                if (((punctuation && Rune.IsPunctuation(rune)) || (symbols && Rune.IsSymbol(rune))) &&
                    rune.Value is not ('[' or ']' or '{' or '}' or '<' or '>' or '|' or '=' or '&' or '#' or '\\'))
                {
                    result ??= new StringBuilder(text.Length);
                    result.Append(text.AsSpan(start, position - start));
                    start = position + rune.Utf16SequenceLength;
                    marks.Add((anchor, rune));
                }
                else if (rune.Value == '\n' || !Rune.IsWhiteSpace(rune))
                    anchor++;
                position += rune.Utf16SequenceLength;
            }
            string body = result?.Append(text.AsSpan(start)).ToString() ?? text;
            return HorizontalSpace.Replace(body, " ").Trim();
        }

        private static bool IsSingleCategoryOrFile(MediaWikiSite site, ReadOnlySpan<char> text, TechnicalEditOptions rules)
        {
            if (!text.StartsWith("[[") || !text.EndsWith("]]"))
                return false;

            var link = text[2..^2];
            int colon = link.IndexOf(':');
            if (colon <= 0)
                return false;
            TechnicalChange type = site.NamespaceId(link[..colon].Trim().ToString().Replace('_', ' ')) switch
            {
                "6" => TechnicalChange.File,
                "14" => TechnicalChange.Category,
                _ => TechnicalChange.None
            };
            if (!rules.Includes(type))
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
