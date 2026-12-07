using System;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace sweepnet
{
    internal static class MarkupAddition
    {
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

            string before = ReadText(revisions[0]);
            string after = ReadText(revisions[1]);
            return before != null && after != null && IsOnlyChange(site, before, after);
        }

        private static string ReadText(XElement revision)
        {
            XElement slot = revision.Element("slots")?.Elements("slot")
                .FirstOrDefault(item => (string)item.Attribute("role") == "main");
            return slot != null && revision.Attribute("texthidden") == null && slot.Attribute("texthidden") == null &&
                ((string)slot.Attribute("contentmodel") is null or "wikitext") ? slot.Value : null;
        }

        internal static bool IsOnlyChange(MediaWikiSite site, string before, string after)
        {
            before = WithoutBlankLines(before);
            after = WithoutBlankLines(after);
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
