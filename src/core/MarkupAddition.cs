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
        RemoveCategory = 256,
        RemoveFile = 512,
        RemovePunctuation = 1024,
        RemoveSymbols = 2048,
        Marks = Punctuation | Symbols | RemovePunctuation | RemoveSymbols,
        All = Template | Category | File | Wikilinks | Marks | RemoveTemplate | RemoveLink | RemoveCategory | RemoveFile
    }

    internal readonly record struct TechnicalEditOptions(TechnicalChange Changes, int MaxSymbols, int MaxEdits = 1,
        int MaxTemplates = 1, int MaxCategories = 1, int MaxFiles = 1)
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
            if (before.Length != after.Length)
            {
                bool adding = after.Length > before.Length;
                if (OnlyMarkup(site, adding ? before : after, adding ? after : before, rules, adding))
                    return true;
            }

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
            return rules.Includes(TechnicalChange.Marks) &&
                WithinSymbolLimit(before, after, rules);
        }

        // Compare in the insertion direction, reversing the two texts for removals.
        private static bool OnlyMarkup(MediaWikiSite site, ReadOnlySpan<char> shorter, ReadOnlySpan<char> longer,
            TechnicalEditOptions rules, bool adding)
        {
            if (longer.Length - shorter.Length < 5) return false;
            int count = 0;
            TechnicalChange kind = TechnicalChange.None;
            while (!longer.IsEmpty)
            {
                int common = longer.CommonPrefixLength(shorter);
                if (common == shorter.Length && common == longer.Length) break;
                // Adjacent templates and links may share the beginning of their names.
                int start = common;
                while (start > 0 && longer[start - 1] is not ('}' or ']' or '\n'))
                {
                    start--;
                    if (longer[start..].StartsWith("{{") || longer[start..].StartsWith("[[")) break;
                }
                if (longer[common..].StartsWith("{{") || longer[common..].StartsWith("[["))
                    start = common;
                else if (!longer[start..].StartsWith("{{") && !longer[start..].StartsWith("[["))
                    start = common;
                var rest = longer[start..].TrimStart();
                bool template = rest.StartsWith("{{");
                if (!template && !rest.StartsWith("[[")) return false;
                int length = BlockLength(rest, template ? '{' : '[', template ? '}' : ']');
                if (length == 0) return false;
                var block = rest[..length];
                var type = template ? TechnicalChange.Template : LinkType(site, block);
                if (type == TechnicalChange.None || count > 0 && type != kind) return false;
                kind = type;
                var (remove, limit) = type switch
                {
                    TechnicalChange.Template => (TechnicalChange.RemoveTemplate, rules.MaxTemplates),
                    TechnicalChange.Category => (TechnicalChange.RemoveCategory, rules.MaxCategories),
                    _ => (TechnicalChange.RemoveFile, rules.MaxFiles)
                };
                if (!rules.Includes(adding ? kind : remove) || ++count > limit) return false;
                shorter = shorter[start..];
                longer = rest[length..];
                while (!longer.IsEmpty && char.IsWhiteSpace(longer[0]) &&
                       (shorter.IsEmpty || longer[0] != shorter[0]))
                    longer = longer[1..];
            }
            return count > 0 && shorter.SequenceEqual(longer);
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
                for (int i = start; i < oldEnd; i++)
                    if (!rules.Includes(Rune.IsPunctuation(oldRun[i]) ? TechnicalChange.RemovePunctuation : TechnicalChange.RemoveSymbols))
                        return false;
                for (int i = start; i < newEnd; i++)
                    if (!rules.Includes(Rune.IsPunctuation(newRun[i]) ? TechnicalChange.Punctuation : TechnicalChange.Symbols))
                        return false;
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
            bool punctuation = rules.Includes(TechnicalChange.Punctuation | TechnicalChange.RemovePunctuation);
            bool symbols = rules.Includes(TechnicalChange.Symbols | TechnicalChange.RemoveSymbols);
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

        private static TechnicalChange LinkType(MediaWikiSite site, ReadOnlySpan<char> text)
        {
            var link = text[2..^2];
            int colon = link.IndexOf(':');
            if (colon <= 0) return TechnicalChange.None;
            var target = link[(colon + 1)..];
            int pipe = target.IndexOf('|');
            if (pipe >= 0) target = target[..pipe];
            if (target.Trim().IsEmpty || target.IndexOfAny('[', ']', '\n') >= 0) return TechnicalChange.None;
            return site.NamespaceId(link[..colon].Trim().ToString().Replace('_', ' ')) switch
            {
                "6" => TechnicalChange.File,
                "14" => TechnicalChange.Category,
                _ => TechnicalChange.None
            };
        }

        private static int BlockLength(ReadOnlySpan<char> text, char open, char close)
        {
            if (open == '{')
            {
                var name = text[2..].TrimStart();
                if (name.IsEmpty || name[0] is '{' or '}' or '|' or '#') return 0;
            }
            int depth = 1;
            for (int i = 2; i + 1 < text.Length; i++)
            {
                if (text[i] != text[i + 1]) continue;
                if (text[i] == open) depth++;
                else if (text[i] == close)
                {
                    if (--depth == 0) return i + 2;
                }
                else continue;
                i++;
            }
            return 0;
        }
    }
}
